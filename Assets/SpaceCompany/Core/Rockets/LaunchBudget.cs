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
            double vOrbit = Earth.CircularSpeed(altitudeM);
            double vRotation = Wgs84.SurfaceRotationSpeed(siteLatitudeDeg);

            double east = vOrbit * System.Math.Sin(azimuth) - vRotation;
            double north = vOrbit * System.Math.Cos(azimuth);
            double horizontalNeeded = System.Math.Sqrt(east * east + north * north);

            return new AscentRequirement(
                true,
                horizontalNeeded + ascentLossesMps,
                (azimuth * Angles.Rad2Deg + 360.0) % 360.0,
                vOrbit - horizontalNeeded);
        }
    }
}
