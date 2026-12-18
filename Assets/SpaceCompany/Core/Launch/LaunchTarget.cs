namespace SpaceCompany.Core.Launch
{
    /// <summary>A circular target orbit.</summary>
    public readonly struct LaunchTarget
    {
        public LaunchTarget(string name, double altitudeM, double inclinationDeg)
        {
            Name = name;
            AltitudeM = altitudeM;
            InclinationDeg = inclinationDeg;
        }

        public string Name { get; }
        public double AltitudeM { get; }
        public double InclinationDeg { get; }

        public LaunchTarget WithAltitude(double altitudeM) => new LaunchTarget(Name, altitudeM, InclinationDeg);
        public LaunchTarget WithInclination(double inclinationDeg) => new LaunchTarget(Name, AltitudeM, inclinationDeg);

        /// <summary>Inclination of a sun-synchronous orbit at an altitude (J2 nodal precession matches the Sun's motion).</summary>
        public static double SunSynchronousInclinationDeg(double altitudeM)
        {
            const double j2 = 1.08263e-3;
            const double sunRateRadPerS = 2 * System.Math.PI / (365.2422 * 86400);
            double a = Orbits.Earth.RadiusM + altitudeM;
            double n = System.Math.Sqrt(Orbits.Earth.Mu / (a * a * a));
            double cosI = -sunRateRadPerS / (1.5 * n * j2 * System.Math.Pow(Orbits.Earth.RadiusM / a, 2));
            return System.Math.Acos(System.Math.Max(-1, System.Math.Min(1, cosI))) * Math.Angles.Rad2Deg;
        }
    }
}
