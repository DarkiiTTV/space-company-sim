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
using SpaceCompany.Core.Save;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    /// <summary>Satellites have to be built (or bought) before they fly: production lines, storage, makers' quotes.</summary>
    public class ProductionTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company NewCompany(CompanyFocus focus, double cash = 500) =>
            new Company("Sat Co", new FinancialStart { CashMillions = cash }.Create(Start), focus, team: ResearchTeam.None);

        private static ContractMarket Market(Company player) =>
            new ContractMarket(player, Start, 7, RivalCatalog.Create(null), RivalCatalog.StartingReputation(null));

        private static SatelliteDesign Comsat(double kg = 300) => new SatelliteDesign("Relay", PayloadKind.Communications, kg);

        private static DateTime Months(double months) => Start.AddDays(months * 30.44);

        [Test]
        public void TheFactoryBuildsSatellitesOneLineMonthAtATime()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            Assert.That(maker.ProductionLines, Is.EqualTo(1), "a bare factory has one production line");
            Assert.That(maker.BuildProblem(design, 4), Is.Null);

            double cash = maker.FundsMillions, worth = maker.Finances.NetWorth;
            double cost = maker.DesignCostMillions(design, 4);
            var order = maker.OrderSatellites(design, 4, Start);
            Assert.That(maker.FundsMillions, Is.EqualTo(cash - cost).Within(1e-9), "paid when ordered");
            Assert.That(maker.Finances.InventoryMillions, Is.EqualTo(cost).Within(1e-9));
            Assert.That(maker.Finances.NetWorth, Is.EqualTo(worth).Within(1e-9), "cash turned into satellites, not lost");
            Assert.That(maker.SatellitesTiedTo(design), Is.EqualTo(4));

            double first = Company.FirstUnitMonths(300), repeat = maker.RepeatUnitMonths(300);
            Assert.That(first, Is.EqualTo(1 + 2.5 * Math.Sqrt(0.3)).Within(1e-9));
            Assert.That(repeat, Is.EqualTo(first / 2).Within(1e-9), "repeat satellites take half as long");
            repeat *= Company.SeriesLearning(4);
            Assert.That(Company.SeriesLearning(4), Is.EqualTo(Math.Pow(4, -0.3)).Within(1e-9), "and less in a bigger order");
            Assert.That(maker.WorkFor(design, 4), Is.EqualTo(first + 3 * repeat).Within(1e-9));
            Assert.That(maker.MonthsToBuild(design, 4), Is.EqualTo(2 * (first + 3 * repeat)).Within(1e-9), "a second order waits for the first");

            Assert.That(maker.MonthsLeft(order, Start), Is.EqualTo(first + 3 * repeat).Within(1e-9));
            maker.Advance(Months(first - 0.1));
            Assert.That(maker.StoredCount(design), Is.EqualTo(0));
            Assert.That(maker.MonthsLeft(order, Months(first - 0.1)), Is.EqualTo(3 * repeat + 0.1).Within(1e-6));
            maker.Advance(Months(first + 0.1));
            Assert.That(maker.StoredCount(design), Is.EqualTo(1));
            Assert.That(order.Built, Is.EqualTo(1));
            maker.Advance(Months(first + 3 * repeat + 0.1));
            Assert.That(maker.StoredCount(design), Is.EqualTo(4));
            Assert.That(maker.Orders, Is.Empty);
            Assert.That(maker.Stored.Single().ValueMillions, Is.EqualTo(cost).Within(1e-9));
            Assert.That(maker.SatellitesTiedTo(design), Is.EqualTo(4));
        }

        [Test]
        public void ClientBuildsComeFirstAndCleanRoomsAddLines()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            int clientBuilds = 1;
            maker.ClientBuildLines = () => clientBuilds;
            maker.OrderSatellites(design, 1, Start);
            Assert.That(maker.FreeProductionLines, Is.EqualTo(0));
            Assert.That(maker.MonthsToBuild(design, 1), Is.EqualTo(double.PositiveInfinity));
            maker.Advance(Months(6));
            Assert.That(maker.StoredCount(design), Is.EqualTo(0), "the only line was busy with a client's satellite");

            maker.Facilities.TakeOver(FacilityKind.SatelliteFactory, new[] { ModuleCatalog.CleanRoom });
            Assert.That(maker.ProductionLines, Is.EqualTo(2));
            Assert.That(maker.FreeProductionLines, Is.EqualTo(1));
            maker.Advance(Months(6 + Company.FirstUnitMonths(300) + 0.1));
            Assert.That(maker.StoredCount(design), Is.EqualTo(1), "the clean room's line built it");

            clientBuilds = 0;
            Assert.That(maker.FreeProductionLines, Is.EqualTo(2));
        }

        [Test]
        public void ASeriesProductionLineMakesRepeatSatellitesQuickerAndCheaper()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            double cost = maker.DesignCostMillions(design, 10), work = maker.WorkFor(design, 10);
            maker.Facilities.TakeOver(FacilityKind.SatelliteFactory, new[] { ModuleCatalog.ProductionLine });
            Assert.That(maker.Facilities.SeriesBuildShare, Is.EqualTo(0.3).Within(1e-9));
            Assert.That(maker.DesignCostMillions(design, 10), Is.EqualTo(cost * 0.85).Within(1e-9));
            double first = Company.FirstUnitMonths(300);
            Assert.That(work, Is.EqualTo(first + 9 * first * 0.5 * Company.SeriesLearning(10)).Within(1e-9));
            Assert.That(maker.WorkFor(design, 10), Is.EqualTo(first + 9 * first * 0.3 * Company.SeriesLearning(10)).Within(1e-9));
        }

        [Test]
        public void CancellingRefundsTheSatellitesNotYetBuilt()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            double cash = maker.FundsMillions;
            var order = maker.OrderSatellites(design, 3, Start);
            maker.Advance(Months(Company.FirstUnitMonths(300) + 0.1));
            Assert.That(order.Built, Is.EqualTo(1));

            maker.CancelOrder(order);
            Assert.That(maker.Orders, Is.Empty);
            Assert.That(maker.StoredCount(design), Is.EqualTo(1), "the finished one stays");
            Assert.That(maker.Finances.InventoryMillions, Is.EqualTo(order.UnitCostMillions).Within(1e-9));
            double upkeep = maker.Finances.Entries.Where(e => e.Note == "Facility upkeep").Sum(e => e.AmountMillions);
            double other = maker.Finances.Entries.Where(e => e.Category != LedgerCategory.CapitalSpending && e.Note != "Facility upkeep")
                .Sum(e => e.AmountMillions);
            Assert.That(maker.FundsMillions, Is.EqualTo(cash - order.UnitCostMillions + upkeep + other).Within(1e-6));
        }

        [Test]
        public void WithoutAFactoryYouBuyFromAMakerWhoChargesMore()
        {
            var op = NewCompany(CompanyFocus.SatelliteOperator);
            var market = Market(op);
            var design = Comsat();
            Assert.That(op.BuildProblem(design, 4), Does.Contain("no satellite factory"));
            Assert.That(op.MonthsToBuild(design, 4), Is.EqualTo(double.PositiveInfinity));

            var quotes = market.SatelliteQuotes(design, 4).ToList();
            Assert.That(quotes.Select(q => q.Maker.Id), Is.EquivalentTo(new[] { "kettleby", "novaform" }), "Lindqvist builds imaging satellites only");
            var cheapest = quotes.First();
            Assert.That(cheapest.Maker.Id, Is.EqualTo("kettleby"));
            double list = op.DesignListCostMillions(design, 4);
            Assert.That(cheapest.PriceMillions, Is.EqualTo(Math.Round(list * Company.MakerMarkup, 2)).Within(1e-9));
            Assert.That(cheapest.Months, Is.InRange(3, 8));
            Assert.That(market.SatelliteQuotes(new SatelliteDesign("Huge", PayloadKind.Communications, 3_000), 1).Select(q => q.Maker.Id),
                Is.EqualTo(new[] { "novaform" }), "only Novaform builds big satellites");

            double cash = op.FundsMillions;
            double sales = cheapest.Maker.Books.CurrentQuarter.Total(LedgerCategory.ContractRevenue);
            var order = market.BuySatellites(design, 4, cheapest, Start);
            Assert.That(op.FundsMillions, Is.EqualTo(cash - cheapest.PriceMillions).Within(1e-9));
            Assert.That(cheapest.Maker.Books.CurrentQuarter.Total(LedgerCategory.ContractRevenue) - sales,
                Is.EqualTo(cheapest.PriceMillions).Within(1e-9), "the maker is paid");
            Assert.That(order.DeliveryUtc, Is.EqualTo(Start.AddMonths(cheapest.Months)));
            Assert.That(op.SatellitesTiedTo(design), Is.EqualTo(4));

            op.Advance(Start.AddMonths(cheapest.Months).AddDays(-1));
            Assert.That(op.StoredCount(design), Is.EqualTo(0));
            op.Advance(Start.AddMonths(cheapest.Months));
            Assert.That(op.StoredCount(design), Is.EqualTo(4), "they arrive all at once");
            Assert.That(op.Orders, Is.Empty);
        }

        [Test]
        public void BuildingYourOwnSavesTheMakersMargin()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var market = Market(maker);
            var design = Comsat();
            double own = maker.DesignCostMillions(design, 8);
            double bought = market.SatelliteQuotes(design, 8).First().PriceMillions;
            Assert.That(own / bought, Is.EqualTo(0.7 / 1.3).Within(0.01), "a manufacturer pays 70% of list, a maker charges 130%");

            var discounts = maker.SatelliteDiscounts().ToList();
            Assert.That(discounts.Single().Name, Does.Contain("manufacturer"));
            Assert.That(discounts.Single().Factor, Is.EqualTo(0.7).Within(1e-9));
            maker.Facilities.TakeOver(FacilityKind.SatelliteFactory, new[] { ModuleCatalog.ProductionLine });
            maker.Research.Learn(Tech.SatelliteProductionLine);
            discounts = maker.SatelliteDiscounts().ToList();
            Assert.That(discounts.Count, Is.EqualTo(3));
            double product = discounts.Aggregate(1.0, (p, d) => p * d.Factor);
            Assert.That(maker.DesignCostMillions(design, 8), Is.EqualTo(maker.DesignListCostMillions(design, 8) * product).Within(1e-9));
        }

        [Test]
        public void ALaunchFliesStoredSatellitesAndAFailureWritesThemOff()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            maker.OrderSatellites(design, 2, Start);
            var built = Months(maker.WorkFor(design, 2) + 0.1);
            maker.Advance(built);
            Assert.That(maker.StoredCount(design), Is.EqualTo(2));
            double value = maker.Finances.InventoryMillions;

            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles().Last();
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 300, new LaunchTarget("LEO", 550_000, 53), built);
            Assume.That(plan.CanReachOrbit, plan.Problem);
            Assert.Throws<InvalidOperationException>(() =>
                maker.RecordLaunch(plan, hired.Name, "Too many", hired.CostMillions, count: 3, design: design), "only two built");

            double cash = maker.FundsMillions;
            maker.RecordLaunch(plan, hired.Name, "Lost", hired.CostMillions, count: 1, design: design,
                outcome: LaunchOutcome.Failure(2, 0.7, "the second stage shut down early"));
            Assert.That(maker.FundsMillions, Is.EqualTo(cash - hired.CostMillions).Within(1e-9), "only the rocket is paid now");
            Assert.That(maker.StoredCount(design), Is.EqualTo(1));
            Assert.That(maker.Finances.InventoryMillions, Is.EqualTo(value / 2).Within(1e-9));
            Assert.That(maker.Satellites, Is.Empty);
            Assert.That(maker.Finances.CurrentQuarter.Total(LedgerCategory.Depreciation), Is.EqualTo(-value / 2).Within(1e-9),
                "the lost satellite is written off");

            maker.RecordLaunch(plan, hired.Name, "Made it", hired.CostMillions, count: 1, design: design);
            Assert.That(maker.StoredCount(design), Is.EqualTo(0));
            Assert.That(maker.Finances.InventoryMillions, Is.EqualTo(0).Within(1e-9));
            Assert.That(maker.Satellites.Single().DesignName, Is.EqualTo("Relay"));
            Assert.That(maker.Finances.AssetsBookValue, Is.GreaterThanOrEqualTo(value / 2 - 1e-9), "now on the books as a satellite");
            Assert.That(maker.SatellitesTiedTo(design), Is.EqualTo(0), "nothing left tied to the design");
        }

        [Test]
        public void ADesignWithSatellitesOnOrderCannotBeDeleted()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var design = Comsat();
            maker.AddSatelliteDesign(design);
            maker.OrderSatellites(design, 1, Start);
            maker.RemoveSatelliteDesign(design);
            Assert.That(maker.SatelliteDesigns, Does.Contain(design), "one is on order");
            maker.CancelOrder(maker.Orders.Single());
            maker.RemoveSatelliteDesign(design);
            Assert.That(maker.SatelliteDesigns, Does.Not.Contain(design));
        }

        [Test]
        public void OrdersAndStoredSatellitesAreSaved()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var market = Market(maker);
            var design = Comsat();
            var imager = new SatelliteDesign("Eye", PayloadKind.EarthImaging, 150);
            maker.AddSatelliteDesign(design);
            maker.AddSatelliteDesign(imager);
            maker.Research.Learn(Tech.Imaging);
            maker.OrderSatellites(design, 3, Start);
            var now = Months(Company.FirstUnitMonths(300) + 0.5);
            maker.Advance(now);
            market.Advance(now);
            market.BuySatellites(imager, 2, market.SatelliteQuotes(imager, 2).First(), now);
            Assume.That(maker.StoredCount(design), Is.EqualTo(1));

            var saved = new SaveData { Name = "Production", NowUtc = now, Company = maker, Market = market };
            string text = SaveGame.Write(saved);
            var loaded = SaveGame.Read(text, 7);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));
            var b = loaded.Company;
            Assert.That(b.Finances.InventoryMillions, Is.EqualTo(maker.Finances.InventoryMillions).Within(1e-9));
            Assert.That(b.Orders.Count, Is.EqualTo(2));
            Assert.That(b.Orders.Count(o => o.Bought), Is.EqualTo(1));
            Assert.That(b.StoredCount(b.SatelliteDesigns.First(d => d.Name == "Relay")), Is.EqualTo(1));

            var later = now.AddMonths(12);
            maker.Advance(later);
            b.Advance(later);
            Assert.That(b.StoredCount(b.SatelliteDesigns.First(d => d.Name == "Relay")), Is.EqualTo(3));
            Assert.That(b.StoredCount(b.SatelliteDesigns.First(d => d.Name == "Eye")), Is.EqualTo(2));
            Assert.That(b.FundsMillions, Is.EqualTo(maker.FundsMillions).Within(1e-6));
        }
    }
}
