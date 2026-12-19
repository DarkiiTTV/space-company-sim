using System;
using SpaceCompany.Core.Math;

namespace SpaceCompany.Core.Sky
{
    using Math = System.Math;

    /// <summary>
    /// Pictures for the sky, drawn in code so the game ships no image files: the Milky Way, the Moon's face,
    /// the Sun's glare and the soft dot every star is drawn with. All return RGBA bytes, bottom row first
    /// (the order Unity's textures use), colour in display (sRGB) values and straight alpha.
    /// </summary>
    public static class SkyTextures
    {
        // ---------------------------------------------------------------- Milky Way

        /// <summary>
        /// The glow of the Milky Way and the Magellanic Clouds as an equirectangular map of the sky:
        /// x is right ascension (0 at the left edge, increasing to the right), y is declination from −90° at the bottom.
        /// Clumpy star clouds, dark dust lanes and a warm bulge towards Sagittarius. Faint on purpose.
        /// </summary>
        public static byte[] MilkyWay(int width, int height, int seed, float brightness = 1f)
        {
            var pixels = new byte[width * height * 4];
            var noise = new ValueNoise(seed);
            var dither = new Random(seed ^ 0x5bd1e995);

            // Large and Small Magellanic Clouds, and the Andromeda galaxy.
            var lmc = SkyMath.FromRaDec(80.9 * Angles.Deg2Rad, -69.75 * Angles.Deg2Rad);
            var smc = SkyMath.FromRaDec(13.2 * Angles.Deg2Rad, -72.8 * Angles.Deg2Rad);
            var m31 = SkyMath.FromRaDec(10.7 * Angles.Deg2Rad, 41.27 * Angles.Deg2Rad);

            for (int y = 0; y < height; y++)
            {
                double dec = (-90 + 180 * (y + 0.5) / height) * Angles.Deg2Rad;
                for (int x = 0; x < width; x++)
                {
                    double ra = 2 * Math.PI * (x + 0.5) / width;
                    var dir = SkyMath.FromRaDec(ra, dec);
                    var g = SkyMath.EquatorialToGalactic(dir);
                    double l = Math.Atan2(g.Y, g.X) * Angles.Rad2Deg;
                    double b = Math.Asin(SkyMath.Clamp(g.Z, -1, 1)) * Angles.Rad2Deg;

                    double disc = Math.Exp(-0.5 * Sq(b / 5.5));
                    double along = 0.32 + 0.68 * Math.Exp(-0.5 * Sq(l / 60)) + 0.22 * Math.Exp(-0.5 * Sq((Math.Abs(l) - 78) / 22));
                    double bulge = Math.Exp(-0.5 * (Sq(l / 13) + Sq(b / 9))) * 0.85;
                    double halo = Math.Exp(-0.5 * Sq(b / 18)) * 0.10;
                    double clouds = Cloud(dir, lmc, 4.2, 0.55) + Cloud(dir, smc, 2.0, 0.32) + Cloud(dir, m31, 0.7, 0.16, 2.8, 38);
                    double baseLight = disc * along + bulge + halo + clouds;

                    double r = 0, gr = 0, bl = 0;
                    if (baseLight > 0.004)
                    {
                        // Star clouds: big soft clumps and finer grain.
                        double clump = noise.Fbm(dir.X * 3.5, dir.Y * 3.5, dir.Z * 3.5, 5);
                        double grain = noise.Fbm(dir.X * 22 + 17, dir.Y * 22 + 5, dir.Z * 22 - 9, 3);
                        double light = baseLight * (0.35 + 1.3 * clump * clump) * (0.75 + 0.5 * grain);

                        // Dust lanes along the plane (the Great Rift is strongest from Cygnus to Sagittarius).
                        double laneShape = Math.Exp(-0.5 * Sq((b - 0.8 + 1.5 * (noise.Fbm(dir.X * 2 + 3, dir.Y * 2, dir.Z * 2, 2) - 0.5)) / 2.6));
                        double laneNoise = Smooth(0.38, 0.7, noise.Fbm(dir.X * 7 - 4, dir.Y * 7 + 8, dir.Z * 7 + 2, 4));
                        double rift = (l > -15 && l < 75) ? 0.9 : 0.55;
                        light *= 1 - rift * laneShape * laneNoise;

                        // Warm towards the bulge and in dusty patches, blue-white elsewhere.
                        double warm = SkyMath.Clamp(bulge / Math.Max(1e-6, disc * along + bulge) + 0.25 * laneShape * laneNoise, 0, 1);
                        double intensity = light * 0.19 * brightness;
                        r = intensity * (0.78 + 0.27 * warm);
                        gr = intensity * (0.83 + 0.07 * warm);
                        bl = intensity * (1.00 - 0.28 * warm);
                    }

                    int i = (y * width + x) * 4;
                    double d = dither.NextDouble() - 0.5;
                    pixels[i] = ToByte(r, d);
                    pixels[i + 1] = ToByte(gr, d);
                    pixels[i + 2] = ToByte(bl, d);
                    pixels[i + 3] = 255;
                }
            }
            return pixels;
        }

        /// <summary>A soft blob around <paramref name="centre"/>, optionally stretched along a position angle (degrees east of north).</summary>
        private static double Cloud(Vector3d dir, Vector3d centre, double radiusDeg, double strength, double stretch = 1, double positionAngleDeg = 0)
        {
            if (Vector3d.Dot(dir, centre) < Math.Cos(radiusDeg * 3 * stretch * Angles.Deg2Rad)) return 0;
            double angle = SkyMath.Separation(dir, centre) * Angles.Rad2Deg;
            double r = angle / radiusDeg;
            if (stretch != 1)
            {
                SkyMath.ToRaDec(centre, out double ra, out double dec);
                var north = new Vector3d(-Math.Sin(dec) * Math.Cos(ra), -Math.Sin(dec) * Math.Sin(ra), Math.Cos(dec));
                var east = new Vector3d(-Math.Sin(ra), Math.Cos(ra), 0);
                double pa = positionAngleDeg * Angles.Deg2Rad;
                var axis = north * Math.Cos(pa) + east * Math.Sin(pa);
                double along = Vector3d.Dot(dir - centre, axis) * Angles.Rad2Deg;
                double across = Math.Sqrt(Math.Max(0, angle * angle - along * along));
                r = Math.Sqrt(Sq(along / (radiusDeg * stretch)) + Sq(across / radiusDeg));
            }
            return strength * Math.Exp(-r * r);
        }

        // ---------------------------------------------------------------- Moon

        /// <summary>
        /// The Moon's near side lit from a direction given in the picture's frame: x to the right, y up, z towards the viewer.
        /// Dark maria where they really are (north up, Mare Crisium on the right), bright highlands and the ray crater Tycho.
        /// Alpha covers the whole disc, so the dark part hides the stars behind it. Set <paramref name="mirror"/> when the
        /// picture will be seen flipped left to right.
        /// </summary>
        public static byte[] Moon(int size, double lightX, double lightY, double lightZ, bool mirror = false, double discFraction = 0.92) =>
            Moon(size, lightX, lightY, lightZ, MoonAlbedoMap(size, mirror, discFraction), discFraction);

        /// <summary>The Moon's surface brightness for each pixel of a <paramref name="size"/>-square picture. Slow: make it once and keep it.</summary>
        public static float[] MoonAlbedoMap(int size, bool mirror = false, double discFraction = 0.92)
        {
            var map = new float[size * size];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    double x = ((px + 0.5) / size * 2 - 1) / discFraction;
                    double y = ((py + 0.5) / size * 2 - 1) / discFraction;
                    map[py * size + px] = x * x + y * y > 1.1 ? 0 : (float)MoonAlbedo(mirror ? -x : x, y);
                }
            }
            return map;
        }

        /// <summary>The Moon lit from a direction, using a brightness map from <see cref="MoonAlbedoMap"/>. Quick enough to redo as the phase changes.</summary>
        public static byte[] Moon(int size, double lightX, double lightY, double lightZ, float[] albedoMap, double discFraction = 0.92)
        {
            var pixels = new byte[size * size * 4];
            double lm = Math.Sqrt(lightX * lightX + lightY * lightY + lightZ * lightZ);
            if (lm < 1e-9) lm = 1;
            lightX /= lm;
            lightY /= lm;
            lightZ /= lm;
            double edge = 1.5 / (size * discFraction); // antialiasing width in disc units

            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    double x = ((px + 0.5) / size * 2 - 1) / discFraction;
                    double y = ((py + 0.5) / size * 2 - 1) / discFraction;
                    double rr = x * x + y * y;
                    int i = (py * size + px) * 4;
                    double coverage = SkyMath.Clamp((1 - Math.Sqrt(rr)) / edge + 0.5, 0, 1);
                    if (coverage <= 0) continue;

                    double z = Math.Sqrt(Math.Max(0, 1 - rr));
                    double mu0 = x * lightX + y * lightY + z * lightZ; // cosine of the Sun's angle at this point
                    double mu = Math.Max(z, 0.05);
                    // Lommel-Seeliger: the full Moon is about as bright at its edge as at its centre.
                    double light = mu0 > 0 ? 2 * mu0 / (mu0 + mu) : 0;
                    // A soft terminator, and faint earthshine on the dark side.
                    light = light * Smooth(-0.02, 0.06, mu0) + 0.018;

                    double v = SkyMath.Clamp(0.92 * albedoMap[py * size + px] * light, 0, 1);
                    pixels[i] = ToByte(v * 1.00, 0);
                    pixels[i + 1] = ToByte(v * 0.97, 0);
                    pixels[i + 2] = ToByte(v * 0.92, 0);
                    pixels[i + 3] = (byte)Math.Round(255 * coverage);
                }
            }
            return pixels;
        }

        // Maria as soft ellipses in disc coordinates (x right/east on the picture, y up/north): centre, radii, darkness.
        private static readonly double[][] Maria =
        {
            new[] { -0.55, 0.18, 0.36, 0.48, 0.42 }, // Oceanus Procellarum
            new[] { -0.26, 0.52, 0.30, 0.22, 0.48 }, // Imbrium
            new[] { 0.27, 0.42, 0.17, 0.16, 0.46 },  // Serenitatis
            new[] { 0.40, 0.12, 0.22, 0.17, 0.44 },  // Tranquillitatis
            new[] { 0.73, 0.28, 0.10, 0.12, 0.48 },  // Crisium
            new[] { 0.62, -0.10, 0.12, 0.17, 0.36 }, // Fecunditatis
            new[] { 0.44, -0.27, 0.10, 0.09, 0.36 }, // Nectaris
            new[] { -0.16, -0.36, 0.20, 0.13, 0.36 },// Nubium
            new[] { -0.55, -0.40, 0.10, 0.10, 0.40 },// Humorum
            new[] { 0.02, 0.80, 0.42, 0.06, 0.30 },  // Frigoris
            new[] { -0.08, 0.10, 0.10, 0.10, 0.30 }, // Insularum and Vaporum
        };

        private static readonly ValueNoise MoonNoise = new ValueNoise(1969);

        internal static double MoonAlbedo(double x, double y)
        {
            // Overlapping maria merge softly instead of stacking up.
            double light = 1;
            foreach (var m in Maria)
            {
                double wobble = 0.75 + 0.5 * MoonNoise.Fbm(x * 5 + m[0] * 9, y * 5 + m[1] * 9, 0.5, 3);
                double d = (Sq((x - m[0]) / m[2]) + Sq((y - m[1]) / m[3])) * wobble;
                light *= 1 - m[4] * 0.85 * Math.Exp(-d * d * 0.8);
            }
            double albedo = 0.74 * light;
            albedo *= 0.88 + 0.24 * MoonNoise.Fbm(x * 12, y * 12, 3.1, 4);

            // Tycho and Copernicus: small bright craters, Tycho with faint, broken rays.
            double tycho = Math.Sqrt(Sq(x + 0.12) + Sq(y + 0.70));
            double copernicus = Math.Sqrt(Sq(x + 0.30) + Sq(y - 0.17));
            albedo += 0.16 * Math.Exp(-Sq(tycho / 0.035)) + 0.10 * Math.Exp(-Sq(copernicus / 0.03));
            double rayAngle = Math.Atan2(y + 0.70, x + 0.12);
            double rays = Math.Pow(Math.Max(0, Math.Sin(rayAngle * 9 + 0.7)), 10) * Math.Exp(-tycho / 0.45)
                          * MoonNoise.Fbm(x * 9 + 2, y * 9 - 1, 7.7, 2) * 0.09;
            return SkyMath.Clamp(albedo + rays, 0.12, 1);
        }

        // ---------------------------------------------------------------- Sun and glows

        /// <summary>
        /// The Sun: a white-hot, limb-darkened disc of <paramref name="discFraction"/> of the picture's half-width,
        /// inside a soft glare with faint rays.
        /// </summary>
        public static byte[] Sun(int size, double discFraction)
        {
            var pixels = new byte[size * size * 4];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    double x = (px + 0.5) / size * 2 - 1, y = (py + 0.5) / size * 2 - 1;
                    double r = Math.Sqrt(x * x + y * y);
                    double rd = r / discFraction;
                    double disc = SkyMath.Clamp((1 - rd) * discFraction * size * 0.5 + 0.5, 0, 1);
                    double limb = 0.75 + 0.25 * Math.Sqrt(Math.Max(0, 1 - rd * rd));
                    double angle = Math.Atan2(y, x);
                    double rays = (Math.Pow(Math.Abs(Math.Cos(angle * 3)), 60) + 0.5 * Math.Pow(Math.Abs(Math.Cos(angle * 7 + 0.4)), 80))
                                  * Math.Exp(-r / 0.3);
                    double outside = r > discFraction ? 1 : 0;
                    double glare = outside * (0.9 * Math.Exp(-(r - discFraction) / 0.03) + 0.45 * Math.Exp(-r / 0.11) + 0.16 * Math.Exp(-r / 0.32))
                                   + 0.22 * rays;
                    glare *= Smooth(1.0, 0.75, r); // fade out before the edge of the picture

                    double a = SkyMath.Clamp(disc + (1 - disc) * glare, 0, 1);
                    double warm = disc > 0.5 ? 0 : 1;
                    int i = (py * size + px) * 4;
                    double brightness = disc * limb + (1 - disc);
                    pixels[i] = ToByte(brightness, 0);
                    pixels[i + 1] = ToByte(brightness * (1 - 0.06 * warm), 0);
                    pixels[i + 2] = ToByte(brightness * (1 - 0.16 * warm), 0);
                    pixels[i + 3] = ToByte(a, 0);
                }
            }
            return pixels;
        }

        /// <summary>
        /// A soft white dot, transparent at the edges. Every star is one of these, drawn only two to four pixels
        /// wide, so the profile is broad: a narrow one would mostly fall between pixels and the star would flicker.
        /// </summary>
        public static byte[] Dot(int size)
        {
            var pixels = new byte[size * size * 4];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    double x = (px + 0.5) / size * 2 - 1, y = (py + 0.5) / size * 2 - 1;
                    double r2 = x * x + y * y;
                    double a = Math.Exp(-r2 / (2 * 0.42 * 0.42)) * Smooth(1.0, 0.7, Math.Sqrt(r2));
                    int i = (py * size + px) * 4;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
                    pixels[i + 3] = ToByte(Math.Min(1, a), 0);
                }
            }
            return pixels;
        }

        /// <summary>A wide, soft glow that falls off smoothly to nothing at the edge: for glare and halos.</summary>
        public static byte[] Glow(int size)
        {
            var pixels = new byte[size * size * 4];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    double x = (px + 0.5) / size * 2 - 1, y = (py + 0.5) / size * 2 - 1;
                    double r = Math.Sqrt(x * x + y * y);
                    double a = (1 / (1 + Sq(r / 0.06)) * 0.8 + Math.Exp(-r / 0.25) * 0.35) * Smooth(1.0, 0.6, r);
                    int i = (py * size + px) * 4;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
                    pixels[i + 3] = ToByte(Math.Min(1, a), 0);
                }
            }
            return pixels;
        }

        // ---------------------------------------------------------------- helpers

        private static double Sq(double v) => v * v;

        /// <summary>Hermite step from edge0 to edge1 (either order).</summary>
        internal static double Smooth(double edge0, double edge1, double x)
        {
            double t = SkyMath.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
            return t * t * (3 - 2 * t);
        }

        private static byte ToByte(double v, double dither)
        {
            double b = Math.Round(v * 255 + dither);
            return (byte)(b < 0 ? 0 : (b > 255 ? 255 : b));
        }
    }

    /// <summary>Smooth 3D value noise in [0, 1] with fractal sums. Same seed, same pattern.</summary>
    internal sealed class ValueNoise
    {
        private readonly uint _seed;

        public ValueNoise(int seed) => _seed = (uint)seed * 0x9E3779B9u + 0x7F4A7C15u;

        public double Fbm(double x, double y, double z, int octaves)
        {
            double sum = 0, amplitude = 0.5, total = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += amplitude * Noise(x, y, z, (uint)o);
                total += amplitude;
                x = x * 2.03 + 11.3;
                y = y * 2.03 - 7.1;
                z = z * 2.03 + 3.7;
                amplitude *= 0.5;
            }
            return sum / total;
        }

        private double Noise(double x, double y, double z, uint octave)
        {
            int xi = (int)System.Math.Floor(x), yi = (int)System.Math.Floor(y), zi = (int)System.Math.Floor(z);
            double xf = x - xi, yf = y - yi, zf = z - zi;
            double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf), w = zf * zf * (3 - 2 * zf);
            double c000 = Hash(xi, yi, zi, octave), c100 = Hash(xi + 1, yi, zi, octave);
            double c010 = Hash(xi, yi + 1, zi, octave), c110 = Hash(xi + 1, yi + 1, zi, octave);
            double c001 = Hash(xi, yi, zi + 1, octave), c101 = Hash(xi + 1, yi, zi + 1, octave);
            double c011 = Hash(xi, yi + 1, zi + 1, octave), c111 = Hash(xi + 1, yi + 1, zi + 1, octave);
            double x00 = c000 + (c100 - c000) * u, x10 = c010 + (c110 - c010) * u;
            double x01 = c001 + (c101 - c001) * u, x11 = c011 + (c111 - c011) * u;
            double y0 = x00 + (x10 - x00) * v, y1 = x01 + (x11 - x01) * v;
            return y0 + (y1 - y0) * w;
        }

        private double Hash(int x, int y, int z, uint octave)
        {
            unchecked
            {
                uint h = _seed ^ (octave * 0x27d4eb2du);
                h ^= (uint)x * 0x8da6b343u;
                h ^= (uint)y * 0xd8163841u;
                h ^= (uint)z * 0xcb1ab31fu;
                h ^= h >> 15;
                h *= 0x2c1b3c6du;
                h ^= h >> 12;
                h *= 0x297a2d39u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (double)0xFFFFFF;
            }
        }
    }
}
