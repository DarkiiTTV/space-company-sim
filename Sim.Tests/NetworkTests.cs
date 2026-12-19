using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    /// <summary>The company's own connectivity network: coverage, customers, money, reputation and saving it.</summary>
    public class NetworkTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Operator(double cash = 500) =>
            new Company("Net Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.SatelliteOperator, team: ResearchTeam.None);

        private static ContractMarket QuietMarket(Company player)
        {
            var market = new ContractMarket(player, Start, 3, new RivalCompany[0], 50);
            foreach (var c in market.Open.ToList()) market.WithdrawBid(c);
            return market;
        }

        private static double Availability(Shell shell, string regionId, NetworkProduct product = NetworkProduct.Broadband) =>
            Coverage.InRegion(new[] { shell }, NetworkRegions.Get(regionId), product).Availability;

        [Test]
        public void OrbitsDecideWhereANetworkReaches()
        {
            Assert.That(Coverage.FootprintDeg(550, NetworkProduct.Broadband), Is.LessThan(Coverage.FootprintDeg(1_200, NetworkProduct.Broadband)));
            Assert.That(Coverage.FootprintDeg(1_200, NetworkProduct.Broadband), Is.LessThan(Coverage.FootprintDeg(8_000, NetworkProduct.Broadband)));

            // A big low shell at 53 degrees covers the mid-latitudes, but not the Arctic.
            var big = new Shell(550, 53, 400, 500);
            Assert.That(Availability(big, "europe"), Is.GreaterThan(0.8));
            Assert.That(Availability(big, "north-america"), Is.GreaterThan(0.8));
            Assert.That(Availability(big, "far-north"), Is.LessThan(0.5));

            // A polar shell reaches the far north.
            var polar = new Shell(550, 97, 200, 500);
            Assert.That(Availability(polar, "far-north"), Is.GreaterThan(Availability(big, "far-north")));

            // A few satellites cover little; more cover more.
            Assert.That(Availability(new Shell(550, 53, 12, 100), "europe"), Is.LessThan(Availability(new Shell(550, 53, 120, 100), "europe")));

            // IoT needs a satellite only now and then, so the same shell reaches more of it.
            var small = new Shell(1_200, 53, 40, 500);
            Assert.That(Availability(small, "europe", NetworkProduct.IoT), Is.GreaterThan(Availability(small, "europe")));

            // A low-inclination medium orbit serves the tropics and is slower than low orbit.
            var medium = new Shell(8_000, 5, 10, 1_500);
            Assert.That(Availability(medium, "southeast-asia"), Is.GreaterThan(Availability(medium, "far-north")));
            Assert.That(Coverage.LatencyFactor(8_000), Is.LessThan(Coverage.LatencyFactor(550)));
            Assert.That(Coverage.LatencyFactor(Coverage.GeostationaryAltitudeKm), Is.LessThan(Coverage.LatencyFactor(8_000)));
        }

        [Test]
        public void HeavierAndMoreSatellitesCarryMore()
        {
            Assert.That(Coverage.CapacityUnits(new Shell(550, 53, 20, 500)), Is.EqualTo(2 * Coverage.CapacityUnits(new Shell(550, 53, 10, 500))).Within(1e-6));
            Assert.That(Coverage.CapacityUnits(new Shell(550, 53, 10, 1_000)), Is.GreaterThan(Coverage.CapacityUnits(new Shell(550, 53, 10, 500))));
            // Higher satellites share their throughput over a wider patch.
            Assert.That(Coverage.CapacityUnits(new Shell(8_000, 53, 10, 500)), Is.LessThan(Coverage.CapacityUnits(new Shell(550, 53, 10, 500))));

            // A shell's capacity is spread over the regions it passes over.
            var shares = Coverage.CapacityByRegion(new Shell(550, 53, 100, 500), NetworkRegions.All);
            Assert.That(shares.Values.Sum(), Is.LessThanOrEqualTo(Coverage.CapacityUnits(new Shell(550, 53, 100, 500)) * 1.0001));
            Assert.That(shares["europe"], Is.GreaterThan(0));
        }

        [Test]
        public void OpeningARegionNeedsKnowHowControlAndTheLicence()
        {
            var launcher = new Company("Rockets Co", new FinancialStart { CashMillions = 500 }.Create(Start), CompanyFocus.LaunchProvider, team: ResearchTeam.None);
            Assert.That(QuietMarket(launcher).NetworkRegionProblem("europe"), Does.Contain("Communications"));

            var poor = Operator(cash: 1);
            Assert.That(QuietMarket(poor).NetworkRegionProblem("europe"), Does.Contain("licence"));

            var op = Operator();
            var market = QuietMarket(op);
            Assert.That(market.NetworkRegionProblem("europe"), Is.Null);
            double cash = op.FundsMillions;
            market.OpenNetworkRegion("europe");
            Assert.That(market.Network.Player.Offer("europe").Open, Is.True);
            Assert.That(op.FundsMillions, Is.EqualTo(cash - NetworkRegions.Get("europe").LicenceMillions).Within(1e-9));
            Assert.That(op.Finances.Entries.Any(e => e.Category == LedgerCategory.NetworkOperations), Is.True);
            Assert.That(market.NetworkRegionProblem("europe"), Is.Null, "already open");
        }

        [Test]
        public void ANetworkWinsCustomersEarnsMoneyAndBuildsReputation()
        {
            var op = Operator();
            op.RestoreSatellite(new OwnedSatellite("Net", PayloadKind.Communications, 500, Start, 80, 1_200, 53));
            var market = QuietMarket(op);
            market.OpenNetworkRegion("north-america");
            market.OpenNetworkRegion("europe");
            double reputation = market.PlayerReputation;

            var now = Start;
            for (int month = 1; month <= 12; month++)
            {
                now = Start.AddMonths(month);
                op.Advance(now);
                market.Advance(now);
            }

            var me = market.Network.Player;
            Assert.That(me.Subscribers, Is.GreaterThan(10_000));
            Assert.That(me.IotDevices, Is.GreaterThan(10_000));
            Assert.That(market.Network.LastMonth.RevenueMillions, Is.GreaterThan(market.Network.LastMonth.CostMillions));
            Assert.That(op.Finances.Entries.Where(e => e.Category == LedgerCategory.NetworkSubscriptions).Sum(e => e.AmountMillions), Is.GreaterThan(5));
            Assert.That(market.PlayerReputation, Is.GreaterThan(reputation), "a good network builds the company's name");
            Assert.That(market.Network.MilestonesReached, Does.Contain("10,000 customers"));
            Assert.That(me.Offer("africa").Subscribers, Is.EqualTo(0), "nothing is sold where the company has no licence");
        }

        [Test]
        public void CheaperPricesWinMoreCustomers()
        {
            var shells = new List<Shell> { new Shell(1_200, 53, 80, 500) };
            ConnectivityMarket Run(double priceShare)
            {
                var m = ConnectivityMarket.Create("Me", new[] { ("spacex", "SpaceX") }, Start);
                m.OpenRegion("europe", Start);
                m.SetPrice("europe", NetworkRegions.Get("europe").ReferencePriceUsd * priceShare);
                var setup = PlayerNetworkSetup.Default(shells);
                m.Recompute(setup, 50, id => 70);
                return m;
            }
            var cheap = Run(0.8);
            var dear = Run(1.3);
            Assert.That(cheap.Player.Offer("europe").Demand, Is.GreaterThan(dear.Player.Offer("europe").Demand));
            Assert.That(ConnectivityMarket.PriceStep(100, 1), Is.GreaterThan(100));
            Assert.That(ConnectivityMarket.PriceStep(100, -1), Is.LessThan(100));
        }

        [Test]
        public void RivalNetworksRunFromDayOne()
        {
            var player = Operator();
            var market = new ContractMarket(player, Start, 7, RivalCatalog.Create(null), 30);
            var spacex = market.Network.RivalNetwork("spacex");
            var skyweave = market.Network.RivalNetwork("skyweave");
            Assert.That(spacex, Is.Not.Null);
            Assert.That(skyweave, Is.Not.Null);
            Assert.That(spacex.Subscribers, Is.GreaterThan(5_000_000));
            Assert.That(skyweave.Shells.All(s => s.IsGeostationary), Is.True);
            Assert.That(skyweave.IotDevices, Is.GreaterThan(0));

            var now = Start.AddMonths(6);
            player.Advance(now);
            market.Advance(now);
            var rivalBooks = market.Rivals.First(r => r.Id == "spacex").Books;
            Assert.That(rivalBooks.Entries.Any(e => e.Category == LedgerCategory.NetworkSubscriptions && e.AmountMillions > 0), Is.True);
        }

        [Test]
        public void ServicesDontTakeContractSlotsAndBuildReputation()
        {
            var op = Operator(200);
            var market = QuietMarket(op);
            var job = ClientContract.Service(901, "Polaris Links", "Canada", ClientKind.Company, "Maritime broadband",
                PayloadKind.Communications, 12, 0.3, Start, Start.AddDays(20));
            market.AddOpen(job);

            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles()[1];
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 300, new LaunchTarget("LEO", 550_000, 53), Start.AddDays(1));
            op.RecordLaunch(plan, hired.Name, "Op-1", hired.CostMillions, PayloadKind.Communications);
            market.Advance(Start.AddDays(2));
            market.PlaceBid(job, 0.25);
            Assert.That(market.PlayerCommitments, Is.EqualTo(0), "a service bid takes no contract slot");

            op.Advance(Start.AddDays(21));
            market.Advance(Start.AddDays(21));
            Assert.That(job.WonByPlayer, Is.True);
            Assert.That(market.PlayerCommitments, Is.EqualTo(0));
            double reputation = market.PlayerReputation;
            var later = Start.AddDays(21).AddMonths(3);
            op.Advance(later);
            market.Advance(later);
            Assert.That(market.PlayerReputation, Is.EqualTo(reputation + 3 * ContractMarket.ReputationPerServiceMonth).Within(0.01));
        }

        [Test]
        public void MissionControlHandlesMoreContracts()
        {
            var op = Operator();
            Assert.That(op.Facilities.ContractSlots, Is.EqualTo(3));
        }

        [Test]
        public void SatellitesBuiltTogetherCostLessAndFlyAsOneShell()
        {
            var op = Operator(2_000);
            op.Research.Learn(Tech.MediumBus);
            double one = op.SatelliteCostMillions(PayloadKind.Communications, 300);
            double twenty = op.PayloadCostMillions(PayloadKind.Communications, 300 * 20, 20);
            Assert.That(twenty, Is.LessThan(20 * one));
            Assert.That(twenty, Is.GreaterThan(20 * one * 0.35 - 1e-9));
            Assert.That(SatelliteEconomics.BatchFactor(1), Is.EqualTo(1));
            Assert.That(SatelliteEconomics.BatchFactor(10_000), Is.EqualTo(0.35));

            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles().Last();
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 300 * 20, new LaunchTarget("LEO", 1_200_000, 53), Start.AddDays(1));
            Assume.That(plan.CanReachOrbit, plan.Problem);
            double cash = op.FundsMillions;
            op.RecordLaunch(plan, hired.Name, "Batch", hired.CostMillions, PayloadKind.Communications, count: 20);
            Assert.That(op.FundsMillions, Is.EqualTo(cash - hired.CostMillions - twenty).Within(1e-6));
            var batch = op.Satellites.Single();
            Assert.That(batch.Count, Is.EqualTo(20));
            Assert.That(batch.MassKg, Is.EqualTo(300).Within(1e-9));
            Assert.That(batch.AltitudeKm, Is.EqualTo(1_200).Within(1));
            Assert.That(batch.InclinationDeg, Is.EqualTo(53).Within(0.1));
            var shell = op.NetworkShells(Start.AddDays(2)).Single();
            Assert.That(shell.Count, Is.EqualTo(20));
            Assert.That(op.SatelliteCount(PayloadKind.Communications, Start.AddDays(2)), Is.EqualTo(20));
        }

        [Test]
        public void TheNetworkIsSavedAndLoaded()
        {
            var op = Operator();
            op.Profile = null;
            op.RestoreSatellite(new OwnedSatellite("Net", PayloadKind.Communications, 500, Start, 80, 1_200, 53));
            var market = new ContractMarket(op, Start, 7, RivalCatalog.Create(null), 40);
            market.OpenNetworkRegion("europe");
            market.SetNetworkPrice("europe", 70);
            market.SetIotPrice(2.5);
            var now = Start;
            for (int month = 1; month <= 4; month++)
            {
                now = Start.AddMonths(month);
                op.Advance(now);
                market.Advance(now);
            }

            var data = new SaveData { Name = "Network", SavedAtUtc = now, NowUtc = now, Company = op, Market = market };
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 3);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text), "nothing lost or changed");

            var a = market.Network;
            var b = loaded.Market.Network;
            Assert.That(b.Player.Offer("europe").Open, Is.True);
            Assert.That(b.Player.Offer("europe").PriceUsd, Is.EqualTo(a.Player.Offer("europe").PriceUsd));
            Assert.That(b.Player.Offer("europe").Subscribers, Is.EqualTo(a.Player.Offer("europe").Subscribers));
            Assert.That(b.Player.IotPriceUsd, Is.EqualTo(2.5));
            Assert.That(b.RivalNetwork("spacex").Subscribers, Is.EqualTo(a.RivalNetwork("spacex").Subscribers));
            var satellite = loaded.Company.Satellites.Single();
            Assert.That(satellite.Count, Is.EqualTo(80));
            Assert.That(satellite.AltitudeKm, Is.EqualTo(1_200));
            Assert.That(satellite.InclinationDeg, Is.EqualTo(53));

            // The loaded game carries on the same way.
            var next = now.AddMonths(1);
            op.Advance(next);
            market.Advance(next);
            loaded.Company.Advance(next);
            loaded.Market.Advance(next);
            Assert.That(loaded.Market.Network.Player.Subscribers, Is.EqualTo(market.Network.Player.Subscribers).Within(1e-6));
        }

        [Test]
        public void OldSavesStopFlatIncomeFromCommunicationsSatellites()
        {
            var op = Operator();
            op.RestoreSatellite(new OwnedSatellite("Old Comsat", PayloadKind.Communications, 300, Start, 1, 550, 53));
            op.Finances.AddExistingAsset(new CompanyAsset("Old Comsat", AssetKind.Satellite, Start, 20, 7, monthlyRevenueMillions: 0.4));
            var market = QuietMarket(op);
            string text = SaveGame.Write(new SaveData { Name = "Old", SavedAtUtc = Start, NowUtc = Start, Company = op, Market = market });
            Assert.That(text, Does.Contain($"\"format\": {SaveGame.FormatVersion}"));

            var current = SaveGame.Read(text, 1);
            Assert.That(current.Company.Finances.Assets.Single(x => x.Name == "Old Comsat").MonthlyRevenueMillions, Is.EqualTo(0.4));

            var old = SaveGame.Read(text.Replace($"\"format\": {SaveGame.FormatVersion}", "\"format\": 1"), 1);
            Assert.That(old.Company.Finances.Assets.Single(x => x.Name == "Old Comsat").MonthlyRevenueMillions, Is.EqualTo(0));
        }

        [Test]
        public void BuyingANetworkOperatorBringsItsCustomers()
        {
            var player = new Company("Player Co", new FinancialStart { CashMillions = 20_000 }.Create(Start), team: ResearchTeam.Small);
            var market = new ContractMarket(player, Start, 5, RivalCatalog.Create(null), 30);
            var now = Start.AddMonths(2);
            player.Advance(now);
            market.Advance(now);
            var skyweave = market.Network.RivalNetwork("skyweave");
            double customers = skyweave.Subscribers;
            double devices = skyweave.IotDevices;
            Assert.That(customers, Is.GreaterThan(0));

            market.Acquire(market.Rivals.First(r => r.Id == "skyweave"));
            Assert.That(market.Network.RivalNetwork("skyweave"), Is.Null);
            Assert.That(market.Network.Player.Subscribers, Is.EqualTo(customers).Within(1e-6));
            Assert.That(market.Network.Player.IotDevices, Is.EqualTo(devices).Within(1e-6));
            Assert.That(market.Network.Player.OpenRegions, Is.GreaterThan(3));
            Assert.That(player.SatelliteCount(PayloadKind.Communications, now), Is.EqualTo(6));
            Assert.That(player.NetworkShells(now).All(s => s.IsGeostationary), Is.True);
        }
    }
}
