using System;
using System.Collections.Generic;
using System.Text;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    public enum LogoShape
    {
        Circle,
        Shield,
        Hexagon,
        Square,
        Diamond,
    }

    public enum LogoSymbol
    {
        Orbit,
        Star,
        Rocket,
        Chevrons,
        Crescent,
        Delta,
        Globe,
        /// <summary>The company's initials, in its lettering style.</summary>
        Monogram,
        Satellite,
        Comet,
        Constellation,
        Trajectory,
        Starburst,
    }

    /// <summary>An sRGB colour, 0-255 per channel.</summary>
    public readonly struct Rgb : IEquatable<Rgb>
    {
        public readonly byte R, G, B;

        public Rgb(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        /// <summary>Perceived brightness, 0 (black) to 1 (white).</summary>
        public double Luminance => (0.2126 * R + 0.7152 * G + 0.0722 * B) / 255.0;

        public string Hex => $"#{R:X2}{G:X2}{B:X2}";

        public bool Equals(Rgb other) => R == other.R && G == other.G && B == other.B;
        public override bool Equals(object obj) => obj is Rgb other && Equals(other);
        public override int GetHashCode() => (R << 16) | (G << 8) | B;
        public override string ToString() => Hex;
    }

    /// <summary>The colours offered in the logo designer.</summary>
    public static class LogoPalette
    {
        public static IReadOnlyList<Rgb> Colors { get; } = new[]
        {
            new Rgb(14, 22, 44),    // midnight
            new Rgb(24, 58, 112),   // navy
            new Rgb(46, 128, 214),  // sky
            new Rgb(22, 140, 136),  // teal
            new Rgb(46, 150, 82),   // green
            new Rgb(242, 196, 64),  // gold
            new Rgb(236, 142, 44),  // orange
            new Rgb(190, 34, 50),   // crimson
            new Rgb(112, 64, 170),  // purple
            new Rgb(176, 184, 196), // silver
            new Rgb(244, 245, 248), // white
            new Rgb(16, 16, 18),    // black
        };
    }

    /// <summary>
    /// A company logo: a badge (shape, symbol, two colours) and a wordmark (the name in a lettering style,
    /// with an optional accent line), arranged in one of a few layouts.
    /// </summary>
    public sealed class LogoDesign
    {
        public static readonly Rgb DefaultNameColor = new Rgb(244, 245, 248);

        public LogoDesign(LogoShape shape, LogoSymbol symbol, Rgb background, Rgb foreground, bool border,
            string wordmark = "", LogoLayout layout = LogoLayout.BadgeBesideName, LetterStyle lettering = LetterStyle.Geometric,
            LetterSpacing spacing = LetterSpacing.Normal, NameAccent accent = NameAccent.None, Rgb? nameColor = null)
        {
            Shape = shape;
            Symbol = symbol;
            Background = background;
            Foreground = foreground;
            Border = border;
            Wordmark = wordmark ?? "";
            Layout = layout;
            Lettering = lettering;
            Spacing = spacing;
            Accent = accent;
            NameColor = nameColor ?? DefaultNameColor;
        }

        public LogoShape Shape { get; }
        public LogoSymbol Symbol { get; }
        public Rgb Background { get; }
        public Rgb Foreground { get; }
        /// <summary>A thin inner ring following the badge's edge.</summary>
        public bool Border { get; }

        /// <summary>The name as written on the logo (usually the company name, perhaps shortened).</summary>
        public string Wordmark { get; }
        public LogoLayout Layout { get; }
        public LetterStyle Lettering { get; }
        public LetterSpacing Spacing { get; }
        public NameAccent Accent { get; }
        public Rgb NameColor { get; }

        public bool ShowsBadge => Layout != LogoLayout.NameOnly;
        public bool ShowsName => Layout != LogoLayout.BadgeOnly && StrokeFont.Normalize(Wordmark).Length > 0;

        /// <summary>Up to three initials from the wordmark, for monogram badges.</summary>
        public string Initials => InitialsOf(Wordmark);

        public LogoDesign With(LogoShape? shape = null, LogoSymbol? symbol = null, Rgb? background = null,
            Rgb? foreground = null, bool? border = null, string wordmark = null, LogoLayout? layout = null,
            LetterStyle? lettering = null, LetterSpacing? spacing = null, NameAccent? accent = null, Rgb? nameColor = null) =>
            new LogoDesign(shape ?? Shape, symbol ?? Symbol, background ?? Background, foreground ?? Foreground, border ?? Border,
                wordmark ?? Wordmark, layout ?? Layout, lettering ?? Lettering, spacing ?? Spacing, accent ?? Accent,
                nameColor ?? NameColor);

        private static readonly HashSet<string> MinorWords = new HashSet<string>
        {
            "THE", "OF", "AND", "&", "CO", "CO.", "INC", "INC.", "LTD", "LTD.", "LLC", "GMBH", "AG", "SA", "PLC", "CORP", "CORP.",
        };

        /// <summary>First letters of the main words: "New Horizon Launch Co." gives NHL, "Kestrel" gives K.</summary>
        public static string InitialsOf(string name)
        {
            string text = StrokeFont.Normalize(name);
            var sb = new StringBuilder();
            foreach (var word in text.Split(new[] { ' ', '-', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (MinorWords.Contains(word)) continue;
                char first = word[0];
                if (char.IsLetterOrDigit(first)) sb.Append(first);
                if (sb.Length == 3) break;
            }
            if (sb.Length == 0 && text.Length > 0 && char.IsLetterOrDigit(text[0])) sb.Append(text[0]);
            return sb.ToString();
        }

        public static LogoDesign Default => new LogoDesign(LogoShape.Circle, LogoSymbol.Orbit, LogoPalette.Colors[1], LogoPalette.Colors[5], true);

        /// <summary>A random design whose two colours contrast well, with a name in a light colour.</summary>
        public static LogoDesign Random(Random random, string wordmark = "")
        {
            var colors = LogoPalette.Colors;
            var shapes = (LogoShape[])Enum.GetValues(typeof(LogoShape));
            var symbols = (LogoSymbol[])Enum.GetValues(typeof(LogoSymbol));
            var styles = (LetterStyle[])Enum.GetValues(typeof(LetterStyle));
            Rgb bg, fg;
            do
            {
                bg = colors[random.Next(colors.Count)];
                fg = colors[random.Next(colors.Count)];
            } while (Math.Abs(bg.Luminance - fg.Luminance) < 0.35);

            // Names sit on the dark interface, so pick from the lighter colours.
            Rgb name;
            do name = colors[random.Next(colors.Count)];
            while (name.Luminance < 0.45);

            var layout = random.Next(5) == 0 ? LogoLayout.BadgeAboveName : LogoLayout.BadgeBesideName;
            var accent = random.Next(3) == 0 ? (NameAccent)random.Next(1, 4) : NameAccent.None;
            return new LogoDesign(shapes[random.Next(shapes.Length)], symbols[random.Next(symbols.Length)], bg, fg, random.Next(2) == 0,
                wordmark, layout, styles[random.Next(styles.Length)], (LetterSpacing)random.Next(3), accent,
                random.Next(2) == 0 ? DefaultNameColor : name);
        }
    }
}
