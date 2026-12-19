using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Orbits;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>Delta-v needed to reach a circular orbit from a launch site.</summary>
    public readonly struct AscentRequirement
    {
        public AscentRequirement(bool reachable, double deltaVMps, double launchAzimuthDeg, double rotationBonusMps)
        {
            Reachable = reachable;
            DeltaVMps = deltaVMps;
            LaunchAzimuthDeg = launchAzimuthDeg;
            RotationBonusMps = rotationBonusMps;
        }

        /// <summary>False when the target inclination is lower than the site's latitude (needs a plane change).</summary>
        public bool Reachable { get; }
        public double DeltaVMps { get; }
        /// <summary>Launch heading, degrees clockwise from north.</summary>
        public double LaunchAzimuthDeg { get; }
        /// <summary>How much Earth's rotation saves (negative for retrograde orbits).</summary>
        public double RotationBonusMps { get; }
    }

    public static class LaunchBudget
    {
        /// <summary>
        /// Default allowance for gravity, drag and steering losses on ascent. Real launchers lose roughly
        /// 1.5 to 2 km/s; this is a gameplay value the research tree can later improve.
        /// </summary>
        public const double DefaultAscentLossesMps = 1_700;

        /// <summary>
        /// Rockets climb to a low orbit first; a higher target then takes two more burns (a Hohmann transfer). So a higher
        /// orbit always costs more delta-v, as it should.
        /// </summary>
        public const double ParkingAltitudeM = 250_000;

        /// <summary>Lowest inclination reachable by direct launch from a latitude.</summary>
        public static double MinimumInclinationDeg(double siteLatitudeDeg) => System.Math.Abs(siteLatitudeDeg);

        public static AscentRequirement ToCircularOrbit(double siteLatitudeDeg, double altitudeM, double inclinationDeg,
            double ascentLossesMps = DefaultAscentLossesMps)
        {
            double lat = siteLatitudeDeg * Angles.Deg2Rad;
            double inc = inclinationDeg * Angles.Deg2Rad;
            double cosLat = System.Math.Cos(lat);
            double sinAzimuth = System.Math.Cos(inc) / cosLat;

            if (System.Math.Abs(sinAzimuth) > 1 + 1e-12)
            {
                return new AscentRequirement(false, double.PositiveInfinity, double.NaN, 0);
            }

            sinAzimuth = System.Math.Max(-1, System.Math.Min(1, sinAzimuth));
            double azimuth = System.Math.Asin(sinAzimuth); // north-east launch for the ascending pass
            double parkingM = System.Math.Min(altitudeM, ParkingAltitudeM);
            double vOrbit = Earth.CircularSpeed(parkingM);
            double vRotation = Wgs84.SurfaceRotationSpeed(siteLatitudeDeg);

            double east = vOrbit * System.Math.Sin(azimuth) - vRotation;
            double north = vOrbit * System.Math.Cos(azimuth);
            double horizontalNeeded = System.Math.Sqrt(east * east + north * north);

            double raise = altitudeM > parkingM ? HohmannDeltaV(parkingM, altitudeM) : 0;

            return new AscentRequirement(
                true,
                horizontalNeeded + raise + ascentLossesMps,
                (azimuth * Angles.Rad2Deg + 360.0) % 360.0,
                vOrbit - horizontalNeeded);
        }

        /// <summary>Delta-v for the two burns that raise a circular orbit from one altitude to another.</summary>
        public static double HohmannDeltaV(double fromAltitudeM, double toAltitudeM)
        {
            double r1 = Earth.RadiusM + fromAltitudeM, r2 = Earth.RadiusM + toAltitudeM;
            double a = (r1 + r2) / 2;
            double v1 = System.Math.Sqrt(Earth.Mu / r1), v2 = System.Math.Sqrt(Earth.Mu / r2);
            double periapsis = System.Math.Sqrt(Earth.Mu * (2 / r1 - 1 / a));
            double apoapsis = System.Math.Sqrt(Earth.Mu * (2 / r2 - 1 / a));
            return System.Math.Abs(periapsis - v1) + System.Math.Abs(v2 - apoapsis);
        }
    }
}
