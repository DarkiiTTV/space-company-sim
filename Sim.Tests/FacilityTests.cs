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
        public void UpgradesTakeTimeAndImproveTheirEffect()
        {
            var company = NewProvider();
            var bp = RocketBlueprint.Skylark();
            bp.Tech = company.RocketTech;
            double before = bp.CostMillions;

            var factory = company.Facilities.Get(FacilityKind.RocketFactory);
            company.Facilities.StartUpgrade(factory, Start);
            Assert.That(factory.IsUpgrading, Is.True);
            Assert.That(company.Facilities.UpgradeProblem(factory), Does.Contain("Already"));
            company.Advance(Start.AddMonths(8));
            Assert.That(factory.Level, Is.EqualTo(1), "still building");
            company.Advance(Start.AddMonths(9).AddDays(1));
            Assert.That(factory.Level, Is.EqualTo(2));
            bp.Tech = company.RocketTech;
            Assert.That(bp.CostMillions, Is.EqualTo(before * 0.9).Within(1e-9));

            // A better lab makes more science.
            var lab = company.Facilities.Get(FacilityKind.ResearchLab);
            company.Facilities.StartUpgrade(lab, company.Finances.NowUtc);
            company.Advance(company.Finances.NowUtc.AddMonths(7));
            Assert.That(lab.Level, Is.EqualTo(2));
            double science = company.Research.Science;
            var month = new DateTime(company.Finances.NowUtc.Year, company.Finances.NowUtc.Month, 1).AddMonths(2);
            company.Advance(month);
            double perMonth = (company.Research.Science - science) / 2;
            Assert.That(perMonth, Is.EqualTo(ResearchTeamInfo.SciencePerMonth(ResearchTeam.Small) * 1.4).Within(1e-6));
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

            company.Facilities.StartUpgrade(company.Facilities.Get(FacilityKind.RocketFactory), Start);
            company.Advance(Start.AddMonths(15));
            Assert.That(company.RocketTech.ProductionCostMultiplier, Is.EqualTo(0.8 / 0.9).Within(1e-9));
        }

        [Test]
        public void MissionControlLimitsHowManyContractsYouTakeOn()
        {
            var company = NewProvider(500);
            var market = new ContractMarket(company, Start, 7, RivalCatalog.Create(null), 30);
            int slots = market.PlayerContractSlots;
            Assert.That(slots, Is.EqualTo(2));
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
