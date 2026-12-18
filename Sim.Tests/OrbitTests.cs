using System;
using NUnit.Framework;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Orbits;

namespace SpaceCompany.Tests
{
    public class OrbitTests
    {
        private static readonly DateTime Epoch = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        [Test]
        public void LowOrbitPeriodIsAbout92Minutes()
        {
            var orbit = KeplerOrbit.Circular(420_000, 51.6, 0, Epoch);
            Assert.That(orbit.PeriodSeconds / 60, Is.EqualTo(92.8).Within(0.3));
        }

        [Test]
        public void GeostationaryPeriodIsOneSiderealDay()
        {
            var orbit = KeplerOrbit.Circular(35_786_000, 0, 0, Epoch);
            Assert.That(orbit.PeriodSeconds, Is.EqualTo(86164.1).Within(5));
        }

        [Test]
        public void CircularOrbitKeepsConstantRadiusAndSpeed()
        {
            var orbit = KeplerOrbit.Circular(700_000, 98.2, 123, Epoch);
            for (int i = 0; i < 20; i++)
            {
                orbit.StateAt(Epoch.AddSeconds(i * 431.7), out var r, out var v);
                Assert.That(r.Magnitude, Is.EqualTo(Earth.RadiusM + 700_000).Within(1e-3));
                Assert.That(v.Magnitude, Is.EqualTo(Earth.CircularSpeed(700_000)).Within(1e-6));
                Assert.That(Vector3d.Dot(r, v), Is.EqualTo(0).Within(1e-3 * r.Magnitude));
            }
        }

        [Test]
        public void OrbitReturnsToStartAfterOnePeriod()
        {
            var orbit = KeplerOrbit.FromApsides(250_000, 35_786_000, 27, 300, 180, Epoch, 33);
            var start = orbit.PositionAt(Epoch);
            var after = orbit.PositionAt(Epoch.AddSeconds(orbit.PeriodSeconds));
            Assert.That((after - start).Magnitude, Is.LessThan(1.0));
        }

        [Test]
        public void InclinationLimitsMaximumLatitude()
        {
            var orbit = KeplerOrbit.Circular(500_000, 51.6, 0, Epoch);
            double maxZ = 0;
            for (int i = 0; i < 2000; i++)
            {
                var p = orbit.PositionAt(Epoch.AddSeconds(i * orbit.PeriodSeconds / 2000));
                maxZ = Math.Max(maxZ, p.Z / p.Magnitude);
            }
            Assert.That(Math.Asin(maxZ) * Angles.Rad2Deg, Is.EqualTo(51.6).Within(0.01));
        }

        [Test]
        public void ApsidesMatchRequestedAltitudes()
        {
            var orbit = KeplerOrbit.FromApsides(250_000, 35_786_000, 27, 0, 0, Epoch);
            Assert.That(orbit.PeriapsisAltitudeM, Is.EqualTo(250_000).Within(1e-3));
            Assert.That(orbit.ApoapsisAltitudeM, Is.EqualTo(35_786_000).Within(1e-3));
            // Speed at periapsis from the vis-viva equation.
            orbit.StateAt(Epoch, out var r, out var v);
            double expected = Math.Sqrt(Earth.Mu * (2 / r.Magnitude - 1 / orbit.SemiMajorAxisM));
            Assert.That(v.Magnitude, Is.EqualTo(expected).Within(1e-6));
            Assert.That(r.Magnitude, Is.EqualTo(Earth.RadiusM + 250_000).Within(1e-3));
        }

        [TestCase(0.0)]
        [TestCase(0.3)]
        [TestCase(0.9)]
        [TestCase(0.99)]
        public void KeplerSolverSatisfiesEquation(double e)
        {
            for (double m = 0; m < 2 * Math.PI; m += 0.37)
            {
                double ecc = KeplerOrbit.SolveEccentricAnomaly(m, e);
                Assert.That(ecc - e * Math.Sin(ecc), Is.EqualTo(m).Within(1e-12));
            }
        }

        [TestCase(7_000_000.0, 0.001, 51.6, 40.0, 75.0, 10.0)]
        [TestCase(24_396_000.0, 0.73, 27.0, 300.0, 180.0, 200.0)]
        [TestCase(7_078_000.0, 0.0, 98.2, 200.0, 0.0, 120.0)]
        public void StateVectorRoundTrip(double a, double e, double inc, double raan, double argP, double meanAnomaly)
        {
            var orbit = new KeplerOrbit(a, e, inc, raan, argP, meanAnomaly, Epoch);
            var later = Epoch.AddSeconds(1234.5);
            orbit.StateAt(later, out var r, out var v);

            var rebuilt = KeplerOrbit.FromStateVector(r, v, later);
            rebuilt.StateAt(later.AddSeconds(5000), out var r2, out var v2);
            orbit.StateAt(later.AddSeconds(5000), out var rExpected, out var vExpected);

            Assert.That(rebuilt.SemiMajorAxisM, Is.EqualTo(a).Within(1e-3));
            Assert.That(rebuilt.Eccentricity, Is.EqualTo(e).Within(1e-9));
            Assert.That(rebuilt.InclinationDeg, Is.EqualTo(inc).Within(1e-9));
            Assert.That((r2 - rExpected).Magnitude, Is.LessThan(1e-2));
            Assert.That((v2 - vExpected).Magnitude, Is.LessThan(1e-5));
        }

        [Test]
        public void GeostationarySatelliteStaysOverOneLongitude()
        {
            var orbit = KeplerOrbit.Circular(35_786_000, 0, 0, Epoch, 90);
            var first = GroundTrack.SubSatellitePoint(orbit, Epoch);
            var later = GroundTrack.SubSatellitePoint(orbit, Epoch.AddHours(13));
            Assert.That(later.LatitudeDeg, Is.EqualTo(0).Within(1e-6));
            Assert.That(Angles.WrapLongitudeDeg(later.LongitudeDeg - first.LongitudeDeg), Is.EqualTo(0).Within(0.05));
        }

        [Test]
        public void GroundTrackSamplesRequestedCount()
        {
            var orbit = KeplerOrbit.Circular(420_000, 51.6, 0, Epoch);
            var track = GroundTrack.Sample(orbit, Epoch, orbit.PeriodSeconds, 64);
            Assert.That(track.Count, Is.EqualTo(64));
            foreach (var p in track)
            {
                Assert.That(Math.Abs(p.LatitudeDeg), Is.LessThanOrEqualTo(51.9));
            }
        }
    }
}
