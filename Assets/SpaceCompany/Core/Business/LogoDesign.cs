using System;
using System.Collections.Generic;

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

    /// <summary>A company logo: a badge shape with a symbol on it, in two colours.</summary>
    public sealed class LogoDesign
    {
        public LogoDesign(LogoShape shape, LogoSymbol symbol, Rgb background, Rgb foreground, bool border)
        {
            Shape = shape;
            Symbol = symbol;
            Background = background;
            Foreground = foreground;
            Border = border;
        }

        public LogoShape Shape { get; }
        public LogoSymbol Symbol { get; }
        public Rgb Background { get; }
        public Rgb Foreground { get; }
        /// <summary>A thin inner ring following the badge's edge.</summary>
        public bool Border { get; }

        public LogoDesign With(LogoShape? shape = null, LogoSymbol? symbol = null, Rgb? background = null,
            Rgb? foreground = null, bool? border = null) =>
            new LogoDesign(shape ?? Shape, symbol ?? Symbol, background ?? Background, foreground ?? Foreground, border ?? Border);

        public static LogoDesign Default => new LogoDesign(LogoShape.Circle, LogoSymbol.Orbit, LogoPalette.Colors[1], LogoPalette.Colors[5], true);

        /// <summary>A random design whose two colours contrast well.</summary>
        public static LogoDesign Random(Random random)
        {
            var colors = LogoPalette.Colors;
            var shapes = (LogoShape[])Enum.GetValues(typeof(LogoShape));
            var symbols = (LogoSymbol[])Enum.GetValues(typeof(LogoSymbol));
            Rgb bg, fg;
            do
            {
                bg = colors[random.Next(colors.Count)];
                fg = colors[random.Next(colors.Count)];
            } while (Math.Abs(bg.Luminance - fg.Luminance) < 0.35);
            return new LogoDesign(shapes[random.Next(shapes.Length)], symbols[random.Next(symbols.Length)], bg, fg, random.Next(2) == 0);
        }
    }
}
