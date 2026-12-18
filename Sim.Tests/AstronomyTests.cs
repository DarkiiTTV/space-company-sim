using System;
using NUnit.Framework;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Time;

namespace SpaceCompany.Tests
{
    public class AstronomyTests
    {
        [Test]
        public void J2000JulianDate()
        {
            var t = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            Assert.That(Astronomy.JulianDate(t), Is.EqualTo(2451545.0).Within(1e-9));
        }

        [Test]
        public void SiderealAngleAtJ2000()
        {
            var t = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            Assert.That(Astronomy.GreenwichSiderealAngle(t) * Angles.Rad2Deg, Is.EqualTo(280.46).Within(0.01));
        }

        [Test]
        public void EarthTurnsOnceperSiderealDay()
        {
            var t = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);
            double a0 = Astronomy.GreenwichSiderealAngle(t);
            double a1 = Astronomy.GreenwichSiderealAngle(t.AddSeconds(86164.0905));
            double diff = Angles.WrapTwoPi(a1 - a0 + Math.PI) - Math.PI;
            Assert.That(diff, Is.EqualTo(0).Within(1e-5));
        }

        [Test]
        public void SunIsOverheadNearEquatorAtEquinox()
        {
            var subsolar = Astronomy.SubsolarPoint(new DateTime(2027, 3, 20, 12, 0, 0, DateTimeKind.Utc));
            Assert.That(subsolar.LatitudeDeg, Is.EqualTo(0).Within(0.6));
            // Around noon UTC the Sun is roughly over the prime meridian (equation of time is a few degrees).
            Assert.That(subsolar.LongitudeDeg, Is.EqualTo(0).Within(5));
        }

        [Test]
        public void SunIsOverTropicOfCancerAtJuneSolstice()
        {
            var subsolar = Astronomy.SubsolarPoint(new DateTime(2027, 6, 21, 12, 0, 0, DateTimeKind.Utc));
            Assert.That(subsolar.LatitudeDeg, Is.EqualTo(23.44).Within(0.1));
        }

        [Test]
        public void ClockWarpsAndPauses()
        {
            var clock = new GameClock(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            clock.Advance(2);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(2));
            clock.FasterWarp(); // 10x
            clock.Advance(1);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(12));
            clock.TogglePause();
            clock.Advance(100);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(12));
            clock.TogglePause();
            Assert.That(clock.Warp, Is.EqualTo(10));
            clock.WarpIndex = 99;
            Assert.That(clock.Warp, Is.EqualTo(GameClock.WarpLevels[GameClock.WarpLevels.Length - 1]));
        }
    }
}
