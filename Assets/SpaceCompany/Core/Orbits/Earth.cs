using SpaceCompany.Core.Geo;

namespace SpaceCompany.Core.Orbits
{
    public static class Earth
    {
        /// <summary>Standard gravitational parameter μ = GM, in m³/s².</summary>
        public const double Mu = 3.986004418e14;

        /// <summary>Radius used for orbit altitudes (equatorial), in metres.</summary>
        public const double RadiusM = Wgs84.EquatorialRadiusM;

        /// <summary>Standard gravity used in the rocket equation, in m/s².</summary>
        public const double G0 = 9.80665;

        /// <summary>Speed of a circular orbit at the given altitude above the equatorial radius.</summary>
        public static double CircularSpeed(double altitudeM) => System.Math.Sqrt(Mu / (RadiusM + altitudeM));
    }
}
