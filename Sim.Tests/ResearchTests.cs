using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class TechTreeTests
    {
        [Test]
        public void EveryRequirementExistsAndComesFromTheSameOrEarlierEra()
        {
            foreach (var node in TechTree.All)
            {
                foreach (var id in node.Requires)
                {
                    Assert.That(TechTree.Exists(id), $"{node.Id} needs unknown {id}");
                    Assert.That(TechTree.Get(id).Era, Is.LessThanOrEqualTo(node.Era), $"{node.Id} needs later {id}");
                }
            }
        }

        [Test]
        public void IdsAreUniqueAndTheTreeHasNoCycles()
        {
            Assert.That(TechTree.All.Select(n => n.Id).Distinct().Count(), Is.EqualTo(TechTree.All.Count));
            var state = new Dictionary<string, int>();
            bool Visit(string id)
            {
                if (state.TryGetValue(id, out int s)) return s == 2;
                state[id] = 1;
                foreach (var r in TechTree.Get(id).Requires)
                {
                    if (!Visit(r)) return false;
                }
                state[id] = 2;
                return true;
            }
            foreach (var node in TechTree.All) Assert.That(Visit(node.Id), $"cycle through {node.Id}");
        }

        [Test]
        public void EveryBranchHasNodesInEveryEra()
        {
            foreach (TechBranch branch in Enum.GetValues(typeof(TechBranch)))
            {
                for (int era = 1; era <= 3; era++)
                {
                    Assert.That(TechTree.All.Any(n => n.Branch == branch && n.Era == era), $"{branch} era {era}");
                }
            }
        }

        [Test]
        public void EveryGenericEngineIsInTheTree()
        {
            foreach (var engine in EngineCatalog.All.Where(e => e.Maker == null))
            {
                var needs = TechTree.EngineRequirements(engine.Id).ToList();
                Assert.That(needs, Is.Not.Empty, engine.Id);
                Assert.That(needs.All(TechTree.Exists), engine.Id);
            }
        }
    }

    public class ResearchStateTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        [Test]
        public void ResearchCostsScienceAndTakesTime()
        {
            var research = new ResearchState(new[] { Tech.KeroseneEngines }, 100);
            var node = TechTree.Get(Tech.VacuumNozzles);
            Assert.That(research.WhyNot(node), Is.Null);
            research.Start(node, Start);
            Assert.That(research.Science, Is.EqualTo(100 - node.ScienceCost));
            Assert.That(research.WhyNot(TechTree.Get(Tech.Staging)), Does.Contain("busy"));

            TechNode finished = null;
            research.Completed += n => finished = n;
            research.Advance(Start.AddMonths(node.Months).AddDays(-1));
            Assert.That(research.Knows(node.Id), Is.False);
            Assert.That(research.Progress(Start.AddMonths(node.Months).AddDays(-1)), Is.InRange(0.5, 1));
            research.Advance(Start.AddMonths(node.Months));
            Assert.That(research.Knows(node.Id), Is.True);
            Assert.That(finished, Is.SameAs(node));
            Assert.That(research.Active, Is.Null);
        }

        [Test]
        public void MissingRequirementsAndScienceAreExplained()
        {
            var research = new ResearchState(science: 5);
            Assert.That(research.WhyNot(TechTree.Get(Tech.VacuumNozzles)), Does.StartWith("Needs Small kerosene"));
            Assert.That(research.WhyNot(TechTree.Get(Tech.KeroseneEngines)), Does.Contain("more science"));
            Assert.Throws<InvalidOperationException>(() => research.Start(TechTree.Get(Tech.KeroseneEngines), Start));
        }

        [Test]
        public void HomeBranchIsCheaper()
        {
            var node = TechTree.Get(Tech.SmallBus);
            var research = new ResearchState { HomeBranch = node.Branch };
            Assert.That(research.CostOf(node), Is.EqualTo(Math.Round(node.ScienceCost * ResearchState.HomeBranchDiscount)));
        }

        [Test]
        public void CancellingLosesTheScience()
        {
            var research = new ResearchState(science: 100);
            var node = TechTree.Get(Tech.KeroseneEngines);
            research.Start(node, Start);
            research.Cancel();
            Assert.That(research.Active, Is.Null);
            Assert.That(research.Science, Is.EqualTo(100 - node.ScienceCost));
            Assert.That(research.Knows(node.Id), Is.False);
        }

        [Test]
        public void UnknownTechIsRejected()
        {
            Assert.Throws<ArgumentException>(() => new ResearchState(new[] { "warp-drive" }));
        }
    }

    public class CompanyFocusTests
    {
        private static CompanyFinances Cash(double millions) =>
            new FinancialStart { CashMillions = millions }.Create(Company.DefaultStartUtc);

        [Test]
        public void EveryPlayableTypeStartsWithKnowledgeThatExists()
        {
            foreach (var info in CompanyFocusInfo.All.Where(i => i.IsPlayable))
            {
                Assert.That(info.StartingTech, Is.Not.Empty, info.Name);
                foreach (var id in info.StartingTech)
                {
                    Assert.That(TechTree.Exists(id), $"{info.Name}: {id}");
                    // Starting knowledge must be self-consistent: nothing known without what it builds on.
                    Assert.That(TechTree.Get(id).Requires.All(info.StartingTech.Contains), $"{info.Name}: {id}");
                }
            }
        }

        [Test]
        public void PresetKnowledgeIsSelfConsistent()
        {
            foreach (var preset in CompanyPresets.All)
            {
                var known = preset.KnownTech.ToList();
                foreach (var id in known)
                {
                    Assert.That(TechTree.Get(id).Requires.All(known.Contains), $"{preset.Name}: {id}");
                }
            }
        }

        [Test]
        public void LaunchProviderFliesItsOwnSmallRocket()
        {
            var company = new Company("Rocket Co", Cash(50));
            Assert.That(company.CanFlyOwnRockets, Is.True);
            Assert.That(company.MaxStages, Is.EqualTo(RocketBlueprint.MaxStages));
            Assert.That(company.AvailableEngines.Where(e => !e.SoldToAll).Select(e => e.Id), Is.EquivalentTo(new[] { "pip", "pip-v" }));
            Assert.That(company.AvailableEngines.Where(e => e.SoldToAll).All(e => e.Maker == EngineCatalog.CorvaneId), Is.True, "and engines it can buy");
            Assert.That(company.FocusInfo.CreateRockets(), Has.Count.EqualTo(1));
            Assert.That(company.RocketTech.LaunchOperationsMultiplier, Is.EqualTo(0.5));
        }

        [Test]
        public void SatelliteMakerHiresLaunchesAndBuildsCheaperSatellites()
        {
            var maker = new Company("Sat Co", Cash(50), CompanyFocus.SatelliteManufacturer);
            var provider = new Company("Rocket Co", Cash(50));
            Assert.That(maker.CanFlyOwnRockets, Is.False);
            Assert.That(maker.AvailableEngines.All(e => e.SoldToAll), Is.True, "only engines it can buy");
            Assert.That(maker.FocusInfo.CreateRockets(), Is.Empty);
            Assert.That(maker.MaxSatelliteKg, Is.EqualTo(3_000));
            Assert.That(maker.SatelliteCostMillions(PayloadKind.Communications, 1_000),
                Is.EqualTo(SatelliteEconomics.BuildCostMillions(PayloadKind.Communications, 1_000) * 0.7).Within(1e-9));
            Assert.That(provider.PayloadProblem(PayloadKind.Communications, 30), Does.Contain("Communications"));
            Assert.That(maker.PayloadProblem(PayloadKind.Communications, 3_500), Does.Contain("3,000 kg"));
            Assert.That(maker.PayloadProblem(PayloadKind.EarthImaging, 100), Does.Contain("Imaging"));
            Assert.That(maker.PayloadProblem(PayloadKind.TestMass, 50_000), Is.Null);
        }

        [Test]
        public void GroundStationsAndStrengthsChangeSatelliteIncome()
        {
            var maker = new Company("Sat Co", Cash(50), CompanyFocus.SatelliteManufacturer);
            var op = new Company("Op Co", Cash(50), CompanyFocus.SatelliteOperator);
            var eo = new Company("Eye Co", Cash(50), CompanyFocus.EarthObservation);
            double imaging = SatelliteEconomics.MonthlyRevenueMillions(PayloadKind.EarthImaging, 400);
            // Communications satellites earn through the network; strengths and ground stations scale what they earn there.
            Assert.That(op.SatelliteIncomeMillions(PayloadKind.Communications, 400), Is.EqualTo(0));
            Assert.That(maker.CommsIncomeMultiplier, Is.EqualTo(SatelliteEconomics.RentedGroundShare).Within(1e-9));
            Assert.That(op.CommsIncomeMultiplier, Is.EqualTo(1.25).Within(1e-9));
            Assert.That(eo.SatelliteIncomeMillions(PayloadKind.EarthImaging, 400), Is.EqualTo(imaging * 1.25).Within(1e-9));
            Assert.That(op.SatelliteIncomeMillions(PayloadKind.TestMass, 400), Is.EqualTo(0));
        }

        [Test]
        public void PropulsionCompanyKnowsBiggerEnginesButMustLearnToFly()
        {
            var company = new Company("Engine Co", Cash(50), CompanyFocus.PropulsionMaker);
            Assert.That(company.AvailableEngines.Select(e => e.Id), Does.Contain("corvid"));
            Assert.That(company.CanFlyOwnRockets, Is.False);
            Assert.That(company.MaxStages, Is.EqualTo(2));
            Assert.That(company.RocketTech.TankCostMultiplier, Is.EqualTo(0.7));
            Assert.That(company.RocketTech.EngineCostMultiplier, Is.EqualTo(0.75));

            var rocket = company.FocusInfo.CreateRockets().Single();
            double baseline = rocket.CostMillions;
            rocket.Tech = company.RocketTech;
            Assert.That(rocket.CostMillions, Is.LessThan(baseline));
        }

        [Test]
        public void RealCompaniesKeepTheirOwnEngines()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var company = new Company(preset.Name, Cash(50), knownTech: preset.KnownTech)
            {
                Profile = new CompanyProfile(preset.Name, LogoDesign.Default, new GeodeticPosition(0, 0, 0), "HQ", "Country", "XX", preset.Id),
            };
            var engines = company.AvailableEngines.Select(e => e.Id).ToList();
            Assert.That(engines, Does.Contain("rutherford"));
            Assert.That(engines, Does.Not.Contain("merlin-1d"));
            Assert.That(company.CanFlyOwnRockets, Is.True);
        }

        [Test]
        public void RealCompaniesStartAsLaunchProvidersWithRocketsAsTuned()
        {
            foreach (var preset in CompanyPresets.All)
            {
                var company = new Company(preset.Name, Cash(50), CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team)
                {
                    RealRocketsPricedIn = true,
                };
                preset.SetUpFacilities(company.Facilities);
                Assert.That(company.MaxSatelliteKg, Is.EqualTo(0), preset.Name + " has no satellite know-how");
                Assert.That(company.PayloadProblem(PayloadKind.Communications, 100), Is.Not.Null);
                Assert.That(company.RocketTech.IsBaseline, Is.True, preset.Name + " rockets stay as tuned");

                // Research done in the game still improves them.
                if (!company.Research.Knows(Tech.SteelTanks))
                {
                    company.Research.Learn(Tech.SteelTanks);
                    Assert.That(company.RocketTech.TankCostMultiplier, Is.LessThan(1));
                }
            }
        }

        [Test]
        public void ResearchTeamCostsSalaryAndMakesScience()
        {
            var company = new Company("Rocket Co", Cash(50), team: ResearchTeam.Medium);
            double science = company.Research.Science;
            company.Advance(Company.DefaultStartUtc.AddMonths(3));
            Assert.That(company.Research.Science, Is.EqualTo(science + 3 * 15).Within(1e-9));
            Assert.That(company.Finances.Entries.Where(e => e.Category == LedgerCategory.Research).Sum(e => -e.AmountMillions),
                Is.EqualTo(3 * 1.0).Within(1e-9));

            company.SetResearchTeam(ResearchTeam.None);
            science = company.Research.Science;
            double cash = company.FundsMillions;
            company.Advance(Company.DefaultStartUtc.AddMonths(4));
            Assert.That(company.Research.Science, Is.EqualTo(science));
            Assert.That(company.FundsMillions, Is.EqualTo(cash - company.Facilities.MonthlyUpkeepMillions).Within(1e-9));
        }

        [Test]
        public void FlightsEarnScienceAndBetterAscentsSaveDeltaV()
        {
            var company = new Company("Rocket Co", Cash(50), team: ResearchTeam.None);
            var bp = RocketBlueprint.Skylark();
            var site = LaunchSiteCatalog.All.First(s => s.Id == "cape-canaveral");
            var plan = LaunchPlanner.Plan(site, bp.ToDesign(), 100, new LaunchTarget("LEO", 400_000, 30),
                Company.DefaultStartUtc.AddDays(5), company.AscentLossesMps);
            double science = company.Research.Science;
            company.RecordLaunch(plan, bp.Name, "Test", bp.CostMillions);
            Assert.That(company.Research.Science, Is.EqualTo(science + 10 + Company.FirstOrbitScience));

            company.Research.Learn(Tech.AscentProfiles);
            var better = LaunchPlanner.Plan(site, bp.ToDesign(), 100, new LaunchTarget("LEO", 400_000, 30),
                Company.DefaultStartUtc.AddDays(5), company.AscentLossesMps);
            Assert.That(better.Ascent.DeltaVMps, Is.EqualTo(plan.Ascent.DeltaVMps - 100).Within(1e-6));
        }

        [Test]
        public void HiredLaunchesCostTheirListPrice()
        {
            var vehicles = LaunchMarket.Vehicles();
            Assert.That(vehicles, Has.Count.EqualTo(3));
            foreach (var bp in vehicles)
            {
                Assert.That(bp.IsHired, Is.True);
                Assert.That(bp.CostMillions, Is.EqualTo(bp.HirePriceMillions.Value));
                bp.Tech = new RocketTech { LaunchOperationsMultiplier = 0.5, TankCostMultiplier = 0.5 };
                Assert.That(bp.CostMillions, Is.EqualTo(bp.HirePriceMillions.Value));
                double leo = PayloadCalculator.MaxPayloadKg(bp.ToDesign(), LaunchBudget.ToCircularOrbit(28.5, 400_000, 28.5).DeltaVMps);
                Assert.That(leo, Is.GreaterThan(300), bp.Name);
            }
        }
    }
}
