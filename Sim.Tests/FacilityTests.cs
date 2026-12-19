using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class FacilityTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company NewProvider(double cash = 200) =>
            new Company("Pad Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.LaunchProvider, team: ResearchTeam.Small);

        private static LaunchPlan Plan(LaunchSite site, RocketBlueprint bp, DateTime when) =>
            LaunchPlanner.Plan(site, bp.ToDesign(), 100, new LaunchTarget("LEO", 400_000, 60), when);

        [Test]
        public void CompanyTypesStartWithTheirBuildingsAndPayUpkeep()
        {
            var company = NewProvider();
            var f = company.Facilities;
            Assert.That(f.Get(FacilityKind.RocketFactory).Level, Is.EqualTo(1));
            Assert.That(f.Get(FacilityKind.MissionControl).Level, Is.EqualTo(1));
            Assert.That(f.Get(FacilityKind.ResearchLab).Level, Is.EqualTo(1));
            Assert.That(f.Get(FacilityKind.SatelliteFactory).Level, Is.EqualTo(0));
            Assert.That(f.Pads, Is.Empty);

            var maker = new Company("Sat Co", new FinancialStart { CashMillions = 50 }.Create(Start), CompanyFocus.SatelliteManufacturer);
            Assert.That(maker.Facilities.Get(FacilityKind.SatelliteFactory).Level, Is.EqualTo(1));
            Assert.That(maker.Facilities.Get(FacilityKind.RocketFactory).Level, Is.EqualTo(0));

            company.Advance(Start.AddMonths(2));
            double upkeep = company.Finances.Entries.Where(e => e.Note == "Facility upkeep").Sum(e => -e.AmountMillions);
            Assert.That(upkeep, Is.EqualTo(2 * (0.25 + 0.1 + 0.1)).Within(1e-9));
        }

        [Test]
        public void OwnRocketsNeedAPadThatTakesMonthsToBuild()
        {
            var company = NewProvider();
            var site = LaunchSiteCatalog.Get("kourou");
            var bp = RocketBlueprint.Skylark();
            Assert.That(company.OwnLaunchProblem(site, 30_000, Start), Does.Contain("no launch pad"));
            Assert.Throws<InvalidOperationException>(() => company.RecordLaunch(Plan(site, bp, Start), bp.Name, "Test", bp.CostMillions, ownRocket: true));

            double cash = company.FundsMillions;
            var pad = company.Facilities.StartPad(site, Start);
            double cost = FacilityCatalog.BuildCostMillions(FacilityKind.LaunchPad, 1) + 0.1 * site.LandCostMillions;
            Assert.That(company.FundsMillions, Is.EqualTo(cash - cost).Within(1e-9));
            Assert.That(company.Finances.Assets.Any(a => a.Kind == AssetKind.LaunchInfrastructure), Is.True);
            Assert.That(pad.Status, Is.EqualTo(FacilityStatus.UnderConstruction));
            Assert.That(company.OwnLaunchProblem(site, 30_000, Start.AddMonths(2)), Does.Contain("being built"));

            company.Advance(Start.AddMonths(4).AddDays(1));
            Assert.That(pad.Level, Is.EqualTo(1));
            var when = Start.AddMonths(4).AddDays(2);
            Assert.That(company.OwnLaunchProblem(site, 30_000, when), Is.Null);
            Assert.That(company.OwnLaunchProblem(site, 400_000, when), Does.Contain("Upgrade the pad"));

            company.RecordLaunch(Plan(site, bp, when), bp.Name, "Test", bp.CostMillions, ownRocket: true);
            Assert.That(pad.Condition, Is.EqualTo(100 - FacilityCatalog.PadWearPerLaunch));
            Assert.That(company.OwnLaunchProblem(site, 30_000, when.AddDays(10)), Does.Contain("readied"));
            Assert.That(company.OwnLaunchProblem(site, 30_000, when.AddDays(22)), Is.Null);
        }

        [Test]
        public void BuildingsWearOutFasterWithoutMaintenanceAndCanBeRepaired()
        {
            var company = NewProvider();
            var lab = company.Facilities.Get(FacilityKind.ResearchLab);
            var factory = company.Facilities.Get(FacilityKind.RocketFactory);
            company.Facilities.SetMaintenance(factory, false);
            company.Advance(Start.AddMonths(10));
            Assert.That(lab.Condition, Is.EqualTo(100 - 10 * FacilityCatalog.MonthlyWear).Within(1e-9));
            Assert.That(factory.Condition, Is.EqualTo(100 - 10 * FacilityCatalog.MonthlyWearUnmaintained).Within(1e-9));
            Assert.That(factory.Status, Is.EqualTo(FacilityStatus.Worn));

            company.Advance(Start.AddMonths(15));
            Assert.That(factory.Status, Is.EqualTo(FacilityStatus.OutOfService));
            Assert.That(company.OwnLaunchProblem(LaunchSiteCatalog.Get("kourou"), 30_000, Start.AddMonths(15)), Does.Contain("out of service"));

            double cost = company.Facilities.RepairCostMillions(factory);
            Assert.That(cost, Is.EqualTo(0.75 * FacilityCatalog.RepairShare * FacilityCatalog.BuildCostMillions(FacilityKind.RocketFactory, 1)).Within(0.01));
            double cash = company.FundsMillions;
            company.Facilities.Repair(factory);
            Assert.That(factory.Condition, Is.EqualTo(100));
            Assert.That(company.FundsMillions, Is.EqualTo(cash - cost).Within(1e-9));
        }

        [Test]
        public void ModulesTakeTimeAndImproveTheirBuilding()
        {
            var company = NewProvider();
            var bp = RocketBlueprint.Skylark();
            bp.Tech = company.RocketTech;
            double before = bp.CostMillions;

            var factory = company.Facilities.Get(FacilityKind.RocketFactory);
            var bay = ModuleCatalog.Get(ModuleCatalog.IntegrationBay);
            Assert.That(company.Facilities.UpgradeProblem(factory), Does.Contain("modules"), "headquarters buildings grow with modules, not levels");
            company.Facilities.StartModule(factory, bay, Start);
            Assert.That(factory.IsUpgrading, Is.True);
            Assert.That(company.Facilities.ModuleProblem(factory, ModuleCatalog.Get(ModuleCatalog.TankLine)), Does.Contain("Already adding"));
            company.Advance(Start.AddMonths(bay.Months).AddDays(-1));
            Assert.That(factory.Count(ModuleCatalog.IntegrationBay), Is.EqualTo(0), "still building");
            company.Advance(Start.AddMonths(bay.Months).AddDays(1));
            Assert.That(factory.Count(ModuleCatalog.IntegrationBay), Is.EqualTo(1));
            bp.Tech = company.RocketTech;
            Assert.That(bp.CostMillions, Is.EqualTo(before * 0.94).Within(1e-9));

            // A computing cluster makes more science.
            var lab = company.Facilities.Get(FacilityKind.ResearchLab);
            company.Facilities.StartModule(lab, ModuleCatalog.Get(ModuleCatalog.Computing), company.Finances.NowUtc);
            company.Advance(company.Finances.NowUtc.AddMonths(3));
            Assert.That(lab.Count(ModuleCatalog.Computing), Is.EqualTo(1));
            double science = company.Research.Science;
            var month = new DateTime(company.Finances.NowUtc.Year, company.Finances.NowUtc.Month, 1).AddMonths(2);
            company.Advance(month);
            double perMonth = (company.Research.Science - science) / 2;
            Assert.That(perMonth, Is.EqualTo(ResearchTeamInfo.SciencePerMonth(ResearchTeam.Small) * 1.15).Within(1e-6));
        }

        [Test]
        public void ModulesHaveLimitsAndNeedTheirPrerequisites()
        {
            var company = NewProvider(800);
            var f = company.Facilities;
            var satellites = f.Get(FacilityKind.SatelliteFactory);
            var room = ModuleCatalog.Get(ModuleCatalog.CleanRoom);
            Assert.That(f.ModuleProblem(satellites, room), Does.Contain("first"), "the main building comes first");

            f.StartUpgrade(satellites, Start);
            var now = Start.AddMonths(FacilityCatalog.BuildMonths(FacilityKind.SatelliteFactory, 1));
            company.Advance(now);
            Assert.That(f.SatelliteBuildSlots, Is.EqualTo(1));
            Assert.That(f.ModuleProblem(satellites, ModuleCatalog.Get(ModuleCatalog.ProductionLine)), Does.Contain("clean room"));
            Assert.That(f.ModuleProblem(satellites, ModuleCatalog.Get(ModuleCatalog.AntennaRange)), Does.Contain("Research"));
            for (int i = 0; i < room.MaxCount; i++)
            {
                f.StartModule(satellites, room, now);
                now = now.AddMonths(room.Months);
                company.Advance(now);
            }
            Assert.That(f.SatelliteBuildSlots, Is.EqualTo(1 + room.MaxCount));
            Assert.That(f.ModuleProblem(satellites, room), Does.Contain("At most"));
            Assert.That(f.ModuleProblem(satellites, ModuleCatalog.Get(ModuleCatalog.ProductionLine)), Is.Null);

            // A worn building's modules work at half strength; out of service it does nothing.
            satellites.Condition = 50;
            Assert.That(f.SatelliteBuildSlots, Is.EqualTo(1 + room.MaxCount / 2));
            satellites.Condition = 20;
            Assert.That(f.SatelliteBuildSlots, Is.EqualTo(0));
        }

        [Test]
        public void PadsStillGrowInLevels()
        {
            var company = NewProvider(400);
            var pad = company.Facilities.StartPad(LaunchSiteCatalog.Get("mahia"), Start);
            company.Advance(Start.AddMonths(5));
            Assert.That(pad.Level, Is.EqualTo(1));
            company.Facilities.StartUpgrade(pad, company.Finances.NowUtc);
            company.Advance(company.Finances.NowUtc.AddMonths(FacilityCatalog.BuildMonths(FacilityKind.LaunchPad, 2)));
            Assert.That(pad.Level, Is.EqualTo(2));
            Assert.That(company.Facilities.PadCapacityTonnes(LaunchSiteCatalog.Get("mahia")), Is.EqualTo(900));
        }

        [Test]
        public void LaunchControlShortensPadTurnaround()
        {
            var company = NewProvider(400);
            var pad = company.Facilities.AddPad("mahia", 1);
            Assert.That(pad.TurnaroundDays, Is.EqualTo(21));
            var control = company.Facilities.Get(FacilityKind.MissionControl);
            company.Facilities.StartModule(control, ModuleCatalog.Get(ModuleCatalog.LaunchControl), Start);
            company.Advance(Start.AddMonths(5));
            Assert.That(pad.TurnaroundDays, Is.EqualTo(16));
        }

        [Test]
        public void OldLevelsBecomeModules()
        {
            var company = NewProvider();
            var f = company.Facilities;
            f.Restore(FacilityKind.RocketFactory, null, 3, 100, true, 0, default, null);
            var factory = f.Get(FacilityKind.RocketFactory);
            Assert.That(factory.Level, Is.EqualTo(1));
            Assert.That(factory.Modules, Is.EquivalentTo(ModuleCatalog.StarterSet(FacilityKind.RocketFactory, 3)));
            Assert.That(f.LaunchFailureMultiplier, Is.LessThan(1), "a big factory has a quality lab");
        }

        [Test]
        public void RealCompaniesRocketsStayTunedUntilTheyUpgrade()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var company = new Company(preset.Name, new FinancialStart { CashMillions = 500 }.Create(Start), CompanyFocus.LaunchProvider,
                preset.KnownTech, preset.Team) { RealRocketsPricedIn = true };
            preset.SetUpFacilities(company.Facilities);
            Assert.That(company.Facilities.PadAt("mahia").Level, Is.EqualTo(1));
            Assert.That(company.RocketTech.IsBaseline, Is.True);
            Assert.That(company.OwnLaunchProblem(LaunchSiteCatalog.Get("mahia"), 13_000, Start), Is.Null);

            var factory = company.Facilities.Get(FacilityKind.RocketFactory);
            company.Facilities.StartModule(factory, ModuleCatalog.Get(ModuleCatalog.IntegrationBay), Start);
            company.Advance(Start.AddMonths(15));
            Assert.That(company.RocketTech.ProductionCostMultiplier, Is.EqualTo(0.94).Within(1e-9));
        }

        [Test]
        public void MissionControlLimitsHowManyContractsYouTakeOn()
        {
            var company = NewProvider(500);
            var market = new ContractMarket(company, Start, 7, RivalCatalog.Create(null), 30);
            int slots = market.PlayerContractSlots;
            Assert.That(slots, Is.EqualTo(3));
            var open = market.Open.Where(c => c.Type == ContractType.Launch).ToList();
            for (int day = 1; open.Count <= slots && day < 90; day++)
            {
                market.Advance(Start.AddDays(day));
                open = market.Open.Where(c => c.Type == ContractType.Launch).ToList();
            }
            Assert.That(open.Count, Is.GreaterThan(slots));
            for (int i = 0; i < slots; i++) market.PlaceBid(open[i], open[i].BudgetMillions);
            Assert.That(market.BidProblem(open[slots], open[slots].BudgetMillions), Does.Contain("Mission control"));
            // Changing a bid already placed is fine.
            Assert.That(market.BidProblem(open[0], open[0].BudgetMillions * 0.9), Is.Null);
        }
    }
}
