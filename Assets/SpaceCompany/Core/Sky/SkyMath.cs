using SpaceCompany.Core.Math;

namespace SpaceCompany.Core.Sky
{
    using Math = System.Math;

    /// <summary>
    /// Directions on the sky. Everything here is in the Earth-centred inertial frame the rest of the
    /// simulation uses: X towards the March equinox, Z towards the north celestial pole (equatorial, J2000).
    /// </summary>
    public static class SkyMath
    {
        /// <summary>Tilt of Earth's axis to its orbit at J2000.</summary>
        public const double ObliquityJ2000Rad = 23.43928 * Angles.Deg2Rad;

        // Rows are the galactic X (towards the galactic centre), Y and Z (north galactic pole) axes in equatorial J2000.
        private static readonly double[] EqToGal =
        {
            -0.0548755604, -0.8734370902, -0.4838350155,
            0.4941094279, -0.4448296300, 0.7469822445,
            -0.8676661490, -0.1980763734, 0.4559837762,
        };

        /// <summary>Unit vector for a right ascension and declination.</summary>
        public static Vector3d FromRaDec(double raRad, double decRad)
        {
            double c = Math.Cos(decRad);
            return new Vector3d(c * Math.Cos(raRad), c * Math.Sin(raRad), Math.Sin(decRad));
        }

        /// <summary>Right ascension in [0, 2π) and declination of a direction.</summary>
        public static void ToRaDec(Vector3d direction, out double raRad, out double decRad)
        {
            var d = direction.Normalized;
            raRad = Angles.WrapTwoPi(Math.Atan2(d.Y, d.X));
            decRad = Math.Asin(Clamp(d.Z, -1, 1));
        }

        public static Vector3d EquatorialToGalactic(Vector3d v) => new Vector3d(
            EqToGal[0] * v.X + EqToGal[1] * v.Y + EqToGal[2] * v.Z,
            EqToGal[3] * v.X + EqToGal[4] * v.Y + EqToGal[5] * v.Z,
            EqToGal[6] * v.X + EqToGal[7] * v.Y + EqToGal[8] * v.Z);

        public static Vector3d GalacticToEquatorial(Vector3d v) => new Vector3d(
            EqToGal[0] * v.X + EqToGal[3] * v.Y + EqToGal[6] * v.Z,
            EqToGal[1] * v.X + EqToGal[4] * v.Y + EqToGal[7] * v.Z,
            EqToGal[2] * v.X + EqToGal[5] * v.Y + EqToGal[8] * v.Z);

        /// <summary>Galactic longitude (−π..π, 0 at the galactic centre) and latitude of an equatorial direction.</summary>
        public static void ToGalactic(Vector3d equatorial, out double longitudeRad, out double latitudeRad)
        {
            var g = EquatorialToGalactic(equatorial.Normalized);
            longitudeRad = Math.Atan2(g.Y, g.X);
            latitudeRad = Math.Asin(Clamp(g.Z, -1, 1));
        }

        /// <summary>Turns an ecliptic vector into the equatorial frame.</summary>
        public static Vector3d EclipticToEquatorial(Vector3d v, double obliquityRad = ObliquityJ2000Rad) => v.RotateX(obliquityRad);

        /// <summary>Angle between two directions, in radians.</summary>
        public static double Separation(Vector3d a, Vector3d b)
        {
            // atan2 of |a×b| and a·b stays accurate for tiny and near-opposite angles.
            return Math.Atan2(Vector3d.Cross(a, b).Magnitude, Vector3d.Dot(a, b));
        }

        internal static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);
    }
}
