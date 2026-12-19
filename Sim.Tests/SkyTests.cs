using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Sky;

namespace SpaceCompany.Tests
{
    public class SkyTests
    {
        private static DateTime Utc(int y, int mo, int d, int h, int mi) => new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc);

        private static double Deg(double rad) => rad * Angles.Rad2Deg;

        private static string DataPath(string name)
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Assets"))) dir = Path.GetDirectoryName(dir);
            return Path.Combine(dir, "Assets", "SpaceCompany", "Resources", "SpaceCompanyData", name);
        }

        [Test]
        public void TheMoonCoversTheSunInTheApril2024Eclipse()
        {
            var t = Utc(2024, 4, 8, 18, 18);
            double gap = Deg(SkyMath.Separation(Ephemeris.Sun(t).Direction, Ephemeris.Moon(t).Direction));
            Assert.That(gap, Is.LessThan(0.9), "seen from Earth's centre the two discs nearly line up");
            Assert.That(Ephemeris.Moon(t).IlluminatedFraction, Is.LessThan(0.01));
        }

        [Test]
        public void TheMoonIsOppositeTheSunInTheMarch2025LunarEclipse()
        {
            var t = Utc(2025, 3, 14, 6, 59);
            double gap = Deg(SkyMath.Separation(-Ephemeris.Sun(t).Direction, Ephemeris.Moon(t).Direction));
            Assert.That(gap, Is.LessThan(0.9));
            Assert.That(Ephemeris.Moon(t).IlluminatedFraction, Is.GreaterThan(0.99));
        }

        [Test]
        public void JupiterAndSaturnMeetInTheGreatConjunctionOf2020()
        {
            var t = Utc(2020, 12, 21, 18, 20);
            double gap = Deg(SkyMath.Separation(Ephemeris.Planet(SkyBody.Jupiter, t).Direction, Ephemeris.Planet(SkyBody.Saturn, t).Direction));
            Assert.That(gap, Is.LessThan(0.3), "they were a tenth of a degree apart");
        }

        [Test]
        public void VenusReachesItsGreatestElongationInMarch2020()
        {
            var t = Utc(2020, 3, 24, 22, 0);
            double elongation = Deg(SkyMath.Separation(Ephemeris.Sun(t).Direction, Ephemeris.Planet(SkyBody.Venus, t).Direction));
            Assert.That(elongation, Is.InRange(45.0, 47.5), "46.1 degrees east of the Sun");
            Assert.That(Ephemeris.Planet(SkyBody.Venus, t).Magnitude, Is.InRange(-4.8, -4.0));
        }

        [Test]
        public void MarsIsOppositeTheSunAtItsOctober2020Opposition()
        {
            var t = Utc(2020, 10, 13, 23, 0);
            var mars = Ephemeris.Planet(SkyBody.Mars, t);
            Assert.That(Deg(SkyMath.Separation(Ephemeris.Sun(t).Direction, mars.Direction)), Is.GreaterThan(170));
            Assert.That(mars.Magnitude, Is.InRange(-2.9, -2.2), "Mars shone at about -2.6");
            Assert.That(mars.DistanceKm, Is.InRange(60e6, 66e6));
        }

        [Test]
        public void TheMoonStaysBetweenPerigeeAndApogeeAndRunsThroughItsPhases()
        {
            double min = double.MaxValue, max = 0, minLit = 1, maxLit = 0;
            for (int h = 0; h < 30 * 24; h += 3)
            {
                var moon = Ephemeris.Moon(Utc(2026, 12, 1, 0, 0).AddHours(h));
                min = Math.Min(min, moon.DistanceKm);
                max = Math.Max(max, moon.DistanceKm);
                minLit = Math.Min(minLit, moon.IlluminatedFraction);
                maxLit = Math.Max(maxLit, moon.IlluminatedFraction);
                Assert.That(Deg(moon.AngularDiameterRad), Is.InRange(0.48, 0.57));
            }
            Assert.That(min, Is.InRange(355_000, 372_000));
            Assert.That(max, Is.InRange(400_000, 407_500));
            Assert.That(minLit, Is.LessThan(0.02));
            Assert.That(maxLit, Is.GreaterThan(0.98));
        }

        [Test]
        public void PlanetsShineAsBrightAsTheyShould()
        {
            for (int day = 0; day < 800; day += 20)
            {
                var t = Utc(2026, 1, 1, 0, 0).AddDays(day);
                Assert.That(Ephemeris.Planet(SkyBody.Venus, t).Magnitude, Is.InRange(-4.9, -3.7));
                Assert.That(Ephemeris.Planet(SkyBody.Jupiter, t).Magnitude, Is.InRange(-2.95, -1.6));
                Assert.That(Ephemeris.Planet(SkyBody.Saturn, t).Magnitude, Is.InRange(-0.6, 1.6));
                Assert.That(Ephemeris.Planet(SkyBody.Mars, t).Magnitude, Is.InRange(-3.0, 2.0));
                Assert.That(Ephemeris.Planet(SkyBody.Mercury, t).Magnitude, Is.InRange(-2.6, 6.0));
                Assert.That(Deg(SkyMath.Separation(Ephemeris.Sun(t).Direction, Ephemeris.Planet(SkyBody.Mercury, t).Direction)),
                    Is.LessThan(28.5), "Mercury never strays far from the Sun");
            }
        }

        [Test]
        public void GalacticCoordinatesPutTheCentreInSagittarius()
        {
            // Sgr A*: RA 17h45m40s, Dec -29°00'28"
            var centre = SkyMath.FromRaDec((17 + 45 / 60.0 + 40 / 3600.0) * 15 * Angles.Deg2Rad, -(29 + 28 / 3600.0) * Angles.Deg2Rad);
            SkyMath.ToGalactic(centre, out double l, out double b);
            Assert.That(Math.Abs(Deg(l)), Is.LessThan(0.1));
            Assert.That(Math.Abs(Deg(b)), Is.LessThan(0.1));
            var back = SkyMath.GalacticToEquatorial(SkyMath.EquatorialToGalactic(centre));
            Assert.That(Deg(SkyMath.Separation(back, centre)), Is.LessThan(1e-6));
        }

        [Test]
        public void TheStarCatalogueHoldsTheRealBrightStars()
        {
            var stars = StarCatalog.Load(File.ReadAllBytes(DataPath("stars.bytes")));
            Assert.That(stars.Count, Is.GreaterThan(9000));
            var sirius = stars.Single(s => s.Name == "Sirius");
            Assert.That(sirius.Magnitude, Is.EqualTo(-1.46).Within(0.01));
            Assert.That(Deg(sirius.DecRad), Is.EqualTo(-16.72).Within(0.02));
            Assert.That(stars.Min(s => s.Magnitude), Is.EqualTo(-1.46).Within(0.01));
            Assert.That(stars.Count(s => s.Magnitude < 2), Is.InRange(40, 60));
            Assert.That(stars.Count(s => s.Name.Length > 0), Is.GreaterThan(100));

            var betelgeuse = StarCatalog.ColorOf(stars.Single(s => s.Name == "Betelgeuse").TemperatureK);
            var rigel = StarCatalog.ColorOf(stars.Single(s => s.Name == "Rigel").TemperatureK);
            Assert.That(betelgeuse.R, Is.GreaterThan(betelgeuse.B), "Betelgeuse is orange");
            Assert.That(rigel.B, Is.GreaterThan(rigel.R), "Rigel is blue-white");
        }

        [Test]
        public void FaintStarsCrowdTowardsTheMilkyWay()
        {
            var stars = StarCatalog.FaintField(20_000, seed: 3);
            Assert.That(stars.Count, Is.EqualTo(20_000));
            int nearPlane = 0, nearPole = 0;
            foreach (var s in stars)
            {
                Assert.That(s.Magnitude, Is.InRange(6.5, 8.5));
                SkyMath.ToGalactic(s.Direction, out _, out double b);
                double bd = Math.Abs(Deg(b));
                if (bd < 10) nearPlane++;
                if (bd > 60) nearPole++;
            }
            // The band within 10° of the plane is about 17% of the sky and the caps above 60° about 13%.
            Assert.That(nearPlane, Is.GreaterThan(nearPole * 3));
            Assert.That(StarCatalog.FaintField(10, 3)[4].RaRad, Is.EqualTo(StarCatalog.FaintField(10, 3)[4].RaRad));
        }

        [Test]
        public void TheSkyTurnsWithTheGameButNeverSpinsWildly()
        {
            var turn = new SkyTurn(maxDegreesPerSecond: 2);
            var t = Utc(2027, 3, 1, 0, 0);
            turn.Update(t, 0);
            Assert.That(turn.AngleRad, Is.EqualTo(turn.TrueAngleRad));

            // Slow game speed (one game minute per second): follows the real Earth exactly.
            for (int i = 0; i < 60; i++)
            {
                t = t.AddMinutes(1);
                turn.Update(t, 1.0 / 60 * 60);
            }
            Assert.That(Deg(SkyMath.Separation(new Vector3d(Math.Cos(turn.AngleRad), Math.Sin(turn.AngleRad), 0),
                new Vector3d(Math.Cos(turn.TrueAngleRad), Math.Sin(turn.TrueAngleRad), 0))), Is.LessThan(1e-6));

            // A game day per second for ten seconds: drifts at most 2 degrees a second.
            double before = turn.AngleRad;
            for (int i = 0; i < 600; i++)
            {
                t = t.AddMinutes(24);
                turn.Update(t, 1.0 / 60);
            }
            double moved = Deg(Angles.WrapTwoPi(turn.AngleRad - before));
            Assert.That(moved, Is.InRange(19.0, 20.01));

            // Paused: catches up with the real angle within a minute and a half.
            for (int i = 0; i < 95 * 60; i++) turn.Update(t, 1.0 / 60);
            Assert.That(Math.Abs(turn.AngleRad - turn.TrueAngleRad), Is.LessThan(1e-6));

            // Loading a save years away snaps straight there.
            turn.Update(t.AddYears(3), 1.0 / 60);
            Assert.That(turn.AngleRad, Is.EqualTo(turn.TrueAngleRad));
        }

        [Test]
        public void TheMoonPictureShowsItsPhase()
        {
            static double LitShare(byte[] rgba, int size)
            {
                int lit = 0, disc = 0;
                for (int i = 0; i < size * size; i++)
                {
                    if (rgba[i * 4 + 3] < 250) continue;
                    disc++;
                    if (rgba[i * 4] > 40) lit++;
                }
                return (double)lit / disc;
            }
            Assert.That(LitShare(SkyTextures.Moon(64, 0, 0, 1), 64), Is.GreaterThan(0.97), "full");
            Assert.That(LitShare(SkyTextures.Moon(64, 1, 0, 0), 64), Is.InRange(0.4, 0.6), "half");
            Assert.That(LitShare(SkyTextures.Moon(64, 0.3, 0, -1), 64), Is.LessThan(0.2), "crescent");

            // Lit from the right: the right half is the bright one.
            var quarter = SkyTextures.Moon(64, 1, 0, 0);
            Assert.That(quarter[(32 * 64 + 50) * 4], Is.GreaterThan(quarter[(32 * 64 + 14) * 4] + 60));
            // Mare Crisium is a dark patch near the right edge as seen from Earth, among bright highlands.
            Assert.That(SkyTextures.MoonAlbedo(0.73, 0.28), Is.LessThan(SkyTextures.MoonAlbedo(0.75, -0.55) - 0.1));
            // A mirrored picture is the same face flipped left to right.
            var plain = SkyTextures.MoonAlbedoMap(32);
            var mirrored = SkyTextures.MoonAlbedoMap(32, mirror: true);
            Assert.That(mirrored[10 * 32 + 5], Is.EqualTo(plain[10 * 32 + 26]).Within(1e-6));
        }

        [Test]
        public void TheMilkyWayRunsThroughSagittariusAndNotThePoles()
        {
            var map = SkyTextures.MilkyWay(256, 128, seed: 1);
            int Brightness(double raDeg, double decDeg)
            {
                int x = (int)(raDeg / 360 * 256) % 256, y = (int)((decDeg + 90) / 180 * 128);
                int sum = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int i = ((Math.Clamp(y + dy, 0, 127)) * 256 + (x + dx + 256) % 256) * 4;
                    sum += map[i] + map[i + 1] + map[i + 2];
                }
                return sum;
            }
            int centre = Brightness(266.4, -28.9);
            int northGalacticPole = Brightness(192.9, 27.1);
            Assert.That(centre, Is.GreaterThan(northGalacticPole + 100));
            Assert.That(map.Length, Is.EqualTo(256 * 128 * 4));
        }

        [Test]
        public void BrighterStarsAreDrawnBiggerAndStronger()
        {
            Assert.That(StarLook.DotAlpha(-1.46), Is.GreaterThan(StarLook.DotAlpha(3)));
            Assert.That(StarLook.DotAlpha(3), Is.GreaterThan(StarLook.DotAlpha(6)));
            Assert.That(StarLook.DotAlpha(8.5), Is.GreaterThanOrEqualTo(0.12), "faint stars stay visible");
            Assert.That(StarLook.DotAlpha(12), Is.EqualTo(0.12).Within(1e-9));
            Assert.That(StarLook.DotPixels(-1.46), Is.GreaterThan(StarLook.DotPixels(5)));
            Assert.That(StarLook.Halo(0).Alpha, Is.GreaterThan(0));
            Assert.That(StarLook.Halo(3).Alpha, Is.EqualTo(0));
        }
    }
}
