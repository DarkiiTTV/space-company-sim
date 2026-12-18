using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class DesignerAndLaunchTests
    {
        private static readonly DateTime LaunchTime = new DateTime(2027, 3, 14, 15, 30, 0, DateTimeKind.Utc);
        private static LaunchSite Site(string id) => LaunchSiteCatalog.All.First(s => s.Id == id);

        [Test]
        public void PathfinderBlueprintIsAValidMediumLauncher()
        {
            var bp = RocketBlueprint.Pathfinder();
            Assert.That(bp.IsValid, Is.True);
            var rocket = bp.ToDesign();
            var ascent = LaunchBudget.ToCircularOrbit(28.49, 300_000, 28.49);
            double payload = PayloadCalculator.MaxPayloadKg(rocket, ascent.DeltaVMps);
            Assert.That(payload, Is.InRange(8_000, 16_000));
            Assert.That(bp.CostMillions, Is.InRange(10, 20));
        }

        [Test]
        public void SkylarkIsASmallLauncher()
        {
            var rocket = RocketBlueprint.Skylark().ToDesign();
            var ascent = LaunchBudget.ToCircularOrbit(-39.26, 500_000, 45);
            double payload = PayloadCalculator.MaxPayloadKg(rocket, ascent.DeltaVMps);
            Assert.That(payload, Is.InRange(100, 600));
        }

        [Test]
        public void VacuumEngineOnFirstStageIsInvalid()
        {
            var bp = new RocketBlueprint("Bad", new[] { new StageBlueprint("corvid-v", 1, 50) });
            Assert.That(bp.IsValid, Is.False);
            Assert.That(bp.ValidationErrors().First(), Does.Contain("first stage"));
            Assert.Throws<InvalidOperationException>(() => bp.ToDesign());
        }

        [Test]
        public void StageLimitsAreClamped()
        {
            var stage = new StageBlueprint("pip", 0, -5);
            Assert.That(stage.EngineCount, Is.EqualTo(1));
            Assert.That(stage.PropellantTonnes, Is.EqualTo(StageBlueprint.MinPropellantTonnes));
            stage.EngineCount = 999;
            Assert.That(stage.EngineCount, Is.EqualTo(StageBlueprint.MaxEngines));
        }

        [Test]
        public void MorePropellantAddsDryMassAndCost()
        {
            var small = new StageBlueprint("corvid", 1, 50);
            var big = new StageBlueprint("corvid", 1, 100);
            Assert.That(big.DryMassKg, Is.GreaterThan(small.DryMassKg));
            Assert.That(big.CostMillions, Is.GreaterThan(small.CostMillions));
        }

        [Test]
        public void HydrogenUpperStageBeatsKeroseneForSameMass()
        {
            var kero = new RocketBlueprint("K", new[] { new StageBlueprint("corvid", 7, 300), new StageBlueprint("corvid-v", 1, 60) }).ToDesign();
            var hydro = new RocketBlueprint("H", new[] { new StageBlueprint("corvid", 7, 300), new StageBlueprint("halyard", 1, 60) }).ToDesign();
            // Same propellant mass upper stage, lighter engine, higher Isp: more delta-v for a 5 t payload.
            Assert.That(RocketPerformance.Analyze(hydro, 5_000).Stages[1].DeltaVMps,
                Is.GreaterThan(RocketPerformance.Analyze(kero, 5_000).Stages[1].DeltaVMps));
        }

        [Test]
        public void SunSynchronousInclinationMatchesKnownValues()
        {
            Assert.That(LaunchTarget.SunSynchronousInclinationDeg(600_000), Is.EqualTo(97.8).Within(0.1));
            Assert.That(LaunchTarget.SunSynchronousInclinationDeg(800_000), Is.EqualTo(98.6).Within(0.1));
        }

        [TestCase("cape-canaveral", 28.49)]
        [TestCase("cape-canaveral", 51.6)]
        [TestCase("kourou", 5.24)]
        [TestCase("vandenberg", 97.8)]
        [TestCase("mahia", 45.0)]
        public void InsertionOrbitPassesOverTheSiteAtLaunch(string siteId, double inclination)
        {
            var site = Site(siteId);
            var target = new LaunchTarget("Test", 400_000, inclination);
            var orbit = LaunchPlanner.InsertionOrbit(site, target, LaunchTime, 0);

            Assert.That(orbit.InclinationDeg, Is.EqualTo(inclination));
            // Same orbit, rewound to where it was over the site at launch time.
            var atLaunch = new KeplerOrbit(orbit.SemiMajorAxisM, 0, orbit.InclinationDeg, orbit.RaanDeg, 0,
                orbit.MeanAnomalyAtEpochDeg - LaunchPlanner.AscentDownrangeDeg, LaunchTime);
            var sub = GroundTrack.SubSatellitePoint(atLaunch, LaunchTime);
            // Geodetic vs geocentric latitude differ by up to ~0.2°.
            Assert.That(sub.LatitudeDeg, Is.EqualTo(site.Position.LatitudeDeg).Within(0.25));
            Assert.That(Angles.WrapLongitudeDeg(sub.LongitudeDeg - site.Position.LongitudeDeg), Is.EqualTo(0).Within(0.05));
        }

        [Test]
        public void PlanReportsSuccessAndInsertionTime()
        {
            var plan = LaunchPlanner.Plan(Site("cape-canaveral"), RocketBlueprint.Pathfinder().ToDesign(), 5_000,
                new LaunchTarget("LEO", 400_000, 28.49), LaunchTime);
            Assert.That(plan.CanReachOrbit, Is.True, plan.Problem);
            Assert.That(plan.DeltaVMarginMps, Is.GreaterThan(0));
            Assert.That(plan.AscentDurationS, Is.InRange(300, 900));
            Assert.That(plan.Orbit.EpochUtc, Is.EqualTo(plan.InsertionUtc));
            Assert.That(plan.Orbit.PeriapsisAltitudeM, Is.EqualTo(400_000).Within(1e-3));
        }

        [Test]
        public void PlanExplainsWhyALaunchFails()
        {
            var rocket = RocketBlueprint.Pathfinder().ToDesign();
            var tooLow = LaunchPlanner.Plan(Site("baikonur"), rocket, 1_000, new LaunchTarget("LEO", 400_000, 28.5), LaunchTime);
            Assert.That(tooLow.CanReachOrbit, Is.False);
            Assert.That(tooLow.Problem, Does.Contain("lowest"));

            var tooHeavy = LaunchPlanner.Plan(Site("cape-canaveral"), rocket, 40_000, new LaunchTarget("LEO", 400_000, 28.49), LaunchTime);
            Assert.That(tooHeavy.CanReachOrbit, Is.False);
            Assert.That(tooHeavy.Problem, Does.Contain("delta-v"));

            var cantLift = LaunchPlanner.Plan(Site("cape-canaveral"), rocket, 200_000, new LaunchTarget("LEO", 400_000, 28.49), LaunchTime);
            Assert.That(cantLift.Problem, Does.Contain("lift off"));
        }

        [Test]
        public void CompanyPaysForLaunchesAndKeepsHistory()
        {
            var company = new Company("Test Co", 50);
            var bp = RocketBlueprint.Pathfinder();
            var plan = LaunchPlanner.Plan(Site("cape-canaveral"), bp.ToDesign(), 2_000, new LaunchTarget("LEO", 400_000, 30), LaunchTime);
            var record = company.RecordLaunch(plan, bp.Name, "Sat-1", bp.CostMillions);
            Assert.That(record.FlightNumber, Is.EqualTo(1));
            Assert.That(company.FundsMillions, Is.EqualTo(50 - company.LaunchTotalMillions(bp.CostMillions, PayloadKind.TestMass, 2_000)).Within(1e-9));
            Assert.That(company.Launches.Count, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => company.Spend(1_000));
        }
    }
}
