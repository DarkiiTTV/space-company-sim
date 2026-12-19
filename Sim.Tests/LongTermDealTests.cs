using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Save;

namespace SpaceCompany.Tests
{
    public class LongTermDealTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Launcher(double cash = 300)
        {
            var company = new Company("Deal Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.LaunchProvider,
                team: ResearchTeam.None);
            company.Research.Learn(Tech.Telemetry);
            return company;
        }

        private static List<SeriesOffer> OffersOverYears(double reputation, int years, int seed = 5)
        {
            var company = Launcher();
            var market = new ContractMarket(company, Start, seed, new RivalCompany[0], reputation) { PlayerLiftKg = (alt, inc) => 1_000 };
            var offers = new List<SeriesOffer>();
            market.OfferReceived += offers.Add;
            for (int m = 1; m <= years * 12; m++)
            {
                var t = Start.AddMonths(m).AddDays(1);
                company.Advance(t);
                market.Advance(t);
                foreach (var o in market.Offers.ToList()) market.DeclineOffer(o);
            }
            return offers;
        }

        [Test]
        public void OnlyWellKnownCompaniesGetLongTermOffers()
        {
            Assert.That(OffersOverYears(50, 3), Is.Empty, "no offers below a reputation of 60");

            var offers = OffersOverYears(90, 3);
            Assert.That(offers.Count, Is.InRange(4, 18), "a few a year at the top");
            foreach (var o in offers)
            {
                Assert.That(o.PayloadKg, Is.InRange(500, 900), "sized to what the rockets lift");
                Assert.That(o.Launches, Is.InRange(6, 12));
                Assert.That(o.PricePerLaunchMillions, Is.GreaterThanOrEqualTo(ContractMarket.MarketPriceMillions(o.PayloadKg) * 0.99),
                    "at least the going rate");
                Assert.That(o.ExpiresUtc, Is.GreaterThan(o.OfferedUtc.AddDays(29)));
            }
            Assert.That(offers.Count(o => o.Launches >= 10), Is.GreaterThan(0), "some ten-launch deals");
        }

        private static SeriesOffer Offer(DateTime now, int launches = 4, double price = 10) =>
            new SeriesOffer(9_000, "Aurora Broadband", "United States", ClientKind.Company, "Aurora Gen-2", "Broadband satellites (batch)",
                300, "Broadband shell", 550, 53, launches, 3, price, now, now.AddDays(40));

        private static ContractMarket MarketWith(Company company, SeriesOffer offer)
        {
            var market = new ContractMarket(company, Start, 3, new RivalCompany[0], 80);
            var restored = ContractMarket.Restore(company, 3, new RivalCompany[0], Start, 80, 0, 1, Start.AddDays(400), Start.AddMonths(1),
                market.Open, new ClientContract[0], new[] { offer });
            return restored;
        }

        [Test]
        public void AcceptingADealSignsOneLaunchPerFlightAndCountsAsOneContract()
        {
            var company = Launcher();
            var offer = Offer(Start);
            var market = MarketWith(company, offer);
            double cash = company.FundsMillions;

            var launches = market.AcceptOffer(offer);
            Assert.That(launches.Count, Is.EqualTo(4));
            Assert.That(market.Offers, Is.Empty);
            Assert.That(company.FundsMillions, Is.EqualTo(cash + 4 * 10 * ClientContract.AdvanceShare).Within(1e-9), "the advance on every launch");
            Assert.That(launches.Select(c => c.LaunchByUtc), Is.EqualTo(new[] { 3, 6, 9, 12 }.Select(m => Start.AddMonths(m))));
            Assert.That(launches.All(c => c.WonByPlayer && c.Status == ContractStatus.Awarded && c.SeriesCount == 4));
            Assert.That(market.PlayerCommitments, Is.EqualTo(1), "a deal takes one mission control slot");
            Assert.That(market.PlayerLaunchesDueNext.Single(), Is.SameAs(launches[0]));
            Assert.That(market.AcceptProblem(offer), Does.Contain("no longer open"));

            // Fly all four on time: each pays the rest of its price, and the whole run earns a bonus.
            double reputation = market.PlayerReputation;
            for (int i = 0; i < 4; i++)
            {
                var next = market.NextOfSeries(offer.Id);
                Assert.That(next, Is.SameAs(launches[i]));
                market.CompletePlayerContract(next, Start.AddMonths(3 * i + 1));
            }
            Assert.That(market.NextOfSeries(offer.Id), Is.Null);
            Assert.That(market.PlayerReputation, Is.EqualTo(Math.Min(99, reputation + 5 * ContractMarket.ReputationForSuccess)));
        }

        [Test]
        public void AMissedLaunchInADealCostsAPenalty()
        {
            var company = Launcher();
            var offer = Offer(Start, launches: 3, price: 20);
            var market = MarketWith(company, offer);
            var launches = market.AcceptOffer(offer);
            double cash = company.FundsMillions;

            company.Advance(Start.AddMonths(3).AddDays(1));
            market.Advance(Start.AddMonths(3).AddDays(1));
            Assert.That(launches[0].Status, Is.EqualTo(ContractStatus.Failed));
            Assert.That(launches[1].Status, Is.EqualTo(ContractStatus.Awarded), "the rest of the deal goes on");
            Assert.That(cash - company.FundsMillions, Is.GreaterThanOrEqualTo(20 * ClientContract.LatePenaltyShare - 1e-9));
        }

        [Test]
        public void OffersAndDealsAreSaved()
        {
            var company = Launcher();
            var offer = Offer(Start);
            var market = MarketWith(company, offer);
            market.AcceptOffer(offer);
            var waiting = Offer(Start.AddDays(10), launches: 8, price: 12);
            var withOffer = ContractMarket.Restore(company, 3, new RivalCompany[0], Start.AddDays(10), market.PlayerReputation,
                market.PlayerContractsWon, 1, Start.AddDays(400), Start.AddMonths(1), market.Open, market.Closed,
                new[] { new SeriesOffer(9_100, waiting.ClientName, waiting.ClientCountry, waiting.ClientKind, "Aurora Gen-3",
                    waiting.PayloadType, waiting.PayloadKg, waiting.OrbitName, waiting.AltitudeKm, waiting.InclinationDeg,
                    waiting.Launches, waiting.IntervalMonths, waiting.PricePerLaunchMillions, waiting.OfferedUtc, waiting.ExpiresUtc) });

            var data = new SaveData { Name = "Deals", NowUtc = Start.AddDays(10), Company = company, Market = withOffer };
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 1);
            // (Loading brings back the catalog's rivals, so compare a second round trip.)
            string again = SaveGame.Write(loaded);
            Assert.That(SaveGame.Write(SaveGame.Read(again, 2)), Is.EqualTo(again));
            Assert.That(loaded.Market.Offers.Single().ProgramName, Is.EqualTo("Aurora Gen-3"));
            Assert.That(loaded.Market.NextOfSeries(9_000).SeriesIndex, Is.EqualTo(1));
            Assert.That(loaded.Market.PlayerCommitments, Is.EqualTo(1));
        }
    }
}
