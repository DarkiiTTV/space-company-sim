using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    /// <summary>How the badge and the company name are arranged.</summary>
    public enum LogoLayout
    {
        BadgeBesideName,
        BadgeAboveName,
        NameOnly,
        BadgeOnly,
    }

    /// <summary>The lettering used for the company name (and for monogram badges).</summary>
    public enum LetterStyle
    {
        Geometric,
        Bold,
        Light,
        Slanted,
        Wide,
        Outline,
    }

    public enum LetterSpacing
    {
        Tight,
        Normal,
        Wide,
    }

    /// <summary>A line drawn with the name: under it, sweeping past it, or orbiting it.</summary>
    public enum NameAccent
    {
        None,
        Underline,
        Swoosh,
        Orbit,
    }

    public static class LetteringInfo
    {
        /// <summary>Stroke width as a share of the capital height.</summary>
        public static double Weight(LetterStyle style)
        {
            switch (style)
            {
                case LetterStyle.Bold: return 0.22;
                case LetterStyle.Light: return 0.075;
                case LetterStyle.Outline: return 0.24;
                case LetterStyle.Wide: return 0.14;
                case LetterStyle.Slanted: return 0.16;
                default: return 0.13;
            }
        }

        /// <summary>Horizontal stretch of each letter.</summary>
        public static double Stretch(LetterStyle style) => style == LetterStyle.Wide ? 1.4 : style == LetterStyle.Bold ? 1.08 : 1.0;

        /// <summary>Forward lean: how far the top of a capital moves right, as a share of its height.</summary>
        public static double Slant(LetterStyle style) => style == LetterStyle.Slanted ? 0.24 : 0;

        /// <summary>Gap between letters as a share of the capital height, on top of the stroke width.</summary>
        public static double Tracking(LetterSpacing spacing)
        {
            switch (spacing)
            {
                case LetterSpacing.Tight: return 0.06;
                case LetterSpacing.Wide: return 0.42;
                default: return 0.18;
            }
        }

        public static string Label(LetterStyle style)
        {
            switch (style)
            {
                case LetterStyle.Bold: return "Bold";
                case LetterStyle.Light: return "Light";
                case LetterStyle.Slanted: return "Slanted";
                case LetterStyle.Wide: return "Wide";
                case LetterStyle.Outline: return "Outline";
                default: return "Geometric";
            }
        }

        public static string Label(LetterSpacing spacing) =>
            spacing == LetterSpacing.Tight ? "Tight" : spacing == LetterSpacing.Wide ? "Wide" : "Normal";

        public static string Label(NameAccent accent)
        {
            switch (accent)
            {
                case NameAccent.Underline: return "Underline";
                case NameAccent.Swoosh: return "Swoosh";
                case NameAccent.Orbit: return "Orbit";
                default: return "None";
            }
        }

        public static string Label(LogoLayout layout)
        {
            switch (layout)
            {
                case LogoLayout.BadgeAboveName: return "Badge above name";
                case LogoLayout.NameOnly: return "Name only";
                case LogoLayout.BadgeOnly: return "Badge only";
                default: return "Badge beside name";
            }
        }
    }

    /// <summary>One straight piece of a letter's centre line, in capital-height units (baseline 0, cap 1).</summary>
    public readonly struct Stroke
    {
        public Stroke(double x0, double y0, double x1, double y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }

        public double X0 { get; }
        public double Y0 { get; }
        public double X1 { get; }
        public double Y1 { get; }
    }

    /// <summary>
    /// A small single-line font for capitals, digits and a few marks, drawn as centre lines and given
    /// weight when rendered. Designed for this game.
    /// </summary>
    public static class StrokeFont
    {
        private sealed class Glyph
        {
            public double Width;
            public readonly List<Stroke> Strokes = new List<Stroke>();
        }

        private const int ArcSteps = 14;
        public const double SpaceWidth = 0.42;

        private static readonly Dictionary<char, Glyph> Glyphs = Build();

        public static bool Supports(char c) => c == ' ' || Glyphs.ContainsKey(c);

        /// <summary>Upper-cases the text, strips accents and drops characters the font can't draw.</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            foreach (char raw in text.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark) continue;
                char c = char.ToUpperInvariant(raw);
                if (c == '\u2019' || c == '`') c = '\'';
                if (Supports(c)) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// Lays out text as strokes. Returns the advance width; strokes go into <paramref name="output"/>,
        /// already stretched and slanted for the style.
        /// </summary>
        public static double Layout(string text, LetterStyle style, LetterSpacing spacing, List<Stroke> output)
        {
            string s = Normalize(text);
            double stretch = LetteringInfo.Stretch(style);
            double slant = LetteringInfo.Slant(style);
            double gap = LetteringInfo.Tracking(spacing) + LetteringInfo.Weight(style);
            double x = 0;
            bool first = true;
            foreach (char c in s)
            {
                if (c == ' ')
                {
                    // A word gap is a space plus the usual gap between letters.
                    if (!first) x += SpaceWidth * stretch;
                    continue;
                }
                if (!first) x += gap;
                first = false;
                var glyph = Glyphs[c];
                foreach (var st in glyph.Strokes)
                {
                    output.Add(new Stroke(x + st.X0 * stretch + st.Y0 * slant, st.Y0, x + st.X1 * stretch + st.Y1 * slant, st.Y1));
                }
                x += glyph.Width * stretch;
            }
            return x;
        }

        /// <summary>Width of the text without drawing it.</summary>
        public static double Measure(string text, LetterStyle style, LetterSpacing spacing) =>
            Layout(text, style, spacing, new List<Stroke>());

        // ----- Glyph definitions ---------------------------------------------------------------------

        private static Dictionary<char, Glyph> Build()
        {
            var g = new Dictionary<char, Glyph>();

            Def(g, 'A', 0.76, L(0, 0, 0.38, 1, 0.76, 0), L(0.15, 0.36, 0.61, 0.36));
            Def(g, 'B', 0.64, L(0, 0, 0, 1, 0.34, 1), Arc(0.34, 0.76, 0.24, 0.24, 90, -90), L(0.34, 0.52, 0, 0.52),
                L(0, 0.52, 0.38, 0.52), Arc(0.38, 0.26, 0.26, 0.26, 90, -90), L(0.38, 0, 0, 0));
            Def(g, 'C', 0.82, Arc(0.46, 0.5, 0.46, 0.5, 42, 318));
            Def(g, 'D', 0.74, L(0.3, 0, 0, 0, 0, 1, 0.3, 1), Arc(0.3, 0.5, 0.44, 0.5, 90, -90));
            Def(g, 'E', 0.58, L(0.58, 1, 0, 1, 0, 0, 0.58, 0), L(0, 0.5, 0.48, 0.5));
            Def(g, 'F', 0.56, L(0.56, 1, 0, 1, 0, 0), L(0, 0.5, 0.46, 0.5));
            Def(g, 'G', 0.9, Arc(0.46, 0.5, 0.46, 0.5, 42, 360), L(0.92, 0.5, 0.52, 0.5));
            Def(g, 'H', 0.68, L(0, 0, 0, 1), L(0.68, 0, 0.68, 1), L(0, 0.5, 0.68, 0.5));
            Def(g, 'I', 0.0, L(0, 0, 0, 1));
            Def(g, 'J', 0.5, L(0.5, 1, 0.5, 0.26), Arc(0.25, 0.26, 0.25, 0.26, 0, -180));
            Def(g, 'K', 0.64, L(0, 0, 0, 1), L(0.62, 1, 0, 0.38), L(0.22, 0.58, 0.64, 0));
            Def(g, 'L', 0.54, L(0, 1, 0, 0, 0.54, 0));
            Def(g, 'M', 0.86, L(0, 0, 0, 1, 0.43, 0.32, 0.86, 1, 0.86, 0));
            Def(g, 'N', 0.7, L(0, 0, 0, 1, 0.7, 0, 0.7, 1));
            Def(g, 'O', 0.94, Arc(0.47, 0.5, 0.47, 0.5, 0, 360));
            Def(g, 'P', 0.62, L(0, 0, 0, 1, 0.35, 1), Arc(0.35, 0.735, 0.265, 0.265, 90, -90), L(0.35, 0.47, 0, 0.47));
            Def(g, 'Q', 0.94, Arc(0.47, 0.5, 0.47, 0.5, 0, 360), L(0.6, 0.24, 0.94, -0.06));
            Def(g, 'R', 0.64, L(0, 0, 0, 1, 0.35, 1), Arc(0.35, 0.735, 0.265, 0.265, 90, -90), L(0.35, 0.47, 0, 0.47),
                L(0.3, 0.47, 0.64, 0));
            Def(g, 'S', 0.64, Arc(0.32, 0.75, 0.29, 0.25, 28, 270), Arc(0.32, 0.25, 0.32, 0.25, 90, -152));
            Def(g, 'T', 0.68, L(0, 1, 0.68, 1), L(0.34, 1, 0.34, 0));
            Def(g, 'U', 0.68, L(0, 1, 0, 0.34), Arc(0.34, 0.34, 0.34, 0.34, 180, 360), L(0.68, 0.34, 0.68, 1));
            Def(g, 'V', 0.76, L(0, 1, 0.38, 0, 0.76, 1));
            Def(g, 'W', 1.04, L(0, 1, 0.25, 0, 0.52, 0.72, 0.79, 0, 1.04, 1));
            Def(g, 'X', 0.68, L(0, 1, 0.68, 0), L(0.68, 1, 0, 0));
            Def(g, 'Y', 0.72, L(0, 1, 0.36, 0.5, 0.72, 1), L(0.36, 0.5, 0.36, 0));
            Def(g, 'Z', 0.64, L(0, 1, 0.64, 1, 0, 0, 0.64, 0));

            Def(g, '0', 0.64, Arc(0.32, 0.5, 0.32, 0.5, 0, 360));
            Def(g, '1', 0.3, L(0.02, 0.8, 0.3, 1, 0.3, 0));
            Def(g, '2', 0.62, Arc(0.31, 0.7, 0.29, 0.3, 165, -28), L(0.566, 0.559, 0, 0, 0.62, 0));
            Def(g, '3', 0.62, Arc(0.3, 0.75, 0.27, 0.25, 160, -90), Arc(0.3, 0.26, 0.32, 0.26, 90, -160));
            Def(g, '4', 0.66, L(0.5, 0, 0.5, 1, 0, 0.3, 0.66, 0.3));
            Def(g, '5', 0.62, L(0.58, 1, 0.07, 1, 0.03, 0.58, 0.2, 0.6), Arc(0.3, 0.31, 0.32, 0.31, 108, -150));
            Def(g, '6', 0.64, Arc(0.32, 0.31, 0.32, 0.31, 0, 360), L(0.5, 1, 0.06, 0.42));
            Def(g, '7', 0.62, L(0, 1, 0.62, 1, 0.18, 0));
            Def(g, '8', 0.62, Arc(0.31, 0.76, 0.26, 0.24, 0, 360), Arc(0.31, 0.26, 0.31, 0.26, 0, 360));
            Def(g, '9', 0.64, Arc(0.32, 0.69, 0.32, 0.31, 0, 360), L(0.58, 0.6, 0.14, 0));

            Def(g, '-', 0.4, L(0.02, 0.45, 0.38, 0.45));
            Def(g, '.', 0.02, L(0.01, 0, 0.01, 0.005));
            Def(g, ',', 0.04, L(0.04, 0.02, 0, -0.16));
            Def(g, '\'', 0.02, L(0.01, 1, 0.01, 0.72));
            Def(g, '&', 0.56, L(0, 0.45, 0.56, 0.45), L(0.28, 0.17, 0.28, 0.73));
            Def(g, '+', 0.56, L(0, 0.45, 0.56, 0.45), L(0.28, 0.17, 0.28, 0.73));
            Def(g, '/', 0.5, L(0, 0, 0.5, 1));
            return g;
        }

        private static void Def(Dictionary<char, Glyph> glyphs, char c, double width, params List<(double, double)>[] lines)
        {
            var glyph = new Glyph { Width = width };
            foreach (var line in lines)
            {
                for (int i = 1; i < line.Count; i++)
                {
                    glyph.Strokes.Add(new Stroke(line[i - 1].Item1, line[i - 1].Item2, line[i].Item1, line[i].Item2));
                }
            }
            glyphs[c] = glyph;
        }

        /// <summary>A polyline through the given x, y pairs.</summary>
        private static List<(double, double)> L(params double[] xy)
        {
            var points = new List<(double, double)>();
            for (int i = 0; i + 1 < xy.Length; i += 2) points.Add((xy[i], xy[i + 1]));
            return points;
        }

        /// <summary>An elliptical arc from one angle to another in degrees (counter-clockwise when increasing).</summary>
        private static List<(double, double)> Arc(double cx, double cy, double rx, double ry, double fromDeg, double toDeg)
        {
            var points = new List<(double, double)>();
            int steps = Math.Max(2, (int)Math.Ceiling(ArcSteps * Math.Abs(toDeg - fromDeg) / 180.0));
            for (int i = 0; i <= steps; i++)
            {
                double a = (fromDeg + (toDeg - fromDeg) * i / steps) * Math.PI / 180;
                points.Add((cx + rx * Math.Cos(a), cy + ry * Math.Sin(a)));
            }
            return points;
        }
    }
}
