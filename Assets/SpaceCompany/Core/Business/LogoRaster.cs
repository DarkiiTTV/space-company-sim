using System;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    /// <summary>
    /// Draws a <see cref="LogoDesign"/> into an RGBA image using signed distance functions,
    /// so edges are smooth at any size.
    /// </summary>
    public static class LogoRaster
    {
        private struct V2
        {
            public double X, Y;
            public V2(double x, double y) { X = x; Y = y; }
            public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
            public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
            public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
            public double Length => Math.Sqrt(X * X + Y * Y);
            public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        }

        private static readonly V2[] ShieldOutline = BuildShield();
        private static readonly V2[] DiamondOutline = { new V2(0, 0.95), new V2(0.95, 0), new V2(0, -0.95), new V2(-0.95, 0) };
        private static readonly V2[] StarOutline = BuildStar(0.64, 0.26);
        private static readonly V2[] RocketOutline =
        {
            new V2(0, 0.68), new V2(0.11, 0.50), new V2(0.15, 0.30), new V2(0.15, -0.20), new V2(0.36, -0.46),
            new V2(0.36, -0.58), new V2(0.15, -0.44), new V2(0.10, -0.52), new V2(-0.10, -0.52), new V2(-0.15, -0.44),
            new V2(-0.36, -0.58), new V2(-0.36, -0.46), new V2(-0.15, -0.20), new V2(-0.15, 0.30), new V2(-0.11, 0.50),
        };
        private static readonly V2[] Chevron =
        {
            new V2(-0.56, -0.06), new V2(0, 0.40), new V2(0.56, -0.06), new V2(0.56, -0.28), new V2(0, 0.18), new V2(-0.56, -0.28),
        };
        private static readonly V2[] TriangleOuter = { new V2(0, 0.64), new V2(0.62, -0.46), new V2(-0.62, -0.46) };
        private static readonly V2[] TriangleInner = { new V2(0, 0.26), new V2(0.30, -0.27), new V2(-0.30, -0.27) };

        /// <summary>
        /// Renders the logo as size x size RGBA bytes, bottom row first (the order Unity textures use).
        /// Outside the badge is transparent.
        /// </summary>
        public static byte[] RenderRgba(LogoDesign design, int size)
        {
            if (design == null) throw new ArgumentNullException(nameof(design));
            if (size < 8) throw new ArgumentOutOfRangeException(nameof(size));

            var pixels = new byte[size * size * 4];
            double pixel = 2.0 / size;
            var bg = design.Background;
            var fg = design.Foreground;
            double scale = design.Shape == LogoShape.Diamond ? 0.76 : design.Shape == LogoShape.Shield ? 0.92 : 1.0;
            var offset = design.Shape == LogoShape.Shield ? new V2(0, 0.05) : new V2(0, 0);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new V2((x + 0.5) * pixel - 1, (y + 0.5) * pixel - 1);
                    double shape = ShapeDistance(design.Shape, p);
                    double alpha = Coverage(shape, pixel);

                    double r = bg.R, g = bg.G, b = bg.B;
                    if (alpha > 0)
                    {
                        if (design.Border)
                        {
                            double ring = Math.Abs(shape + 0.075) - 0.022;
                            Blend(ref r, ref g, ref b, fg, Coverage(ring, pixel));
                        }
                        // Symbols are drawn in a frame scaled to fit the badge.
                        var q = (p - offset) * (1 / scale);
                        if (design.Symbol == LogoSymbol.Orbit)
                        {
                            // Saturn-style: the ring passes in front of the planet with a small gap.
                            Blend(ref r, ref g, ref b, fg, Coverage(scale * Math.Max(Circle(q, 0.30), -OrbitGap(q)), pixel));
                            Blend(ref r, ref g, ref b, fg, Coverage(scale * OrbitRing(q), pixel));
                            Blend(ref r, ref g, ref b, fg, Coverage(scale * Circle(q - new V2(0.443, 0.385), 0.075), pixel));
                        }
                        else
                        {
                            Blend(ref r, ref g, ref b, fg, Coverage(scale * SymbolDistance(design.Symbol, q), pixel));
                        }
                    }

                    int i = (y * size + x) * 4;
                    pixels[i] = (byte)Math.Round(r);
                    pixels[i + 1] = (byte)Math.Round(g);
                    pixels[i + 2] = (byte)Math.Round(b);
                    pixels[i + 3] = (byte)Math.Round(alpha * 255);
                }
            }
            return pixels;
        }

        private static void Blend(ref double r, ref double g, ref double b, Rgb color, double amount)
        {
            if (amount <= 0) return;
            r += (color.R - r) * amount;
            g += (color.G - g) * amount;
            b += (color.B - b) * amount;
        }

        /// <summary>How much of a pixel a shape covers, from its signed distance (negative inside).</summary>
        private static double Coverage(double distance, double pixel) => Math.Max(0, Math.Min(1, 0.5 - distance / pixel));

        private static double ShapeDistance(LogoShape shape, V2 p)
        {
            switch (shape)
            {
                case LogoShape.Shield: return Polygon(ShieldOutline, p);
                case LogoShape.Hexagon: return Hexagon(new V2(p.Y, p.X), 0.82);
                case LogoShape.Square: return RoundBox(p, 0.80, 0.80, 0.14);
                case LogoShape.Diamond: return Polygon(DiamondOutline, p) - 0.0;
                default: return Circle(p, 0.94);
            }
        }

        private static double SymbolDistance(LogoSymbol symbol, V2 p)
        {
            switch (symbol)
            {
                case LogoSymbol.Star:
                    return Polygon(StarOutline, p - new V2(0, -0.03));
                case LogoSymbol.Rocket:
                {
                    var q = Rotate(p, 0.6); // lean towards the upper right
                    return Math.Max(Polygon(RocketOutline, q), -Circle(q - new V2(0, 0.12), 0.065));
                }
                case LogoSymbol.Chevrons:
                    return Math.Min(Polygon(Chevron, p - new V2(0, 0.17)), Polygon(Chevron, p - new V2(0, -0.27)));
                case LogoSymbol.Crescent:
                    return Math.Min(Math.Max(Circle(p, 0.56), -Circle(p - new V2(0.24, 0.14), 0.47)),
                                    Circle(p - new V2(0.34, 0.30), 0.08));
                case LogoSymbol.Delta:
                    return Math.Max(Polygon(TriangleOuter, p), -Polygon(TriangleInner, p));
                case LogoSymbol.Globe:
                {
                    double outline = Math.Abs(Circle(p, 0.56)) - 0.045;
                    double equator = Math.Max(Math.Abs(p.Y) - 0.035, Circle(p, 0.56));
                    double meridian = Math.Abs(Ellipse(p, 0.24, 0.56)) - 0.04;
                    double parallel = Math.Max(Math.Abs(Math.Abs(p.Y) - 0.30) - 0.03, Circle(p, 0.56));
                    return Math.Min(Math.Min(outline, equator), Math.Min(meridian, parallel));
                }
                default:
                    return Circle(p, 0.3);
            }
        }

        private static double OrbitRing(V2 p) => Math.Abs(Ellipse(Rotate(p, -0.45), 0.74, 0.24)) - 0.045;

        /// <summary>Area around the front half of the ring that is cut out of the planet.</summary>
        private static double OrbitGap(V2 p)
        {
            var q = Rotate(p, -0.45);
            double band = Math.Abs(Ellipse(q, 0.74, 0.24)) - 0.095;
            return q.Y < 0 ? band : 1;
        }

        private static double Circle(V2 p, double r) => p.Length - r;

        private static double RoundBox(V2 p, double bx, double by, double r)
        {
            double qx = Math.Abs(p.X) - bx + r, qy = Math.Abs(p.Y) - by + r;
            double outside = new V2(Math.Max(qx, 0), Math.Max(qy, 0)).Length;
            return outside + Math.Min(Math.Max(qx, qy), 0) - r;
        }

        /// <summary>Regular hexagon with flat top and bottom; r is the distance from centre to an edge.</summary>
        private static double Hexagon(V2 p, double r)
        {
            const double kx = -0.866025404, ky = 0.5, kz = 0.577350269;
            p = new V2(Math.Abs(p.X), Math.Abs(p.Y));
            double d = 2 * Math.Min(kx * p.X + ky * p.Y, 0);
            p = new V2(p.X - d * kx, p.Y - d * ky);
            p = new V2(p.X - Math.Max(-kz * r, Math.Min(kz * r, p.X)), p.Y - r);
            return p.Length * Math.Sign(p.Y);
        }

        /// <summary>Approximate distance to an axis-aligned ellipse (first-order, good for thin rings).</summary>
        private static double Ellipse(V2 p, double a, double b)
        {
            double f = Math.Sqrt(p.X * p.X / (a * a) + p.Y * p.Y / (b * b));
            if (f < 1e-9) return -Math.Min(a, b);
            var grad = new V2(p.X / (a * a * f), p.Y / (b * b * f));
            return (f - 1) / Math.Max(grad.Length, 1e-9);
        }

        private static V2 Rotate(V2 p, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new V2(c * p.X - s * p.Y, s * p.X + c * p.Y);
        }

        /// <summary>Signed distance to a simple polygon (negative inside).</summary>
        private static double Polygon(V2[] v, V2 p)
        {
            double d = V2.Dot(p - v[0], p - v[0]);
            double s = 1;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i];
                var w = p - v[i];
                var b = w - e * Math.Max(0, Math.Min(1, V2.Dot(w, e) / V2.Dot(e, e)));
                d = Math.Min(d, V2.Dot(b, b));
                bool c1 = p.Y >= v[i].Y, c2 = p.Y < v[j].Y, c3 = e.X * w.Y > e.Y * w.X;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Math.Sqrt(d);
        }

        private static V2[] BuildStar(double outer, double inner)
        {
            var points = new V2[10];
            for (int i = 0; i < 10; i++)
            {
                double angle = Math.PI / 2 + i * Math.PI / 5;
                double r = i % 2 == 0 ? outer : inner;
                points[i] = new V2(Math.Cos(angle) * r, Math.Sin(angle) * r);
            }
            return points;
        }

        private static V2[] BuildShield()
        {
            // Flat top, straight sides, then curving in to a point at the bottom.
            const int curve = 10;
            var right = new V2[curve + 1];
            var start = new V2(0.80, 0.05);
            var control = new V2(0.80, -0.55);
            var end = new V2(0, -0.95);
            for (int i = 0; i <= curve; i++)
            {
                double t = (double)i / curve;
                right[i] = start * ((1 - t) * (1 - t)) + control * (2 * (1 - t) * t) + end * (t * t);
            }

            var points = new System.Collections.Generic.List<V2> { new V2(-0.80, 0.88), new V2(0.80, 0.88) };
            points.AddRange(right);
            for (int i = curve - 1; i >= 0; i--) points.Add(new V2(-right[i].X, right[i].Y));
            return points.ToArray();
        }
    }
}
