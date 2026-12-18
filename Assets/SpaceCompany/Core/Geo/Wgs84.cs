using SpaceCompany.Core.Math;

namespace SpaceCompany.Core.Geo
{
    /// <summary>
    /// WGS84 ellipsoid and conversions between geodetic coordinates and
    /// Earth-Centered, Earth-Fixed (ECEF) coordinates in metres.
    /// ECEF axes: +X through (0°N, 0°E), +Y through (0°N, 90°E), +Z through the North Pole.
    /// </summary>
    public static class Wgs84
    {
        public const double EquatorialRadiusM = 6378137.0;
        public const double Flattening = 1.0 / 298.257223563;
        public static readonly double PolarRadiusM = EquatorialRadiusM * (1.0 - Flattening);
        public static readonly double EccentricitySquared = Flattening * (2.0 - Flattening);

        /// <summary>Earth's rotation rate in radians per second (sidereal).</summary>
        public const double RotationRateRadPerS = 7.2921150e-5;

        public static Vector3d ToEcef(GeodeticPosition p)
        {
            double lat = p.LatitudeDeg * Angles.Deg2Rad;
            double lon = p.LongitudeDeg * Angles.Deg2Rad;
            double sinLat = System.Math.Sin(lat);
            double cosLat = System.Math.Cos(lat);
            double n = EquatorialRadiusM / System.Math.Sqrt(1.0 - EccentricitySquared * sinLat * sinLat);
            double xy = (n + p.HeightM) * cosLat;
            return new Vector3d(
                xy * System.Math.Cos(lon),
                xy * System.Math.Sin(lon),
                (n * (1.0 - EccentricitySquared) + p.HeightM) * sinLat);
        }

        /// <summary>Converts ECEF to geodetic coordinates (iterative; converges to sub-millimetre accuracy).</summary>
        public static GeodeticPosition FromEcef(Vector3d ecef)
        {
            double x = ecef.X, y = ecef.Y, z = ecef.Z;
            double lon = System.Math.Atan2(y, x);
            double p = System.Math.Sqrt(x * x + y * y);

            if (p < 1e-9)
            {
                // On the polar axis.
                double latPole = z >= 0 ? 90.0 : -90.0;
                return new GeodeticPosition(latPole, 0.0, System.Math.Abs(z) - PolarRadiusM);
            }

            double lat = System.Math.Atan2(z, p * (1.0 - EccentricitySquared));
            double height = 0;
            for (int i = 0; i < 10; i++)
            {
                double sinLat = System.Math.Sin(lat);
                double n = EquatorialRadiusM / System.Math.Sqrt(1.0 - EccentricitySquared * sinLat * sinLat);
                height = p / System.Math.Cos(lat) - n;
                double next = System.Math.Atan2(z, p * (1.0 - EccentricitySquared * n / (n + height)));
                if (System.Math.Abs(next - lat) < 1e-13)
                {
                    lat = next;
                    break;
                }
                lat = next;
            }

            return new GeodeticPosition(lat * Angles.Rad2Deg, lon * Angles.Rad2Deg, height);
        }

        /// <summary>Unit vector pointing up (along the ellipsoid normal) at a geodetic position, in ECEF.</summary>
        public static Vector3d Up(double latitudeDeg, double longitudeDeg)
        {
            double lat = latitudeDeg * Angles.Deg2Rad;
            double lon = longitudeDeg * Angles.Deg2Rad;
            return new Vector3d(
                System.Math.Cos(lat) * System.Math.Cos(lon),
                System.Math.Cos(lat) * System.Math.Sin(lon),
                System.Math.Sin(lat));
        }

        /// <summary>Unit vector pointing north (tangent to the ellipsoid) at a geodetic position, in ECEF.</summary>
        public static Vector3d North(double latitudeDeg, double longitudeDeg)
        {
            double lat = latitudeDeg * Angles.Deg2Rad;
            double lon = longitudeDeg * Angles.Deg2Rad;
            return new Vector3d(
                -System.Math.Sin(lat) * System.Math.Cos(lon),
                -System.Math.Sin(lat) * System.Math.Sin(lon),
                System.Math.Cos(lat));
        }

        /// <summary>Unit vector pointing east at a geodetic position, in ECEF.</summary>
        public static Vector3d East(double longitudeDeg)
        {
            double lon = longitudeDeg * Angles.Deg2Rad;
            return new Vector3d(-System.Math.Sin(lon), System.Math.Cos(lon), 0);
        }

        /// <summary>Eastward surface speed from Earth's rotation at a latitude, in m/s.</summary>
        public static double SurfaceRotationSpeed(double latitudeDeg)
        {
            var ecef = ToEcef(new GeodeticPosition(latitudeDeg, 0, 0));
            double distanceFromAxis = System.Math.Sqrt(ecef.X * ecef.X + ecef.Y * ecef.Y);
            return RotationRateRadPerS * distanceFromAxis;
        }
    }
}
