using System;
using System.Collections.Generic;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Sky
{
    using Math = System.Math;

    /// <summary>A star on the sky: where it is, how bright it looks and what colour it is.</summary>
    public readonly struct Star
    {
        public Star(double raRad, double decRad, double magnitude, double temperatureK, string name)
        {
            RaRad = raRad;
            DecRad = decRad;
            Magnitude = magnitude;
            TemperatureK = temperatureK;
            Name = name ?? "";
            Direction = SkyMath.FromRaDec(raRad, decRad);
        }

        public double RaRad { get; }
        public double DecRad { get; }
        /// <summary>Apparent visual magnitude: smaller is brighter. Sirius is −1.46; the faintest naked-eye stars about 6.5.</summary>
        public double Magnitude { get; }
        public double TemperatureK { get; }
        /// <summary>Proper name such as "Sirius", or empty.</summary>
        public string Name { get; }
        /// <summary>Unit vector in the equatorial frame.</summary>
        public Vector3d Direction { get; }
    }

    /// <summary>
    /// The real night sky: the Yale Bright Star Catalogue (every star down to magnitude 6.5, packed by
    /// Tools/pack_stars.py) plus a made-up field of fainter stars that crowds towards the Milky Way.
    /// </summary>
    public static class StarCatalog
    {
        private const double Scale = 100_000.0;

        public static List<Star> Load(byte[] data)
        {
            var stars = new List<Star>();
            using (var r = WorldData.Open(data, "STAR", out int count))
            {
                for (int i = 0; i < count; i++)
                {
                    double ra = r.ReadInt32() / Scale * Angles.Deg2Rad;
                    double dec = r.ReadInt32() / Scale * Angles.Deg2Rad;
                    double mag = r.ReadInt16() / 100.0;
                    double kelvin = r.ReadUInt16();
                    string name = WorldData.ReadString(r);
                    stars.Add(new Star(ra, dec, mag, kelvin, name));
                }
            }
            return stars;
        }

        /// <summary>
        /// Stars too faint to name (magnitude 6.5 to 8.5), scattered at random but crowding towards the
        /// plane of the galaxy, as real faint stars do. Same seed, same stars.
        /// </summary>
        public static List<Star> FaintField(int count, int seed, double brightest = 6.5, double faintest = 8.5)
        {
            var random = new Random(seed);
            var stars = new List<Star>(count);
            const double a = 0.45; // star counts grow about 10^(0.45 m) per magnitude
            double lo = Math.Pow(10, a * brightest), hi = Math.Pow(10, a * faintest);
            while (stars.Count < count)
            {
                // Uniform direction on the sphere, kept with a chance that rises near the galactic plane.
                double z = 2 * random.NextDouble() - 1;
                double phi = 2 * Math.PI * random.NextDouble();
                double s = Math.Sqrt(1 - z * z);
                var galactic = new Vector3d(s * Math.Cos(phi), s * Math.Sin(phi), z);
                double b = Math.Asin(z) * Angles.Rad2Deg;
                double l = Math.Atan2(galactic.Y, galactic.X) * Angles.Rad2Deg;
                double density = 1 + 3.2 * Math.Exp(-0.5 * (b / 11) * (b / 11)) * (0.55 + 0.45 * Math.Exp(-0.5 * (l / 70) * (l / 70)));
                if (random.NextDouble() * 4.2 > density) continue;

                var equatorial = SkyMath.GalacticToEquatorial(galactic);
                SkyMath.ToRaDec(equatorial, out double ra, out double dec);
                double mag = Math.Log10(lo + random.NextDouble() * (hi - lo)) / a;
                double kelvin = RandomTemperature(random);
                stars.Add(new Star(ra, dec, mag, kelvin, ""));
            }
            return stars;
        }

        /// <summary>
        /// The colour a star looks to the eye, from its temperature: red-orange for cool stars, white for the Sun's
        /// kind, blue-white for hot ones. Brightest channel is 1. Toned down, as stars look nearly white.
        /// </summary>
        public static (float R, float G, float B) ColorOf(double temperatureK, double saturation = 0.6)
        {
            // Fit of blackbody colours (after Tanner Helland's approximation).
            double t = Math.Max(1000, Math.Min(40000, temperatureK)) / 100.0;
            double r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            double g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            double b = t >= 66 ? 255 : (t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307);
            r = Math.Max(0, Math.Min(255, r));
            g = Math.Max(0, Math.Min(255, g));
            b = Math.Max(0, Math.Min(255, b));
            double max = Math.Max(r, Math.Max(g, b));
            r /= max;
            g /= max;
            b /= max;
            r = 1 - saturation * (1 - r);
            g = 1 - saturation * (1 - g);
            b = 1 - saturation * (1 - b);
            return ((float)r, (float)g, (float)b);
        }

        private static double RandomTemperature(Random random)
        {
            // Rough mix of what faint naked-eye-ish stars look like: many K giants and F/G stars, some hot ones.
            double u = random.NextDouble();
            if (u < 0.30) return 4000 + 1000 * random.NextDouble();
            if (u < 0.70) return 5200 + 1600 * random.NextDouble();
            if (u < 0.92) return 6800 + 3200 * random.NextDouble();
            return 10000 + 15000 * random.NextDouble();
        }
    }

    /// <summary>How a star of a given magnitude is drawn on screen: a small soft dot, and a halo for the brightest.</summary>
    public static class StarLook
    {
        /// <summary>Opacity of the star's dot: 1 for Sirius, about 0.4 at magnitude 3, never below 0.12 so faint stars still show.</summary>
        public static double DotAlpha(double magnitude) => Math.Max(0.12, Math.Min(1.0, Math.Pow(10, -0.088 * (magnitude + 1.5))));

        /// <summary>Width of the dot in screen pixels: 2.4 for the faintest, up to 3.8 for the brightest.</summary>
        public static double DotPixels(double magnitude) => 2.4 + 1.4 * Math.Max(0, Math.Min(1, (6.8 - magnitude) / 8.3));

        /// <summary>A soft halo around stars brighter than magnitude 2: its width in pixels and opacity (0 for none).</summary>
        public static (double Pixels, double Alpha) Halo(double magnitude, double from = 2.0)
        {
            if (magnitude >= from) return (0, 0);
            double k = Math.Min(1, (from - magnitude) / 3.5);
            return (10 + 10 * k, 0.10 + 0.25 * k);
        }
    }
}
