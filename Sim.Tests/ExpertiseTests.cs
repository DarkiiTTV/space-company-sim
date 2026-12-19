using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    /// <summary>The deeper tech tree and expertise: what the company knows gets a little better the longer it uses it.</summary>
    public class ExpertiseTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Launcher(double cash = 500) =>
            new Company("Rocket Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.LaunchProvider, team: ResearchTeam.None);

        private static Company Maker(double cash = 500) =>
            new Company("Sat Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.SatelliteManufacturer, team: ResearchTeam.None);

        [Test]
        public void TheTreeHangsTogether()
        {
            Assert.That(TechTree.All.Count, Is.GreaterThanOrEqualTo(60), "a deeper tree");
            Assert.That(TechTree.All.Select(n => n.Id).Distinct().Count(), Is.EqualTo(TechTree.All.Count));
            foreach (var node in TechTree.All)
            {
                foreach (var id in node.Requires) Assert.That(TechTree.Exists(id), $"{node.Id} needs {id}");
                Assert.That(TechTree.Depth(node), Is.LessThan(20), node.Id + " (no loops)");
                foreach (var id in node.Requires) Assert.That(TechTree.Get(id).Era, Is.LessThanOrEqualTo(node.Era), $"{node.Id} needs a later-era {id}");
            }
            Assert.That(TechTree.Unlocks(TechTree.Get(Tech.SteelTanks)).Select(n => n.Id), Does.Contain(Tech.FrictionStirWelding));
            int future = TechTree.All.Count(n => n.IsFuture);
            Assert.That(future, Is.LessThanOrEqualTo(8), "nearly every node does something now");
        }

        [Test]
        public void ExpertiseGrowsMonthByMonthUpToAQuarterMore()
        {
            var research = new ResearchState(new[] { Tech.SteelTanks });
            Assert.That(research.ExpertiseOf(Tech.SteelTanks), Is.EqualTo(0));
            Assert.That(research.Effect(Tech.SteelTanks, 0.7), Is.EqualTo(0.7).Within(1e-12), "as written on the card when new");
            Assert.That(research.Effect(Tech.AlLiTanks, 0.85), Is.EqualTo(1), "nothing from a technology it doesn't know");

            Assert.That(ResearchState.MonthsToMaster, Is.EqualTo(120), "ten years to master a technology");
            for (int m = 0; m < 60; m++) research.GainExperience();
            Assert.That(research.ExpertiseOf(Tech.SteelTanks), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(research.Effect(Tech.SteelTanks, 0.7), Is.EqualTo(1 - 0.3 * 1.125).Within(1e-12));

            for (int m = 0; m < 100; m++) research.GainExperience();
            Assert.That(research.ExpertiseOf(Tech.SteelTanks), Is.EqualTo(1), "capped at mastery");
            Assert.That(research.Effect(Tech.SteelTanks, 0.7), Is.EqualTo(0.625).Within(1e-12));
            Assert.That(research.Effect(Tech.SteelTanks, 1.2), Is.EqualTo(1.25).Within(1e-12), "gains grow the same way");
            Assert.That(research.Amount(Tech.SteelTanks, 100), Is.EqualTo(125).Within(1e-12));
        }

        [Test]
        public void ACompanyGetsBetterAtItsTanksOverTenYears()
        {
            var company = Launcher();
            company.Research.Learn(Tech.SteelTanks);
            Assert.That(company.RocketTech.TankCostMultiplier, Is.EqualTo(0.7).Within(1e-9));
            company.Advance(Start.AddYears(3).AddDays(1));
            Assert.That(company.Research.ExpertiseOf(Tech.SteelTanks), Is.EqualTo(0.3).Within(1e-9), "three years in: under a third of the way");
            Assert.That(company.RocketTech.TankCostMultiplier, Is.EqualTo(1 - 0.3 * (1 + 0.25 * 0.3)).Within(1e-9));
            company.Advance(Start.AddYears(10).AddDays(1));
            Assert.That(company.Research.ExpertiseOf(Tech.SteelTanks), Is.EqualTo(1));
            Assert.That(company.RocketTech.TankCostMultiplier, Is.EqualTo(0.625).Within(1e-9));
        }

        [Test]
        public void FlyingTeachesTheTechnologiesItUses()
        {
            var company = Launcher();
            company.Research.Learn(Tech.SteelTanks);
            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles().Last();
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 100, new LaunchTarget("LEO", 500_000, 30), Start.AddDays(2));
            Assume.That(plan.CanReachOrbit, plan.Problem);
            company.RecordLaunch(plan, hired.Name, "Test", hired.CostMillions);
            Assert.That(company.Research.ExperienceMonths(Tech.SteelTanks), Is.EqualTo(0), "a hired rocket teaches nothing about your tanks");

            company.Research.Practise(TechBranch.Structures, Company.PracticePerLaunchMonths);
            Assert.That(company.Research.ExperienceMonths(Tech.SteelTanks), Is.EqualTo(0.5));
            company.Research.Practise(Tech.SteelTanks, 1);
            Assert.That(company.Research.ExperienceMonths(Tech.SteelTanks), Is.EqualTo(1.5));
        }

        [Test]
        public void ARealCompanyStartsMasteredAndItsRocketsStayAsTuned()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var company = new Company(preset.Name, preset.CreateFinances().Create(Start), CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team)
            {
                RealRocketsPricedIn = true,
            };
            foreach (var id in preset.KnownTech) Assert.That(company.Research.ExpertiseOf(id), Is.EqualTo(1), id);
            Assert.That(company.RocketTech.IsBaseline, Is.True);

            // New research still improves them, a little more as it is mastered.
            company.Research.Learn(Tech.StagedCombustion);
            Assert.That(company.RocketTech.IspMultiplier, Is.EqualTo(1.03).Within(1e-9));
            company.Research.SetExperience(new[] { Tech.StagedCombustion }, ResearchState.MonthsToMaster);
            Assert.That(company.RocketTech.IspMultiplier, Is.EqualTo(1.0375).Within(1e-9));
        }

        [Test]
        public void NewRocketTechnologiesChangeTheRockets()
        {
            var company = Launcher();
            var rocket = RocketBlueprint.Pathfinder();
            rocket.Tech = company.RocketTech;
            double dry = rocket.ToDesign().Stages.Sum(s => s.DryMassKg);
            double cost = rocket.CostMillions;
            double isp = rocket.ToDesign().Stages[0].IspVacuumS;
            double failure = company.FailureMultiplier;
            double losses = company.AscentLossesMps;

            foreach (var id in new[]
                     {
                         Tech.CompositeStructures, Tech.StagedCombustion, Tech.TurbopumpRefinements, Tech.PrintedEngines,
                         Tech.AutomatedProduction, Tech.RangeAutomation, Tech.FaultTolerantAvionics, Tech.ClosedLoopGuidance,
                     })
            {
                company.Research.Learn(id);
            }
            rocket.Tech = company.RocketTech;
            Assert.That(rocket.ToDesign().Stages.Sum(s => s.DryMassKg), Is.LessThan(dry), "composite interstages");
            Assert.That(rocket.ToDesign().Stages[0].IspVacuumS, Is.EqualTo(isp * 1.03).Within(1e-9), "staged combustion");
            Assert.That(rocket.CostMillions, Is.LessThan(cost * 0.85), "cheaper engines, assembly and launch operations");
            Assert.That(company.FailureMultiplier, Is.EqualTo(failure * 0.85).Within(1e-9), "fault-tolerant avionics");
            Assert.That(company.AscentLossesMps, Is.EqualTo(losses - 50).Within(1e-9), "closed-loop guidance");
        }

        [Test]
        public void NewSatelliteAndNetworkTechnologiesPay()
        {
            var company = Maker();
            company.Research.Learn(Tech.Imaging);
            double sat = company.SatelliteCostMillions(PayloadKind.Communications, 300);
            double imaging = company.SatelliteIncomeMillions(PayloadKind.EarthImaging, 200);
            var setup = company.NetworkSetup(Start);

            foreach (var id in new[] { Tech.SatelliteProductionLine, Tech.ImageryAnalytics, Tech.FrequencyReuse, Tech.NetworkSoftware, Tech.PhasedArrays, Tech.UserTerminals })
                company.Research.Learn(id);
            Assert.That(company.SatelliteCostMillions(PayloadKind.Communications, 300), Is.EqualTo(sat * 0.85).Within(1e-9));
            Assert.That(company.SatelliteIncomeMillions(PayloadKind.EarthImaging, 200), Is.EqualTo(imaging * 1.2).Within(1e-9));
            var better = company.NetworkSetup(Start);
            Assert.That(better.CapacityMultiplier, Is.EqualTo(1.1).Within(1e-9));
            Assert.That(better.SupportCostMultiplier, Is.EqualTo(setup.SupportCostMultiplier * 0.75).Within(1e-9));
            Assert.That(better.TerminalCostMultiplier, Is.EqualTo(0.6).Within(1e-9));

            var design = new SatelliteDesign("Long life", PayloadKind.Communications, 300);
            double life = company.DesignPerformance(design, 550).LifeYears;
            company.Research.Learn(Tech.ElectricPropulsion);
            company.Research.Learn(Tech.CollisionAvoidance);
            Assert.That(company.DesignPerformance(design, 550).LifeYears, Is.EqualTo(life * 1.1).Within(1e-9));
        }

        [Test]
        public void MasteredPartsDoMoreAndCostLess()
        {
            var company = Maker();
            company.Research.Learn(Tech.PhasedArrays);
            var design = new SatelliteDesign("Array", PayloadKind.Communications, 300);
            design.SetPart(SatelliteSlot.Payload, "phased-array");
            var fresh = company.DesignPerformance(design, 550);
            Assert.That(fresh.CapacityFactor, Is.EqualTo(1.35).Within(1e-9));
            Assert.That(fresh.CostFactor, Is.EqualTo(1.2).Within(1e-9));
            Assert.That(fresh.ElevationReliefDeg, Is.EqualTo(5).Within(1e-9));

            company.Research.SetExperience(new[] { Tech.PhasedArrays }, ResearchState.MonthsToMaster);
            var mastered = company.DesignPerformance(design, 550);
            Assert.That(mastered.CapacityFactor, Is.EqualTo(1 + 0.35 * 1.25).Within(1e-9));
            Assert.That(mastered.CostFactor, Is.EqualTo(1 + 0.2 * 0.75).Within(1e-9));
            Assert.That(mastered.ElevationReliefDeg, Is.EqualTo(6.25).Within(1e-9));
            Assert.That(design.Performance(550).CapacityFactor, Is.EqualTo(1.35).Within(1e-9), "the design alone doesn't know who builds it");
        }

        [Test]
        public void ExpertiseIsSaved()
        {
            var company = Launcher();
            company.Research.Learn(Tech.SteelTanks);
            company.Research.Learn(Tech.FrictionStirWelding);
            company.Research.SetExperience(new[] { Tech.SteelTanks }, 20);
            company.Research.SetExperience(new[] { Tech.FrictionStirWelding }, 3.5);
            var market = new ContractMarket(company, Start, 3, RivalCatalog.Create(null), 25);
            var data = new SaveData { Name = "x", SavedAtUtc = Start, NowUtc = Start, Company = company, Market = market };
            var loaded = SaveGame.Read(SaveGame.Write(data), 1).Company;
            Assert.That(loaded.Research.ExperienceMonths(Tech.SteelTanks), Is.EqualTo(20));
            Assert.That(loaded.Research.ExperienceMonths(Tech.FrictionStirWelding), Is.EqualTo(3.5));
            Assert.That(loaded.RocketTech.Signature, Is.EqualTo(company.RocketTech.Signature));
        }
    }
}
