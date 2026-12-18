namespace SpaceCompany.Core.Math
{
    public static class Angles
    {
        public const double Deg2Rad = System.Math.PI / 180.0;
        public const double Rad2Deg = 180.0 / System.Math.PI;
        public const double TwoPi = 2.0 * System.Math.PI;

        /// <summary>Wraps an angle in radians into [0, 2π).</summary>
        public static double WrapTwoPi(double angleRad)
        {
            double a = angleRad % TwoPi;
            return a < 0 ? a + TwoPi : a;
        }

        /// <summary>Wraps an angle in degrees into [-180, 180).</summary>
        public static double WrapLongitudeDeg(double lonDeg)
        {
            double a = (lonDeg + 180.0) % 360.0;
            if (a < 0) a += 360.0;
            return a - 180.0;
        }
    }
}
