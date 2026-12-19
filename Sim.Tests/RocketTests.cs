using NUnit.Framework;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class RocketTests
    {
        [Test]
        public void RocketEquationMatchesHandCalculation()
        {
            // 300 s Isp, mass ratio e: Δv = 300 · 9.80665 · 1
            double dv = RocketPerformance.DeltaV(300, System.Math.E * 1000, 1000);
            Assert.That(dv, Is.EqualTo(300 * Earth.G0).Within(1e-9));
        }

        [Test]
        public void StagesCarryEverythingAboveThem()
        {
            var rocket = RocketDesign.Pathfinder();
            var report = RocketPerformance.Analyze(rocket, payloadKg: 5_000);
            Assert.That(report.Stages.Count, Is.EqualTo(2));
            Assert.That(report.Stages[0].IgnitionMassKg, Is.EqualTo(rocket.WetMassKg + 5_000).Within(1e-6));
            Assert.That(report.Stages[1].IgnitionMassKg, Is.EqualTo(rocket.Stages[1].WetMassKg + 5_000).Within(1e-6));
            Assert.That(report.TotalDeltaVMps, Is.EqualTo(report.Stages[0].DeltaVMps + report.Stages[1].DeltaVMps).Within(1e-9));
        }

        [Test]
        public void MorePayloadMeansLessDeltaV()
        {
            var rocket = RocketDesign.Pathfinder();
            double light = RocketPerformance.Analyze(rocket, 1_000).TotalDeltaVMps;
            double heavy = RocketPerformance.Analyze(rocket, 10_000).TotalDeltaVMps;
            Assert.That(heavy, Is.LessThan(light));
        }

        [Test]
        public void PathfinderCanLiftOffAndReachOrbit()
        {
            var rocket = RocketDesign.Pathfinder();
            var report = RocketPerformance.Analyze(rocket, 0);
            Assert.That(report.LiftoffTwr, Is.GreaterThan(PayloadCalculator.MinimumLiftoffTwr));

            var cape = LaunchSiteCatalog.All[0];
            var ascent = LaunchBudget.ToCircularOrbit(cape.Position.LatitudeDeg, 300_000, 28.49);
            double payload = PayloadCalculator.MaxPayloadKg(rocket, ascent.DeltaVMps);
            // A medium launcher of this size should put roughly 8 to 16 t into low orbit.
            Assert.That(payload, Is.InRange(8_000, 16_000));
            Assert.That(RocketPerformance.Analyze(rocket, payload).TotalDeltaVMps, Is.GreaterThanOrEqualTo(ascent.DeltaVMps - 1e-6));
        }

        [Test]
        public void PayloadIsZeroWhenRocketCannotReach()
        {
            var tiny = new RocketDesign("Tiny", new[]
            {
                new StageDesign("Hopper", 500, 1_000, 1, 40_000, 36_000, 250, 220),
            });
            Assert.That(PayloadCalculator.MaxPayloadKg(tiny, 9_000), Is.EqualTo(0));
        }

        [Test]
        public void EquatorialLaunchGetsFullRotationBonus()
        {
            var ascent = LaunchBudget.ToCircularOrbit(0, 300_000, 0, ascentLossesMps: 0);
            Assert.That(ascent.Reachable, Is.True);
            Assert.That(ascent.LaunchAzimuthDeg, Is.EqualTo(90).Within(1e-9));
            Assert.That(ascent.RotationBonusMps, Is.EqualTo(465.1).Within(0.2));
            // Up to the 250 km parking orbit with the Earth's help, then two burns up to 300 km.
            Assert.That(ascent.DeltaVMps, Is.EqualTo(Earth.CircularSpeed(250_000) - 465.1 + LaunchBudget.HohmannDeltaV(250_000, 300_000)).Within(0.2));
        }

        [Test]
        public void HigherOrbitsCostMoreDeltaV()
        {
            double low = LaunchBudget.ToCircularOrbit(28.5, 400_000, 53).DeltaVMps;
            double mid = LaunchBudget.ToCircularOrbit(28.5, 1_200_000, 53).DeltaVMps;
            double meo = LaunchBudget.ToCircularOrbit(28.5, 8_000_000, 53).DeltaVMps;
            Assert.That(mid, Is.GreaterThan(low + 300));
            Assert.That(meo, Is.GreaterThan(mid + 1_000));
            // A Hohmann transfer from 250 km to geostationary altitude is about 3.9 km/s.
            Assert.That(LaunchBudget.HohmannDeltaV(250_000, 35_786_000), Is.EqualTo(3_900).Within(80));
        }

        [Test]
        public void LowInclinationFromHighLatitudeIsNotReachable()
        {
            var ascent = LaunchBudget.ToCircularOrbit(45.9, 300_000, 28.5);
            Assert.That(ascent.Reachable, Is.False);
            Assert.That(LaunchBudget.MinimumInclinationDeg(45.9), Is.EqualTo(45.9));
        }

        [Test]
        public void PolarOrbitGetsNoRotationBonusAndRetrogradeCostsExtra()
        {
            var polar = LaunchBudget.ToCircularOrbit(34.6, 500_000, 90, 0);
            Assert.That(polar.LaunchAzimuthDeg, Is.EqualTo(0).Within(1e-9));
            // Launching due north still has to cancel the site's eastward rotation speed.
            Assert.That(polar.RotationBonusMps, Is.LessThan(0));

            var sso = LaunchBudget.ToCircularOrbit(34.6, 500_000, 98.2, 0);
            Assert.That(sso.DeltaVMps, Is.GreaterThan(polar.DeltaVMps));
        }

        [Test]
        public void EquatorialSitesBeatNorthernSitesForEquatorialOrbits()
        {
            // Kourou reaching 5.24° versus Cape Canaveral reaching 28.49° (each its lowest direct inclination).
            var kourou = LaunchBudget.ToCircularOrbit(5.24, 300_000, 5.24);
            var cape = LaunchBudget.ToCircularOrbit(28.49, 300_000, 28.49);
            Assert.That(kourou.DeltaVMps, Is.LessThan(cape.DeltaVMps));
        }
    }
}
