using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class SatelliteContractTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company NewCompany(CompanyFocus focus, double cash = 100) =>
            new Company("Test Co", new FinancialStart { CashMillions = cash }.Create(Start), focus, team: ResearchTeam.None);

        private static ContractMarket EmptyMarket(Company player)
        {
            var market = new ContractMarket(player, Start, 3, new RivalCompany[0], 50);
            foreach (var c in market.Open.ToList()) market.WithdrawBid(c);
            return market;
        }

        [Test]
        public void TheBoardMixesLaunchesBuildsAndServices()
        {
            var random = new Random(11);
            var all = Enumerable.Range(1, 400).Select(i => ContractGenerator.Create(i, Start, random)).ToList();
            Assert.That(all.Count(c => c.Type == ContractType.Launch), Is.InRange(200, 290));
            Assert.That(all.Count(c => c.Type == ContractType.SatelliteBuild), Is.InRange(60, 120));
            Assert.That(all.Count(c => c.Type == ContractType.Service), Is.InRange(45, 100));
            foreach (var c in all.Where(c => c.Type == ContractType.SatelliteBuild))
            {
                Assert.That(c.SatelliteKind, Is.EqualTo(PayloadKind.Communications).Or.EqualTo(PayloadKind.EarthImaging));
                Assert.That(c.LaunchWindowMonths, Is.GreaterThan(c.BuildMonths), "there's time to build it");
                Assert.That(c.BudgetMillions, Is.GreaterThan(SatelliteEconomics.BuildCostMillions(c.SatelliteKind, c.PayloadKg)), "a margin over list cost");
            }
            foreach (var c in all.Where(c => c.Type == ContractType.Service))
            {
                Assert.That(c.ServiceMonths, Is.InRange(12, 36));
                Assert.That(c.BudgetMillions, Is.InRange(0.05, 0.7), "a monthly fee");
            }
        }

        [Test]
        public void AManufacturerBuildsAClientSatelliteAndIsPaidOnDelivery()
        {
            var maker = NewCompany(CompanyFocus.SatelliteManufacturer);
            var market = EmptyMarket(maker);
            var order = ClientContract.SatelliteBuild(900, "Terravue Imaging", "Netherlands", ClientKind.Company, "TV-1",
                "Communications satellite", PayloadKind.Communications, 300, 10, Start, Start.AddDays(20), 7, 10);
            market.AddOpen(order);

            var launcher = NewCompany(CompanyFocus.LaunchProvider);
            Assert.That(new ContractMarket(launcher, Start, 3, new RivalCompany[0], 50).CapabilityProblem(order), Does.Contain("satellite factory"));

            market.PlaceBid(order, 9);
            double cash = maker.FundsMillions;
            maker.Advance(Start.AddDays(21));
            market.Advance(Start.AddDays(21));
            Assert.That(order.WonByPlayer, Is.True);
            double buildCost = maker.SatelliteCostMillions(PayloadKind.Communications, 300);
            Assert.That(maker.FundsMillions, Is.EqualTo(cash + 9 * 0.2 - buildCost).Within(1e-6));
            Assert.That(order.BuildDoneUtc, Is.EqualTo(Start.AddDays(20).AddMonths(7)));

            cash = maker.FundsMillions;
            market.Advance(Start.AddDays(20).AddMonths(7).AddHours(1));
            Assert.That(order.Status, Is.EqualTo(ContractStatus.Completed));
            Assert.That(maker.FundsMillions, Is.EqualTo(cash + 9 * 0.8).Within(1e-6));
        }

        [Test]
        public void AnOperatorSellsAServiceFromItsOwnSatellite()
        {
            var op = NewCompany(CompanyFocus.SatelliteOperator, 200);
            var market = EmptyMarket(op);
            var job = ClientContract.Service(901, "Polaris Links", "Canada", ClientKind.Company, "Maritime broadband",
                PayloadKind.Communications, 12, 0.3, Start, Start.AddDays(20));
            var second = ClientContract.Service(902, "Orbitek", "India", ClientKind.Company, "Sensor data relay",
                PayloadKind.Communications, 12, 0.1, Start, Start.AddDays(25));
            market.AddOpen(job);
            market.AddOpen(second);
            Assert.That(market.BidProblem(job, 0.25), Does.Contain("satellite of your own"));

            // Launch a 300 kg communications satellite on a hired rocket: room for one client.
            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles()[1];
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 300, new LaunchTarget("LEO", 550_000, 53), Start.AddDays(1));
            op.RecordLaunch(plan, hired.Name, "Op-1", hired.CostMillions, PayloadKind.Communications);
            Assert.That(op.ServiceCapacity(PayloadKind.Communications, Start.AddDays(2)), Is.EqualTo(1));
            market.Advance(Start.AddDays(2));
            market.PlaceBid(job, 0.25);
            Assert.That(market.BidProblem(second, 0.1), Does.Contain("as many clients"));

            op.Advance(Start.AddDays(21));
            market.Advance(Start.AddDays(21));
            Assert.That(job.WonByPlayer, Is.True);
            var close = Start.AddDays(20);
            double before = op.Finances.Entries.Where(e => e.Note == "Maritime broadband for Polaris Links").Sum(e => e.AmountMillions);
            Assert.That(before, Is.EqualTo(0));
            op.Advance(close.AddMonths(12).AddDays(1));
            market.Advance(close.AddMonths(12).AddDays(1));
            double paid = op.Finances.Entries.Where(e => e.Note == "Maritime broadband for Polaris Links").Sum(e => e.AmountMillions);
            Assert.That(paid, Is.EqualTo(12 * 0.25).Within(1e-9));
            Assert.That(job.Status, Is.EqualTo(ContractStatus.Completed));
        }

        [Test]
        public void RivalsBuildAndServeToo()
        {
            var player = NewCompany(CompanyFocus.LaunchProvider);
            var market = new ContractMarket(player, Start, 5, RivalCatalog.Create(null), 25);
            market.Advance(Start.AddYears(2));
            var builds = market.Closed.Where(c => c.Type == ContractType.SatelliteBuild).ToList();
            var services = market.Closed.Where(c => c.Type == ContractType.Service).ToList();
            Assert.That(builds.Count(c => c.WinnerId != null), Is.GreaterThan(10));
            Assert.That(services.Count(c => c.WinnerId != null), Is.GreaterThan(5));
            Assert.That(market.Rivals.First(r => r.Id == "novaform").ContractsWon, Is.GreaterThan(0));
        }
    }
}
