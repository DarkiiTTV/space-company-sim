using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;

namespace SpaceCompany.Tests
{
    /// <summary>Money moving between companies: orders, hired launches and engines.</summary>
    public class SupplyChainTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Player(double cash = 100, CompanyFocus focus = CompanyFocus.LaunchProvider) =>
            new Company("Player Co", new FinancialStart { CashMillions = cash }.Create(Start), focus, team: ResearchTeam.None);

        private static ContractMarket Market(Company player, int seed = 7) =>
            new ContractMarket(player, Start, seed, RivalCatalog.Create(null), RivalCatalog.StartingReputation(null));

        private static RivalCompany Rival(ContractMarket market, string id) => market.Rivals.First(r => r.Id == id);

        private static double Booked(RivalCompany rival, LedgerCategory category) =>
            rival.Books.CurrentQuarter.Total(category) + rival.Books.Reports.Sum(r => r.Total(category));

        private static void Run(Company player, ContractMarket market, DateTime from, int days, Func<bool> until = null)
        {
            for (int day = 1; day <= days; day++)
            {
                var now = from.AddDays(day);
                player.Advance(now);
                market.Advance(now);
                if (until != null && until()) return;
            }
        }

        [Test]
        public void AHiredLaunchPaysTheCompanyThatFliesIt()
        {
            var player = Player();
            var market = Market(player);
            var kestrel = Rival(market, "kestrel");
            var corvane = Rival(market, "corvane");
            var hired = LaunchMarket.Vehicles()[0];
            Assert.That(hired.Provider, Is.EqualTo(kestrel.Name));
            double launches = Booked(kestrel, LedgerCategory.LaunchServices);
            double engines = Booked(corvane, LedgerCategory.EngineSales);

            market.RecordPlayerFlight(hired, true, Start.AddDays(3));

            Assert.That(Booked(kestrel, LedgerCategory.LaunchServices) - launches, Is.EqualTo(8.5).Within(1e-9), "Kestrel is paid the launch price");
            Assert.That(kestrel.SalesToCompaniesMillions, Is.EqualTo(8.5).Within(1e-9));
            Assert.That(kestrel.LaunchesTotal, Is.EqualTo(1));
            // Kestrel flies Corvane engines: nine on the first stage and one on the second.
            double bill = 9 * 0.25 + 0.35;
            Assert.That(Booked(corvane, LedgerCategory.EngineSales) - engines, Is.EqualTo(bill).Within(1e-9), "and pays Corvane for the engines");
            Assert.That(kestrel.SpentWithSuppliersMillions, Is.EqualTo(bill).Within(1e-9));
        }

        [Test]
        public void BoughtEnginesCostListPriceAndPayTheirMaker()
        {
            var player = Player(100_000);
            var market = Market(player);
            var corvane = Rival(market, "corvane");
            Assert.That(player.AvailableEngines.Any(e => e.Id == "kite"), Is.True, "any company can buy Corvane engines");

            var rocket = new RocketBlueprint("Kite rocket", new[] { new StageBlueprint("kite", 9, 30), new StageBlueprint("kite-v", 1, 5) })
            {
                Tech = player.RocketTech,
            };
            double engineList = 9 * 0.55 + 0.7;
            Assert.That(rocket.Stages.Sum(s => s.Engine.CostMillions * s.EngineCount * rocket.Tech.EngineCostShare(s.Engine)),
                Is.EqualTo(engineList).Within(1e-9), "no company discount on bought engines");

            double before = Booked(corvane, LedgerCategory.EngineSales);
            market.RecordPlayerFlight(rocket, true, Start.AddDays(2));
            Assert.That(Booked(corvane, LedgerCategory.EngineSales) - before, Is.EqualTo(engineList).Within(1e-9));
            Assert.That(market.PlayerEnginePurchasesMillions, Is.EqualTo(engineList).Within(1e-9));

            // Buy Corvane: its engines are built in-house at cost, and launch companies now pay the player for theirs.
            market.Acquire(corvane);
            Assert.That(player.MakesEnginesOf(EngineCatalog.CorvaneId), Is.True);
            rocket.Tech = player.RocketTech;
            Assert.That(rocket.Tech.EngineCostShare(EngineCatalog.Get("kite")),
                Is.EqualTo(EngineCatalog.InHouseShare * player.RocketTech.EngineCostMultiplier).Within(1e-9));
            market.RecordPlayerFlight(rocket, true, Start.AddDays(4));
            Assert.That(market.PlayerEnginePurchasesMillions, Is.EqualTo(engineList).Within(1e-9), "no one to pay for your own engines");

            double sales = player.Finances.CurrentQuarter.Total(LedgerCategory.EngineSales);
            market.RecordPlayerFlight(LaunchMarket.Vehicles()[1], true, Start.AddDays(5)); // Meridian flies Corvane engines too
            Assert.That(player.Finances.CurrentQuarter.Total(LedgerCategory.EngineSales) - sales, Is.EqualTo(9 * 1.2 + 1.6).Within(1e-9));
            Assert.That(market.PlayerEngineSalesMillions, Is.EqualTo(9 * 1.2 + 1.6).Within(1e-9));
        }

        [Test]
        public void EngineMakersBooksAreNotCountedTwice()
        {
            // Day-one books of Corvane already include the engines Kestrel and Meridian buy; that part moves to per-flight sales.
            var fresh = RivalCatalog.Create(null).First(r => r.Id == "corvane");
            fresh.OpenBooks(Start, 1);
            double startRevenue = fresh.Books.Recurring.Where(r => r.Category == LedgerCategory.ExistingBusinessRevenue).Sum(r => r.MonthlyMillions);
            var market = Market(Player());
            var corvane = Rival(market, "corvane");
            double revenue = corvane.Books.Recurring.Where(r => r.Category == LedgerCategory.ExistingBusinessRevenue).Sum(r => r.MonthlyMillions);
            Assert.That(revenue, Is.LessThan(startRevenue * 0.8));
            Assert.That(revenue, Is.GreaterThan(startRevenue * 0.4));
        }

        [Test]
        public void AnOperatorOrdersSatellitesThenALaunchAndItsFleetGrows()
        {
            var player = Player();
            var market = Market(player, seed: 21);
            // Builds and launches always work here, so the test doesn't hang on the market's luck.
            foreach (var r in market.Rivals) r.Reliability = 1;
            var brightwater = Rival(market, "brightwater");
            int fleet = brightwater.Fleet.Sum(f => f.Count);
            double cash = brightwater.Books.Cash;

            var order = market.PlaceOrder(brightwater, Start);
            Assert.That(order, Is.Not.Null, "it has the cash");
            Assert.That(order.ClientId, Is.EqualTo("brightwater"));
            Assert.That(order.Type, Is.EqualTo(ContractType.SatelliteBuild));
            Assert.That(order.Count, Is.InRange(2, 4));
            Assert.That(order.InclinationDeg, Is.GreaterThan(95), "sun-synchronous");
            Assert.That(market.InterestedRivals(order).Any(r => r.BuildsSatellites), Is.True, "satellite makers want the work");
            Assert.That(market.HasOrderInProgress("brightwater"), Is.True);

            ClientContract launch = null;
            Run(player, market, Start, 3 * 365, () =>
            {
                launch ??= market.Open.Concat(market.Closed).FirstOrDefault(c => c.ClientId == "brightwater" && c.Type == ContractType.Launch);
                return launch != null && launch.Status == ContractStatus.Completed;
            });

            Assert.That(order.Status, Is.EqualTo(ContractStatus.Completed), "a satellite maker built them");
            Assert.That(launch, Is.Not.Null, "then it booked a launch");
            Assert.That(launch.Status, Is.EqualTo(ContractStatus.Completed));
            Assert.That(launch.Count, Is.EqualTo(order.Count));
            Assert.That(launch.PayloadKg, Is.EqualTo(order.PayloadKg * order.Count).Within(1e-9));
            Assert.That(launch.CargoValueMillions, Is.EqualTo(order.PriceMillions).Within(1e-9));

            var builder = market.Rivals.First(r => r.Id == order.WinnerId);
            Assert.That(builder.SalesToCompaniesMillions, Is.GreaterThanOrEqualTo(order.PriceMillions - 1e-9), "the builder was paid by Brightwater");
            Assert.That(brightwater.SpentWithSuppliersMillions, Is.GreaterThanOrEqualTo(order.PriceMillions + launch.PriceMillions - 1e-9));
            Assert.That(brightwater.Fleet.Sum(f => f.Count), Is.GreaterThanOrEqualTo(fleet + order.Count), "the new satellites joined its fleet");
            var asset = brightwater.Books.Assets.FirstOrDefault(a => a.Name.StartsWith(order.PayloadName));
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.CostMillions, Is.EqualTo(order.PriceMillions + launch.PriceMillions).Within(1e-6));
            Assert.That(asset.MonthlyRevenueMillions, Is.EqualTo(0.3 * order.Count).Within(1e-9), "they sell imagery");
            Assert.That(market.TradeLines(brightwater).Any(l => l.StartsWith("Buys earth imaging satellites")), Is.True);
            Assert.That(cash, Is.GreaterThan(0));
        }

        [Test]
        public void SkyweaveBuildsALowOrbitNetworkBatchByBatch()
        {
            var player = Player();
            var market = Market(player, seed: 4);
            var skyweave = Rival(market, "skyweave");
            Assert.That(market.PlannedSatellitesInOrbit(skyweave), Is.EqualTo(0), "it starts with geostationary satellites only");

            var order = market.PlaceOrder(skyweave, Start);
            Assert.That(order, Is.Not.Null);
            Assert.That(order.Count, Is.InRange(8, 16));
            // A launch can fail now and then; it orders again, so within a few years a batch is up.
            Run(player, market, Start, 6 * 365, () => market.PlannedSatellitesInOrbit(skyweave) >= 8);

            var network = market.Network.RivalNetwork("skyweave");
            var low = network.Shells.Where(s => !s.IsGeostationary).ToList();
            Assert.That(low.Sum(s => s.Count), Is.GreaterThanOrEqualTo(8), "a batch joined its network");
            var launch = market.Closed.First(c => c.ClientId == "skyweave" && c.Type == ContractType.Launch && c.Status == ContractStatus.Completed);
            Assert.That(launch.BidCount, Is.GreaterThan(0));
            Assert.That(low.All(s => Math.Abs(s.AltitudeKm - 550) < 1 && Math.Abs(s.InclinationDeg - 53) < 0.1), Is.True);
            Assert.That(low.Count, Is.EqualTo(1), "later batches join the same shell");
        }

        [Test]
        public void ThePlayerBuildsAnOrderAndTheClientPaysFromItsOwnCash()
        {
            var maker = Player(200, CompanyFocus.SatelliteManufacturer);
            maker.Research.Learn(Tech.Imaging);
            var brightwater = RivalCatalog.Create(null).First(r => r.Id == "brightwater");
            var market = new ContractMarket(maker, Start, 3, new[] { brightwater }, 50);
            foreach (var c in market.Open.ToList()) market.WithdrawBid(c);

            var order = market.PlaceOrder(brightwater, Start);
            Assert.That(market.CapabilityProblem(order), Is.Null);
            double price = Math.Round(order.BudgetMillions * 0.9, 1);
            market.PlaceBid(order, price);
            Run(maker, market, Start, (int)(order.BidsCloseUtc - Start).TotalDays + 1);

            Assert.That(order.WonByPlayer, Is.True);
            double buildCost = maker.SatelliteBatchCostMillions(order.SatelliteKind, order.PayloadKg, order.Count);
            Assert.That(market.PlayerBuildCostMillions(order), Is.EqualTo(buildCost).Within(1e-9));
            Assert.That(buildCost, Is.LessThan(maker.SatelliteCostMillions(order.SatelliteKind, order.PayloadKg) * order.Count), "a batch is cheaper each");
            Assert.That(maker.Finances.Entries.Any(e => e.Category == LedgerCategory.ContractRevenue && Math.Abs(e.AmountMillions - price * 0.2) < 1e-6), Is.True);
            Assert.That(maker.Finances.Entries.Any(e => e.Category == LedgerCategory.SatelliteBuilds && Math.Abs(e.AmountMillions + buildCost) < 1e-6), Is.True);
            Assert.That(brightwater.Books.Entries.Any(e => e.Category == LedgerCategory.CapitalSpending &&
                                                           Math.Abs(e.AmountMillions + price * 0.2) < 1e-6), Is.True, "Brightwater paid the advance");

            Run(maker, market, order.BidsCloseUtc, order.BuildMonths * 31 + 5, () => order.Status == ContractStatus.Completed);
            Assert.That(order.Status, Is.EqualTo(ContractStatus.Completed));
            var launch = market.Open.FirstOrDefault(c => c.ClientId == "brightwater" && c.Type == ContractType.Launch);
            Assert.That(launch, Is.Not.Null, "it now looks for a launch");
            Assert.That(launch.CargoValueMillions, Is.EqualTo(price).Within(1e-9));
            Assert.That(brightwater.SpentWithSuppliersMillions, Is.EqualTo(price).Within(1e-6), "it paid the whole price");
        }

        [Test]
        public void ALaunchNobodyWillFlyIsPostedAgainWithMoreMoneyThenGivenUp()
        {
            var maker = Player(200, CompanyFocus.SatelliteManufacturer);
            maker.Research.Learn(Tech.Imaging);
            var brightwater = RivalCatalog.Create(null).First(r => r.Id == "brightwater");
            var market = new ContractMarket(maker, Start, 3, new[] { brightwater }, 50);
            foreach (var c in market.Open.ToList()) market.WithdrawBid(c);
            var order = market.PlaceOrder(brightwater, Start);
            brightwater.OrderPlan.OrdersPerYear = 0; // just this one order
            market.PlaceBid(order, order.BudgetMillions);
            Run(maker, market, Start, 30 * 14, () => market.Closed.Count(c => c.ClientId == "brightwater" && c.Type == ContractType.Launch) >= 3);

            var launches = market.Closed.Where(c => c.ClientId == "brightwater" && c.Type == ContractType.Launch).OrderBy(c => c.Id).ToList();
            Assert.That(launches.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(launches.All(c => c.Status == ContractStatus.Expired), Is.True, "no launch company in this market");
            Assert.That(launches[1].BudgetMillions, Is.GreaterThan(launches[0].BudgetMillions), "each time with more money");
            bool WroteOff() => brightwater.Books.Entries.Any(e => e.Category == LedgerCategory.Depreciation && e.Note.Contains("no launch found"));
            Run(maker, market, maker.Finances.NowUtc, 365, WroteOff);
            Assert.That(WroteOff(), Is.True, "in the end it writes the satellites off");
            Assert.That(market.HasOrderInProgress("brightwater"), Is.False);
        }

        [Test]
        public void BuyingAClientTakesOverItsOrders()
        {
            var player = Player(50_000);
            var market = Market(player, seed: 9);
            var brightwater = Rival(market, "brightwater");
            var order = market.PlaceOrder(brightwater, Start);
            Run(player, market, Start, (int)(order.BidsCloseUtc - Start).TotalDays + 1);
            Assert.That(order.Status, Is.EqualTo(ContractStatus.Awarded));

            market.Acquire(brightwater);
            Assert.That(order.ClientId, Is.EqualTo(ContractMarket.PlayerId), "the order is the player's now");
            int satellites = player.Satellites.Sum(s => s.Count);
            Run(player, market, player.Finances.NowUtc, 3 * 365, () => player.Satellites.Sum(s => s.Count) >= satellites + order.Count);
            Assert.That(player.Satellites.Sum(s => s.Count), Is.GreaterThanOrEqualTo(satellites + order.Count), "its satellites reach the player's fleet");
        }

        [Test]
        public void OrdersAndFleetsSurviveASave()
        {
            var player = Player(500);
            var market = Market(player, seed: 21);
            var brightwater = Rival(market, "brightwater");
            var order = market.PlaceOrder(brightwater, Start);
            brightwater.Fleet.Add(new RivalSatellites("Brightwater Gen-2 batch 0", PayloadKind.EarthImaging, 200, 3));
            Run(player, market, Start, 60);

            var data = new SaveData { Name = "Orders", SavedAtUtc = Start, NowUtc = Start.AddDays(60), Company = player, Market = market };
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 5);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));
            var again = loaded.Market.Open.Concat(loaded.Market.Closed).First(c => c.Id == order.Id);
            Assert.That(again.ClientId, Is.EqualTo("brightwater"));
            Assert.That(again.Count, Is.EqualTo(order.Count));
            var rival = loaded.Market.Rivals.First(r => r.Id == "brightwater");
            Assert.That(rival.Fleet.Sum(f => f.Count), Is.EqualTo(brightwater.Fleet.Sum(f => f.Count)));
            Assert.That(rival.OrdersPlaced, Is.EqualTo(brightwater.OrdersPlaced));
        }

        [Test]
        public void NetworkCostsCountAgainstEarnings()
        {
            var books = new FinancialStart { CashMillions = 100 }.Create(Start);
            books.Earn(LedgerCategory.NetworkSubscriptions, 10);
            books.Spend(LedgerCategory.NetworkOperations, 4);
            var q = books.CurrentQuarter;
            Assert.That(q.OperatingCosts, Is.EqualTo(4).Within(1e-9));
            Assert.That(q.NetIncome, Is.EqualTo(6).Within(1e-9));
            Assert.That(q.OperatingCashFlow, Is.EqualTo(6).Within(1e-9));
        }
    }
}
