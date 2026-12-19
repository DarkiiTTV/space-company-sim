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
        public void ClockRunsInHoursDaysAndWeeksAndPauses()
        {
            var clock = new GameClock(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(clock.Warp, Is.EqualTo(3_600)); // an hour a second
            clock.Advance(2);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(7_200));
            clock.FasterWarp();
            clock.FasterWarp();
            Assert.That(clock.SpeedName, Is.EqualTo("1 day/s"));
            clock.Advance(1);
            Assert.That(clock.NowUtc, Is.EqualTo(new DateTime(2027, 1, 2, 2, 0, 0, DateTimeKind.Utc)));
            clock.FasterWarp();
            Assert.That(clock.SpeedName, Is.EqualTo("1 week/s"));
            clock.FasterWarp(); // already the fastest
            Assert.That(clock.Warp, Is.EqualTo(604_800));

            clock.TogglePause();
            clock.Advance(100);
            Assert.That(clock.NowUtc.Hour, Is.EqualTo(2));
            clock.TogglePause();
            Assert.That(clock.Warp, Is.EqualTo(604_800));

            // Slower never pauses; faster from pause resumes one step up.
            clock.SlowerWarp();
            clock.SlowerWarp();
            clock.SlowerWarp();
            clock.SlowerWarp();
            Assert.That(clock.WarpIndex, Is.EqualTo(1));
            clock.TogglePause();
            clock.FasterWarp();
            Assert.That(clock.WarpIndex, Is.EqualTo(2));
        }

        [Test]
        public void WatchingALaunchSlowsTimeDown()
        {
            var clock = new GameClock(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)) { WarpIndex = 3 };
            clock.WatchingLaunch = true;
            Assert.That(clock.SpeedName, Is.EqualTo("Launch"));
            clock.Advance(10);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(600));
            clock.WatchingLaunch = false;
            clock.Advance(1);
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(600 + 86_400));
        }
    }
}
