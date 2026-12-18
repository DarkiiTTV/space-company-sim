using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class MarketTests
    {
        private static Company Player(double cash = 100) =>
            new Company("Player Co", new FinancialStart { CashMillions = cash }.Create(Company.DefaultStartUtc), team: Core.Research.ResearchTeam.None);

        private static ContractMarket Market(Company player, int seed = 7, string preset = null) =>
            new ContractMarket(player, Company.DefaultStartUtc, seed, RivalCatalog.Create(preset), RivalCatalog.StartingReputation(preset));

        [Test]
        public void GeneratedContractsAreSensible()
        {
            var random = new Random(1);
            for (int i = 0; i < 300; i++)
            {
                var c = ContractGenerator.CreateLaunch(i, Company.DefaultStartUtc, random);
                Assert.That(c.PayloadKg, Is.GreaterThan(0));
                Assert.That(c.BudgetMillions, Is.GreaterThan(0));
                Assert.That(c.BidsCloseUtc, Is.GreaterThan(c.PostedUtc));
                Assert.That(c.LaunchWindowMonths, Is.InRange(4, 18));
                Assert.That(c.AltitudeKm, Is.InRange(200, 2_000), "the launch planner's altitude range");
                Assert.That(LaunchSiteCatalog.All.Any(s => s.MinimumInclinationDeg <= c.InclinationDeg), c.OrbitDescription);
                Assert.That(c.ClientName, Is.Not.Empty);
                Assert.That(c.PayloadName, Is.Not.Empty);
            }
        }

        [Test]
        public void PricesRiseWithMassAndReputationHelps()
        {
            double last = 0;
            foreach (var kg in new[] { 10.0, 100, 500, 1_000, 3_000, 10_000, 40_000, 60_000 })
            {
                double price = ContractMarket.MarketPriceMillions(kg);
                Assert.That(price, Is.GreaterThan(last), kg.ToString());
                last = price;
            }
            Assert.That(ContractMarket.Score(10, 10, 90), Is.LessThan(ContractMarket.Score(10, 10, 30)));
            Assert.That(ContractMarket.Score(5, 10, 50, rideshare: true), Is.GreaterThan(ContractMarket.Score(8, 10, 50)));
        }

        [Test]
        public void RivalsLeaveOutThePlayersOwnCompany()
        {
            Assert.That(RivalCatalog.Create("rocketlab").Select(r => r.Id), Does.Not.Contain("rocketlab"));
            Assert.That(RivalCatalog.Create(null).Count, Is.EqualTo(RivalCatalog.Create("rocketlab").Count + 1));
        }

        [Test]
        public void WinningPaysAnAdvanceAndFlyingPaysTheRest()
        {
            var player = Player();
            var market = Market(player);
            var contract = market.Open.First(c => c.Type == ContractType.Launch);
            Assert.Throws<InvalidOperationException>(() => market.PlaceBid(contract, contract.BudgetMillions * 1.5));

            double bid = Math.Round(contract.BudgetMillions * 0.2, 2);
            market.PlaceBid(contract, bid);
            ClientContract won = null;
            market.PlayerWon += c => won = c;
            double cash = player.FundsMillions;
            market.Advance(contract.BidsCloseUtc);

            Assert.That(won, Is.SameAs(contract));
            Assert.That(contract.Status, Is.EqualTo(ContractStatus.Awarded));
            Assert.That(contract.PriceMillions, Is.EqualTo(bid));
            Assert.That(market.PlayerActive, Does.Contain(contract));
            Assert.That(player.FundsMillions, Is.EqualTo(cash + bid * ClientContract.AdvanceShare).Within(1e-9));
            Assert.That(contract.LaunchByUtc, Is.EqualTo(contract.BidsCloseUtc.AddMonths(contract.LaunchWindowMonths)));

            double reputation = market.PlayerReputation;
            market.CompletePlayerContract(contract, contract.BidsCloseUtc.AddDays(10));
            Assert.That(contract.Status, Is.EqualTo(ContractStatus.Completed));
            Assert.That(player.FundsMillions, Is.EqualTo(cash + bid).Within(1e-9));
            Assert.That(market.PlayerReputation, Is.GreaterThan(reputation));
            Assert.That(market.PlayerActive, Is.Empty);
        }

        [Test]
        public void MissingTheDeadlineCostsAPenaltyAndReputation()
        {
            var player = Player();
            var market = Market(player);
            var contract = market.Open.First(c => c.Type == ContractType.Launch);
            market.PlaceBid(contract, Math.Round(contract.BudgetMillions * 0.2, 2));
            ClientContract missed = null;
            market.PlayerMissedDeadline += c => missed = c;
            market.Advance(contract.BidsCloseUtc);
            double cash = player.FundsMillions;
            double reputation = market.PlayerReputation;

            market.Advance(contract.LaunchByUtc.AddDays(1));
            Assert.That(missed, Is.SameAs(contract));
            Assert.That(contract.Status, Is.EqualTo(ContractStatus.Failed));
            Assert.That(player.FundsMillions, Is.LessThanOrEqualTo(cash - contract.PenaltyMillions + 1e-9));
            Assert.That(market.PlayerReputation, Is.EqualTo(reputation - ContractMarket.ReputationForFailure).Within(1e-9));
        }

        [Test]
        public void TheMarketRunsOnItsOwn()
        {
            var market = Market(Player(), seed: 3, preset: "rocketlab");
            market.Advance(Company.DefaultStartUtc.AddYears(1));
            Assert.That(market.Closed.Count, Is.InRange(60, 140), "about 7.5 contracts a month");
            Assert.That(market.Closed.Count(c => c.WinnerId != null), Is.GreaterThan(15));
            Assert.That(market.Rivals.Sum(r => r.LaunchesTotal), Is.GreaterThan(50));
            Assert.That(market.Rivals.First(r => r.Id == "spacex").ContractsWon, Is.GreaterThan(0));
            foreach (var r in market.Rivals) Assert.That(r.Reputation, Is.InRange(5, 99));
            Assert.That(market.Open, Is.Not.Empty);
        }

        [Test]
        public void SameSeedSameMarket()
        {
            var a = Market(Player(), seed: 11);
            var b = Market(Player(), seed: 11);
            a.Advance(Company.DefaultStartUtc.AddMonths(8));
            b.Advance(Company.DefaultStartUtc.AddMonths(8));
            Assert.That(a.Closed.Select(c => c.WinnerName), Is.EqualTo(b.Closed.Select(c => c.WinnerName)));
        }

        [Test]
        public void ClientPayloadsCostOnlyTheRocket()
        {
            var player = Player();
            Assert.That(player.PayloadProblem(PayloadKind.Customer, 5_000), Is.Null);
            Assert.That(player.LaunchTotalMillions(10, PayloadKind.Customer, 5_000), Is.EqualTo(10));
            Assert.That(player.SatelliteIncomeMillions(PayloadKind.Customer, 5_000), Is.EqualTo(0));
        }
    }
}
