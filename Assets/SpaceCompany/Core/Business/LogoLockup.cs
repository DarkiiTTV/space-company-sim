using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    /// <summary>An RGBA image, bottom row first (the order Unity textures use), with straight alpha.</summary>
    public sealed class LogoImage
    {
        public LogoImage(int width, int height, byte[] rgba)
        {
            Width = width;
            Height = height;
            Rgba = rgba;
        }

        public int Width { get; }
        public int Height { get; }
        public byte[] Rgba { get; }
    }

    /// <summary>
    /// Renders the full logo: the badge and the company name in its lettering, arranged by the design's layout.
    /// The image is as tall as asked (taller if an accent sticks out) and as wide as the name needs.
    /// </summary>
    public static class LogoLockup
    {
        private const double Padding = 2;

        private readonly struct AccentStroke
        {
            public AccentStroke(Stroke line, double halfWidth)
            {
                Line = line;
                HalfWidth = halfWidth;
            }

            public Stroke Line { get; }
            public double HalfWidth { get; }
        }

        public static LogoImage Render(LogoDesign design, int height)
        {
            if (design == null) throw new ArgumentNullException(nameof(design));
            if (height < 8) throw new ArgumentOutOfRangeException(nameof(height));

            var layout = design.Layout;
            if (!design.ShowsName) layout = LogoLayout.BadgeOnly;
            if (layout == LogoLayout.BadgeOnly) return new LogoImage(height, height, LogoRaster.RenderRgba(design, height));

            // The name, in capital-height units.
            var strokes = new List<Stroke>();
            StrokeFont.Layout(design.Wordmark, design.Lettering, design.Spacing, strokes);
            double weight = LetteringInfo.Weight(design.Lettering);
            double minX = double.MaxValue, maxX = double.MinValue;
            foreach (var s in strokes)
            {
                minX = Math.Min(minX, Math.Min(s.X0, s.X1));
                maxX = Math.Max(maxX, Math.Max(s.X0, s.X1));
            }
            var accent = AccentStrokes(design.Accent, minX, maxX, weight);

            // Extent of everything drawn for the name, including stroke widths.
            double left = minX - weight / 2, right = maxX + weight / 2, bottom = -weight / 2, top = 1 + weight / 2;
            foreach (var s in strokes)
            {
                bottom = Math.Min(bottom, Math.Min(s.Y0, s.Y1) - weight / 2);
                top = Math.Max(top, Math.Max(s.Y0, s.Y1) + weight / 2);
            }
            foreach (var a in accent)
            {
                left = Math.Min(left, Math.Min(a.Line.X0, a.Line.X1) - a.HalfWidth);
                right = Math.Max(right, Math.Max(a.Line.X0, a.Line.X1) + a.HalfWidth);
                bottom = Math.Min(bottom, Math.Min(a.Line.Y0, a.Line.Y1) - a.HalfWidth);
                top = Math.Max(top, Math.Max(a.Line.Y0, a.Line.Y1) + a.HalfWidth);
            }

            // Place the badge and the name (pixel units, y up).
            double badge, cap, nameX, baseline, badgeX = 0, badgeY = 0;
            switch (layout)
            {
                case LogoLayout.BadgeAboveName:
                    badge = 0.62 * height;
                    cap = 0.15 * height;
                    badgeY = height - badge;
                    baseline = badgeY - 0.1 * height - cap;
                    double nameWidth = (right - left) * cap;
                    double width = Math.Max(badge, nameWidth);
                    badgeX = (width - badge) / 2;
                    nameX = (width - nameWidth) / 2 - left * cap;
                    break;
                case LogoLayout.NameOnly:
                    badge = 0;
                    cap = 0.5 * height;
                    baseline = (height - cap) / 2;
                    nameX = -left * cap;
                    break;
                default:
                    badge = height;
                    cap = 0.34 * height;
                    baseline = (height - cap) / 2;
                    nameX = badge + 0.2 * height - left * cap;
                    break;
            }

            // Canvas bounds: the badge box and the name's box, plus padding.
            double x0 = Math.Min(badge > 0 ? badgeX : double.MaxValue, nameX + left * cap) - Padding;
            double x1 = Math.Max(badge > 0 ? badgeX + badge : double.MinValue, nameX + right * cap) + Padding;
            double y0 = Math.Min(badge > 0 ? badgeY : double.MaxValue, baseline + bottom * cap);
            double y1 = Math.Max(badge > 0 ? badgeY + badge : double.MinValue, baseline + top * cap);
            if (layout != LogoLayout.NameOnly)
            {
                y0 = Math.Min(y0, 0);
                y1 = Math.Max(y1, height);
            }
            y0 -= Padding;
            y1 += Padding;
            int w = (int)Math.Ceiling(x1 - x0);
            int h = (int)Math.Ceiling(y1 - y0);
            var canvas = new Canvas(w, h);

            if (badge > 0)
            {
                int size = (int)Math.Round(badge);
                canvas.DrawImage(LogoRaster.RenderRgba(design, size), size, (int)Math.Round(badgeX - x0), (int)Math.Round(badgeY - y0));
            }

            double ox = nameX - x0, oy = baseline - y0;
            canvas.DrawStrokes(strokes, weight / 2, cap, ox, oy, design.Lettering == LetterStyle.Outline, design.NameColor);
            if (accent.Count > 0) canvas.DrawAccent(accent, cap, ox, oy, design.NameColor);
            return new LogoImage(w, h, canvas.ToBytes());
        }

        private static List<AccentStroke> AccentStrokes(NameAccent accent, double minX, double maxX, double weight)
        {
            var list = new List<AccentStroke>();
            double cx = (minX + maxX) / 2;
            switch (accent)
            {
                case NameAccent.Underline:
                    list.Add(new AccentStroke(new Stroke(minX - weight / 2, -0.32, maxX + weight / 2, -0.32), Math.Max(0.035, weight * 0.35)));
                    break;
                case NameAccent.Swoosh:
                {
                    // A tapering curve that dips under the name and flicks up past its end.
                    var p0 = (minX - 0.4, -0.12);
                    var p1 = (cx, -0.9);
                    var p2 = (maxX + 0.6, 0.18);
                    const int steps = 40;
                    var prev = p0;
                    for (int i = 1; i <= steps; i++)
                    {
                        double t = (double)i / steps;
                        var p = Bezier(p0, p1, p2, t);
                        double mid = t - 0.5 / steps;
                        double half = 0.11 * Math.Sin(Math.PI * Math.Pow(mid, 0.7));
                        list.Add(new AccentStroke(new Stroke(prev.Item1, prev.Item2, p.Item1, p.Item2), Math.Max(0.006, half)));
                        prev = p;
                    }
                    break;
                }
                case NameAccent.Orbit:
                {
                    // An orbit around the name, open at the top so it never crosses the letters, with a satellite.
                    // A superellipse keeps the ends round even around a long name.
                    const double n = 3;
                    double rx = (maxX - minX) / 2 + 0.6, ry = 0.85;
                    double a = Math.Acos(Math.Pow(Math.Min(0.999, (maxX - cx + 0.32) / rx), n / 2));
                    double from = Math.PI - a, to = 2 * Math.PI + a;
                    const int steps = 64;
                    double half = Math.Max(0.03, weight * 0.28);
                    (double, double) At(double angle)
                    {
                        double c = Math.Cos(angle), s = Math.Sin(angle);
                        return (cx + rx * Math.Sign(c) * Math.Pow(Math.Abs(c), 2 / n), 0.5 + ry * Math.Sign(s) * Math.Pow(Math.Abs(s), 2 / n));
                    }
                    var (px, py) = At(from);
                    for (int i = 1; i <= steps; i++)
                    {
                        var (x, y) = At(from + (to - from) * i / steps);
                        list.Add(new AccentStroke(new Stroke(px, py, x, y), half));
                        px = x;
                        py = y;
                    }
                    list.Add(new AccentStroke(new Stroke(px, py, px, py), Math.Max(0.09, half * 2.6)));
                    break;
                }
            }
            return list;
        }

        private static (double, double) Bezier((double, double) a, (double, double) b, (double, double) c, double t)
        {
            double u = 1 - t;
            return (u * u * a.Item1 + 2 * u * t * b.Item1 + t * t * c.Item1, u * u * a.Item2 + 2 * u * t * b.Item2 + t * t * c.Item2);
        }

        /// <summary>A float RGBA canvas with straight alpha, y up.</summary>
        private sealed class Canvas
        {
            private readonly int _w, _h;
            private readonly double[] _r, _g, _b, _a;

            public Canvas(int w, int h)
            {
                _w = w;
                _h = h;
                _r = new double[w * h];
                _g = new double[w * h];
                _b = new double[w * h];
                _a = new double[w * h];
            }

            private void Over(int i, double cr, double cg, double cb, double alpha)
            {
                if (alpha <= 0) return;
                double outA = alpha + _a[i] * (1 - alpha);
                if (outA <= 0) return;
                double keep = _a[i] * (1 - alpha);
                _r[i] = (cr * alpha + _r[i] * keep) / outA;
                _g[i] = (cg * alpha + _g[i] * keep) / outA;
                _b[i] = (cb * alpha + _b[i] * keep) / outA;
                _a[i] = outA;
            }

            public void DrawImage(byte[] rgba, int size, int ox, int oy)
            {
                for (int y = 0; y < size; y++)
                {
                    int cy = oy + y;
                    if (cy < 0 || cy >= _h) continue;
                    for (int x = 0; x < size; x++)
                    {
                        int cx = ox + x;
                        if (cx < 0 || cx >= _w) continue;
                        int s = (y * size + x) * 4;
                        Over(cy * _w + cx, rgba[s], rgba[s + 1], rgba[s + 2], rgba[s + 3] / 255.0);
                    }
                }
            }

            /// <summary>Strokes of one width, merged so overlaps don't darken: distance to the nearest centre line.</summary>
            public void DrawStrokes(List<Stroke> strokes, double halfWidth, double scale, double ox, double oy, bool outline, Rgb color)
            {
                var distance = new double[_w * _h];
                for (int i = 0; i < distance.Length; i++) distance[i] = double.MaxValue;
                double hw = halfWidth * scale;
                foreach (var s in strokes)
                {
                    StampDistance(distance, ox + s.X0 * scale, oy + s.Y0 * scale, ox + s.X1 * scale, oy + s.Y1 * scale, hw + 1.5);
                }
                double line = Math.Max(0.9, hw * 0.3);
                for (int i = 0; i < distance.Length; i++)
                {
                    double d = distance[i];
                    if (d == double.MaxValue) continue;
                    double sdf = outline ? Math.Abs(d - hw + line) - line : d - hw;
                    Over(i, color.R, color.G, color.B, Coverage(sdf));
                }
            }

            public void DrawAccent(List<AccentStroke> strokes, double scale, double ox, double oy, Rgb color)
            {
                var cover = new double[_w * _h];
                foreach (var a in strokes)
                {
                    var s = a.Line;
                    double hw = a.HalfWidth * scale;
                    StampCoverage(cover, ox + s.X0 * scale, oy + s.Y0 * scale, ox + s.X1 * scale, oy + s.Y1 * scale, hw);
                }
                for (int i = 0; i < cover.Length; i++) Over(i, color.R, color.G, color.B, cover[i]);
            }

            private void StampDistance(double[] distance, double ax, double ay, double bx, double by, double reach)
            {
                Bounds(ax, ay, bx, by, reach, out int xa, out int xb, out int ya, out int yb);
                for (int y = ya; y <= yb; y++)
                {
                    for (int x = xa; x <= xb; x++)
                    {
                        double d = SegmentDistance(x + 0.5, y + 0.5, ax, ay, bx, by);
                        int i = y * _w + x;
                        if (d < distance[i]) distance[i] = d;
                    }
                }
            }

            private void StampCoverage(double[] cover, double ax, double ay, double bx, double by, double hw)
            {
                Bounds(ax, ay, bx, by, hw + 1.5, out int xa, out int xb, out int ya, out int yb);
                for (int y = ya; y <= yb; y++)
                {
                    for (int x = xa; x <= xb; x++)
                    {
                        double c = Coverage(SegmentDistance(x + 0.5, y + 0.5, ax, ay, bx, by) - hw);
                        int i = y * _w + x;
                        if (c > cover[i]) cover[i] = c;
                    }
                }
            }

            private void Bounds(double ax, double ay, double bx, double by, double reach, out int xa, out int xb, out int ya, out int yb)
            {
                xa = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - reach));
                xb = Math.Min(_w - 1, (int)Math.Ceiling(Math.Max(ax, bx) + reach));
                ya = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - reach));
                yb = Math.Min(_h - 1, (int)Math.Ceiling(Math.Max(ay, by) + reach));
            }

            private static double SegmentDistance(double px, double py, double ax, double ay, double bx, double by)
            {
                double dx = bx - ax, dy = by - ay;
                double len2 = dx * dx + dy * dy;
                double t = len2 > 1e-12 ? Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / len2)) : 0;
                double ex = px - (ax + dx * t), ey = py - (ay + dy * t);
                return Math.Sqrt(ex * ex + ey * ey);
            }

            private static double Coverage(double distance) => Math.Max(0, Math.Min(1, 0.5 - distance));

            public byte[] ToBytes()
            {
                var bytes = new byte[_w * _h * 4];
                for (int i = 0; i < _a.Length; i++)
                {
                    bytes[i * 4] = (byte)Math.Round(Math.Max(0, Math.Min(255, _r[i])));
                    bytes[i * 4 + 1] = (byte)Math.Round(Math.Max(0, Math.Min(255, _g[i])));
                    bytes[i * 4 + 2] = (byte)Math.Round(Math.Max(0, Math.Min(255, _b[i])));
                    bytes[i * 4 + 3] = (byte)Math.Round(Math.Max(0, Math.Min(1, _a[i])) * 255);
                }
                return bytes;
            }
        }
    }
}
