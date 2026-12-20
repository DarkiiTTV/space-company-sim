using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Market;

namespace SpaceCompany.Tests
{
    /// <summary>The balance pass: real-company starts that can last, and programme lots a newcomer can win.</summary>
    public class BalanceTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static (Company company, ContractMarket market) Preset(string id)
        {
            var preset = CompanyPresets.Get(id);
            var company = new Company(preset.Name, preset.CreateFinances().Create(Start, seed: 11), CompanyFocus.LaunchProvider,
                preset.KnownTech, preset.Team) { Profile = preset.CreateProfile(), RealRocketsPricedIn = true };
            preset.SetUpCompany(company);
            return (company, new ContractMarket(company, Start, 5, RivalCatalog.Create(id), RivalCatalog.StartingReputation(id)));
        }

        [Test]
        public void FireflyRidesOutItsLossesWhileItsBusinessGrows()
        {
            var (company, market) = Preset("firefly");
            Assert.That(company.Finances.MonthlyBurn, Is.GreaterThan(0), "Firefly loses money today");
            double lowest = company.FundsMillions;
            for (int day = 5; day <= 365 * 4; day += 5)
            {
                var now = Start.AddDays(day);
                company.Advance(now);
                market.Advance(now);
                lowest = Math.Min(lowest, company.FundsMillions);
            }
            Assert.That(lowest, Is.GreaterThan(0), "it gets through the lean years without new money, if only just");
            Assert.That(company.Finances.MonthlyBurn, Is.LessThan(5), "and the losses have nearly closed");
        }

        [Test]
        public void TheRunwaySaysHowLongTheCashLasts()
        {
            var (firefly, _) = Preset("firefly");
            Assert.That(firefly.Finances.RunwayMonths, Is.InRange(6, 60));
            Assert.That(firefly.Finances.RunwayMonths, Is.EqualTo(firefly.FundsMillions / firefly.Finances.MonthlyBurn).Within(1e-9));
            var (isar, _) = Preset("isar");
            Assert.That(isar.FundsMillions, Is.EqualTo(420), "after its Series D");
            var (rocketlab, _) = Preset("rocketlab");
            Assert.That(rocketlab.Finances.RunwayMonths, Is.GreaterThan(60));
        }

        [Test]
        public void ANewcomerCanWinStationWorkWithoutGivingItAway()
        {
            var newcomer = new Company("Newcomer", 500);
            var market = new ContractMarket(newcomer, Start, 7, RivalCatalog.Create(null), RivalCatalog.StartingReputation(null));
            var cargo = market.Programmes.Single(p => p.Id == "iss").Lot("cargo-launches");
            double? estimate = market.LotWinningBidEstimate(cargo);
            Assert.That(estimate, Is.Not.Null);
            Assert.That(estimate.Value / cargo.GuideMillions, Is.InRange(0.65, 0.95), "before the balance pass it took about 55-60%");

            // A better name and expertise rank the same bid higher.
            var lot = cargo;
            Assert.That(ContractMarket.LotScore(80, lot, 90, 0), Is.LessThan(ContractMarket.LotScore(80, lot, 25, 0)));
            Assert.That(ContractMarket.LotScore(80, lot, 25, 1), Is.LessThan(ContractMarket.LotScore(80, lot, 25, 0)));

            // No rival does crew transport on day one: any fair bid would win.
            Assert.That(market.LotWinningBidEstimate(market.Programmes.Single(p => p.Id == "iss").Lot("crew")), Is.Null);
        }
    }
}
