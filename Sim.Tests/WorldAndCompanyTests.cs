using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class WorldAndCompanyTests
    {
        private static byte[] Data(string name) =>
            File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Data", name));

        private static CountryAtlas _atlas;
        private static CountryAtlas Atlas => _atlas ??= CountryAtlas.Load(Data("countries.bytes"));

        [TestCase(49.611, 6.130, "Luxembourg")]
        [TestCase(48.857, 2.352, "France")]
        [TestCase(28.524, -80.651, "United States")]
        [TestCase(45.965, 63.305, "Kazakhstan")]
        [TestCase(5.239, -52.769, "France")] // Kourou, French Guiana
        [TestCase(-29.5, 28.2, "Lesotho")]   // inside South Africa: needs holes to work
        [TestCase(35.68, 139.69, "Japan")]
        [TestCase(-33.87, 151.21, "Australia")]
        public void FindsTheCountryAtAPoint(double lat, double lon, string expected)
        {
            var country = Atlas.Find(lat, lon);
            Assert.That(country, Is.Not.Null);
            Assert.That(country.Name, Is.EqualTo(expected));
        }

        [Test]
        public void OpenOceanIsNoCountry()
        {
            Assert.That(Atlas.Find(30.0, -40.0), Is.Null);   // mid-Atlantic
            Assert.That(Atlas.Find(-40.0, -120.0), Is.Null); // South Pacific
        }

        [Test]
        public void CountriesCarryCodesAndEconomyFigures()
        {
            Assert.That(Atlas.All.Count, Is.GreaterThan(200));
            var lux = Atlas.ByIsoA3("LUX");
            Assert.That(lux, Is.Not.Null);
            Assert.That(lux.IsoA2, Is.EqualTo("LU"));
            Assert.That(lux.Continent, Is.EqualTo("Europe"));
            Assert.That(lux.Population, Is.GreaterThan(300_000));
            Assert.That(Atlas.ByIsoA3("FRA").GdpMillionsUsd, Is.GreaterThan(1_000_000));
        }

        [Test]
        public void BordersAndCitiesLoad()
        {
            var borders = WorldData.LoadBorders(Data("borders.bytes"));
            Assert.That(borders.Count, Is.GreaterThan(300));
            Assert.That(borders.Sum(b => b.Count), Is.GreaterThan(10_000));

            var cities = CityCatalog.Load(Data("cities.bytes"));
            Assert.That(cities.All.Count, Is.GreaterThan(1000));
            var near = cities.Nearest(new GeodeticPosition(49.60, 6.12), 50_000);
            Assert.That(near, Is.Not.Null);
            Assert.That(near.Country, Is.EqualTo("Luxembourg"));
            Assert.That(cities.Nearest(new GeodeticPosition(0, -140), 200_000), Is.Null);
        }

        [Test]
        public void GreatCircleDistanceMatchesKnownRoute()
        {
            // Paris to New York is about 5,837 km.
            double d = GreatCircle.DistanceM(48.857, 2.352, 40.713, -74.006);
            Assert.That(d / 1000, Is.EqualTo(5837).Within(25));
        }

        [Test]
        public void WrongFileIsRejected()
        {
            Assert.Throws<InvalidDataException>(() => CountryAtlas.Load(Data("cities.bytes")));
        }

        [Test]
        public void LogoRendersBadgeWithTransparentCorners()
        {
            var design = new LogoDesign(LogoShape.Circle, LogoSymbol.Star, LogoPalette.Colors[1], LogoPalette.Colors[10], false);
            const int size = 64;
            var px = LogoRaster.RenderRgba(design, size);
            Assert.That(px.Length, Is.EqualTo(size * size * 4));

            Assert.That(px[3], Is.EqualTo(0), "corner should be transparent");

            int centre = (size / 2 * size + size / 2) * 4;
            Assert.That(px[centre + 3], Is.EqualTo(255));
            Assert.That(px[centre], Is.EqualTo(design.Foreground.R), "star in the middle");

            int nearEdge = (size / 2 * size + 4) * 4; // left side, inside the circle
            Assert.That(px[nearEdge + 3], Is.EqualTo(255));
            Assert.That(px[nearEdge], Is.EqualTo(design.Background.R));
        }

        [Test]
        public void EveryLogoCombinationRenders()
        {
            foreach (LogoShape shape in Enum.GetValues(typeof(LogoShape)))
            foreach (LogoSymbol symbol in Enum.GetValues(typeof(LogoSymbol)))
            {
                var design = new LogoDesign(shape, symbol, LogoPalette.Colors[0], LogoPalette.Colors[5], true);
                var px = LogoRaster.RenderRgba(design, 64);
                int foreground = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    // Count pixels that are closer to the symbol colour than the badge colour.
                    if (px[i + 3] == 255 && Math.Abs(px[i] - design.Foreground.R) < Math.Abs(px[i] - design.Background.R)) foreground++;
                }
                Assert.That(foreground, Is.GreaterThan(100), $"{shape} {symbol} should show its symbol");
            }
        }

        [Test]
        public void RandomLogosHaveReadableContrast()
        {
            var random = new Random(7);
            for (int i = 0; i < 50; i++)
            {
                var logo = LogoDesign.Random(random);
                Assert.That(Math.Abs(logo.Background.Luminance - logo.Foreground.Luminance), Is.GreaterThanOrEqualTo(0.35));
            }
            Assert.That(CompanyNames.Random(random), Does.Contain(" "));
        }

        [Test]
        public void ProfileNeedsAName()
        {
            Assert.Throws<ArgumentException>(() =>
                new CompanyProfile("  ", LogoDesign.Default, new GeodeticPosition(0, 0), "", "", ""));
            var profile = new CompanyProfile(" Kestrel Orbital ", LogoDesign.Default, new GeodeticPosition(49.6, 6.1), "Luxembourg", "Luxembourg", "LUX");
            Assert.That(profile.Name, Is.EqualTo("Kestrel Orbital"));
            Assert.That(StartingCapitalInfo.FundsMillions(StartingCapital.Standard), Is.EqualTo(250));
        }
    }
}
