using System;
using NUnit.Framework;
using SpaceCompany.Core.Business;

namespace SpaceCompany.Tests
{
    public class LogoLetteringTests
    {
        private static readonly LogoDesign Base =
            new LogoDesign(LogoShape.Circle, LogoSymbol.Orbit, LogoPalette.Colors[1], LogoPalette.Colors[5], true, "Kestrel Orbital");

        private static int Opaque(LogoImage image)
        {
            int count = 0;
            for (int i = 3; i < image.Rgba.Length; i += 4)
            {
                if (image.Rgba[i] > 128) count++;
            }
            return count;
        }

        [Test]
        public void TextIsNormalisedToWhatTheFontCanDraw()
        {
            Assert.That(StrokeFont.Normalize("  Société Générale d'Espace #1 "), Is.EqualTo("SOCIETE GENERALE D'ESPACE 1"));
            Assert.That(StrokeFont.Normalize(null), Is.EqualTo(""));
        }

        [Test]
        public void InitialsSkipMinorWords()
        {
            Assert.That(LogoDesign.InitialsOf("New Horizon Launch Co."), Is.EqualTo("NHL"));
            Assert.That(LogoDesign.InitialsOf("The Kestrel Company of Orbital Things"), Is.EqualTo("KCO"));
            Assert.That(LogoDesign.InitialsOf("vega"), Is.EqualTo("V"));
            Assert.That(LogoDesign.InitialsOf(""), Is.EqualTo(""));
        }

        [Test]
        public void WiderStylesAndSpacingMakeWiderNames()
        {
            double normal = StrokeFont.Measure("KESTREL", LetterStyle.Geometric, LetterSpacing.Normal);
            Assert.That(StrokeFont.Measure("KESTREL", LetterStyle.Wide, LetterSpacing.Normal), Is.GreaterThan(normal));
            Assert.That(StrokeFont.Measure("KESTREL", LetterStyle.Geometric, LetterSpacing.Wide), Is.GreaterThan(normal));
            Assert.That(StrokeFont.Measure("KESTREL", LetterStyle.Geometric, LetterSpacing.Tight), Is.LessThan(normal));
            Assert.That(StrokeFont.Measure("KESTREL ORBITAL", LetterStyle.Geometric, LetterSpacing.Normal),
                Is.GreaterThan(StrokeFont.Measure("KESTRELORBITAL", LetterStyle.Geometric, LetterSpacing.Normal)));
        }

        [Test]
        public void EveryLayoutStyleAndAccentRenders()
        {
            foreach (LogoLayout layout in Enum.GetValues(typeof(LogoLayout)))
            foreach (LetterStyle style in Enum.GetValues(typeof(LetterStyle)))
            foreach (NameAccent accent in Enum.GetValues(typeof(NameAccent)))
            {
                var image = LogoLockup.Render(Base.With(layout: layout, lettering: style, accent: accent), 64);
                Assert.That(image.Rgba.Length, Is.EqualTo(image.Width * image.Height * 4));
                Assert.That(image.Height, Is.GreaterThanOrEqualTo(layout == LogoLayout.NameOnly ? 32 : 64));
                Assert.That(Opaque(image), Is.GreaterThan(300), $"{layout} {style} {accent}");
                if (layout == LogoLayout.BadgeOnly) Assert.That(image.Width, Is.EqualTo(64));
                else Assert.That(image.Width, Is.GreaterThan(image.Height), $"{layout} {style} {accent}");
            }
        }

        [Test]
        public void NameAddsInkBesideTheBadge()
        {
            var badgeOnly = LogoLockup.Render(Base.With(layout: LogoLayout.BadgeOnly), 64);
            var withName = LogoLockup.Render(Base, 64);
            Assert.That(Opaque(withName), Is.GreaterThan(Opaque(badgeOnly) + 500));

            var accent = LogoLockup.Render(Base.With(accent: NameAccent.Underline), 64);
            Assert.That(Opaque(accent), Is.GreaterThan(Opaque(withName)));
        }

        [Test]
        public void EmptyNameFallsBackToTheBadge()
        {
            var image = LogoLockup.Render(Base.With(wordmark: "  "), 48);
            Assert.That(image.Width, Is.EqualTo(48));
            Assert.That(Base.With(wordmark: "#!").ShowsName, Is.False);
        }

        [Test]
        public void MonogramShowsInitialsInEveryStyle()
        {
            foreach (LetterStyle style in Enum.GetValues(typeof(LetterStyle)))
            {
                var design = Base.With(symbol: LogoSymbol.Monogram, lettering: style, border: false);
                var px = LogoRaster.RenderRgba(design, 96);
                int ink = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] == 255 && Math.Abs(px[i] - design.Foreground.R) < 20 && Math.Abs(px[i + 1] - design.Foreground.G) < 20) ink++;
                }
                Assert.That(ink, Is.GreaterThan(150), style.ToString());
            }
        }

        [Test]
        public void RandomLogosKeepTheirNameAndReadOnDarkBackgrounds()
        {
            var random = new Random(3);
            for (int i = 0; i < 40; i++)
            {
                var logo = LogoDesign.Random(random, "Vega Orbital");
                Assert.That(logo.Wordmark, Is.EqualTo("Vega Orbital"));
                Assert.That(logo.NameColor.Luminance, Is.GreaterThanOrEqualTo(0.45));
            }
        }

        [Test]
        public void PresetLogosCarryTheCompanyName()
        {
            foreach (var preset in CompanyPresets.All)
            {
                Assert.That(preset.Logo.Wordmark, Is.EqualTo(preset.Name));
                Assert.That(preset.Logo.Layout, Is.EqualTo(LogoLayout.BadgeBesideName));
                Assert.That(preset.Logo.Accent, Is.EqualTo(NameAccent.None));
            }
        }
    }
}
