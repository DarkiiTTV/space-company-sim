using System;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;

namespace SpaceCompany.Core.Time
{
    /// <summary>
    /// Low-precision astronomy for gameplay: Earth rotation angle and Sun direction.
    /// Accurate to well under a degree for dates within a few centuries of 2000.
    /// </summary>
    public static class Astronomy
    {
        private static readonly DateTime J2000 = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        /// <summary>Days (including fraction) since the J2000.0 epoch.</summary>
        public static double DaysSinceJ2000(DateTime utc) => (ToUtc(utc) - J2000).TotalDays;

        /// <summary>Julian date for a UTC instant.</summary>
        public static double JulianDate(DateTime utc) => 2451545.0 + DaysSinceJ2000(utc);

        /// <summary>
        /// Greenwich Mean Sidereal Time as an angle in radians, in [0, 2π).
        /// This is the rotation of the Earth-fixed frame relative to the inertial frame.
        /// </summary>
        public static double GreenwichSiderealAngle(DateTime utc)
        {
            double d = DaysSinceJ2000(utc);
            double deg = 280.46061837 + 360.98564736629 * d;
            return Angles.WrapTwoPi(deg * Angles.Deg2Rad);
        }

        /// <summary>Converts an Earth-centred inertial (ECI) position to ECEF at a given instant.</summary>
        public static Vector3d InertialToEarthFixed(Vector3d eci, DateTime utc) =>
            eci.RotateZ(-GreenwichSiderealAngle(utc));

        /// <summary>Converts an ECEF position to Earth-centred inertial (ECI) at a given instant.</summary>
        public static Vector3d EarthFixedToInertial(Vector3d ecef, DateTime utc) =>
            ecef.RotateZ(GreenwichSiderealAngle(utc));

        /// <summary>Unit vector from Earth's centre towards the Sun, in the inertial frame (equatorial).</summary>
        public static Vector3d SunDirectionInertial(DateTime utc)
        {
            double n = DaysSinceJ2000(utc);
            double meanLongitude = (280.460 + 0.9856474 * n) * Angles.Deg2Rad;
            double meanAnomaly = (357.528 + 0.9856003 * n) * Angles.Deg2Rad;
            double eclipticLongitude = meanLongitude
                + 1.915 * Angles.Deg2Rad * System.Math.Sin(meanAnomaly)
                + 0.020 * Angles.Deg2Rad * System.Math.Sin(2 * meanAnomaly);
            double obliquity = (23.439 - 0.0000004 * n) * Angles.Deg2Rad;

            return new Vector3d(
                System.Math.Cos(eclipticLongitude),
                System.Math.Cos(obliquity) * System.Math.Sin(eclipticLongitude),
                System.Math.Sin(obliquity) * System.Math.Sin(eclipticLongitude)).Normalized;
        }

        /// <summary>Unit vector from Earth's centre towards the Sun, in ECEF.</summary>
        public static Vector3d SunDirectionEarthFixed(DateTime utc) =>
            InertialToEarthFixed(SunDirectionInertial(utc), utc);

        /// <summary>Geodetic point directly under the Sun (where it is local noon overhead).</summary>
        public static GeodeticPosition SubsolarPoint(DateTime utc)
        {
            var dir = SunDirectionEarthFixed(utc);
            double lat = System.Math.Asin(dir.Z) * Angles.Rad2Deg;
            double lon = System.Math.Atan2(dir.Y, dir.X) * Angles.Rad2Deg;
            return new GeodeticPosition(lat, lon, 0);
        }

        private static DateTime ToUtc(DateTime t) =>
            t.Kind == DateTimeKind.Utc ? t : DateTime.SpecifyKind(t, DateTimeKind.Utc);
    }
}
