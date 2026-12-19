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
    /// <summary>The big programmes: stations, the Lunar Gateway, Moon and Mars bases, with lots several companies can win.</summary>
    public class ProgrammeTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Maker(double cash = 1_000) =>
            new Company("Sat Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.SatelliteManufacturer, team: ResearchTeam.None);

        private static ContractMarket Market(Company player, IEnumerable<RivalCompany> rivals = null, int seed = 7) =>
            new ContractMarket(player, Start, seed, rivals ?? RivalCatalog.Create(null), RivalCatalog.StartingReputation(null));

        private static double Booked(CompanyFinances books, LedgerCategory category) =>
            books.CurrentQuarter.Total(category) + books.Reports.Sum(r => r.Total(category));

        private static void RunMonths(Company player, ContractMarket market, int months)
        {
            var from = market.NowUtc;
            for (int day = 1; day <= months * 31; day += 3)
            {
                var now = from.AddDays(day);
                player.Advance(now);
                market.Advance(now);
            }
        }

        private static ProgrammeLot Lot(ContractMarket market, string programme, string lot) =>
            market.Programmes.Single(p => p.Id == programme).Lot(lot);

        [Test]
        public void EveryProgrammeIsWellFormed()
        {
            foreach (var (id, _, _) in ProgrammeCatalog.Schedule)
            {
                var p = ProgrammeCatalog.Create(id, Start);
                Assert.That(p, Is.Not.Null, id);
                Assert.That(p.Lots.Count, Is.GreaterThanOrEqualTo(3), id);
                Assert.That(p.Lots.Select(l => l.Id).Distinct().Count(), Is.EqualTo(p.Lots.Count), id);
                foreach (var lot in p.Lots)
                {
                    foreach (var tech in lot.RequiredTech) Assert.That(TechTree.Exists(tech), $"{id}/{lot.Id} needs {tech}");
                    Assert.That(lot.GuideMillions, Is.GreaterThan(0));
                    Assert.That(lot.BidsCloseUtc, Is.EqualTo(Start.AddMonths(ProgrammeCatalog.BidMonths)));
                    if (lot.Kind == LotKind.Launches) Assert.That(lot.Flights, Is.GreaterThan(0), $"{id}/{lot.Id}");
                    else Assert.That(lot.RequiredTech.Count, Is.GreaterThan(0), $"{id}/{lot.Id}");
                }
            }
            // Every lot's technology can be researched: it is a real node and not a placeholder.
            Assert.That(ProgrammeCatalog.Schedule.SelectMany(s => ProgrammeCatalog.Create(s.id, Start).Lots).SelectMany(l => l.RequiredTech)
                .All(t => !TechTree.Get(t).IsFuture), Is.True);
        }

        [Test]
        public void TheStationProgrammeIsOpenOnDayOneAndTheRestAreScheduled()
        {
            var player = Maker();
            var market = Market(player);
            Assert.That(market.Programmes.Count, Is.EqualTo(1));
            var iss = market.Programmes[0];
            Assert.That(iss.Id, Is.EqualTo("iss"));
            Assert.That(iss.HasOpenLots, Is.True);
            var upcoming = market.UpcomingProgrammes.ToList();
            Assert.That(upcoming.Select(u => u.programme.Id), Does.Contain("gateway").And.Contain("moon-base").And.Contain("commercial-station"));
            Assert.That(upcoming.First(u => u.programme.Id == "gateway").announceUtc, Is.EqualTo(Start.AddMonths(12)));

            RunMonths(player, market, 13);
            Assert.That(market.Programmes.Any(p => p.Id == "gateway"), Is.True, "announced after a year");
            Assert.That(iss.HasOpenLots, Is.False, "the station's lots have been awarded");
            Assert.That(iss.Lots.Where(l => l.Kind == LotKind.Development).All(l => l.Awards.Count > 0), Is.True);
            Assert.That(iss.Lot("cargo-launches").Awards.Count, Is.EqualTo(2), "two companies fly cargo");
        }

        [Test]
        public void LaterProgrammesWaitForTheOnesBeforeThem()
        {
            var player = Maker();
            var market = Market(player);
            var mars = market.UpcomingProgrammes.Single(u => u.programme.Id == "mars-base");
            Assert.That(mars.waitsFor, Is.EqualTo("Artemis Moon base"));
            Assert.That(mars.announceUtc, Is.EqualTo(market.ProgrammeEpochUtc.AddMonths(96)));
            Assert.That(market.UpcomingProgrammes.Single(u => u.programme.Id == "debris").waitsFor, Is.Null);
            Assert.That(ProgrammeCatalog.After("rotating-station"), Is.EqualTo("mars-base"));
            var corvane = market.Rivals.Single(r => r.Id == "corvane");
            Assert.That(corvane.KnownTech, Does.Not.Contain(Tech.NuclearThermal));

            // Ten years on, and the Moon base is still asking for landers: the Mars base waits for them.
            var moon = ProgrammeCatalog.Create("moon-base", market.NowUtc.AddMonths(-60));
            foreach (var lot in moon.Lots) lot.Abandoned = true;
            var landers = moon.Lot("landers");
            landers.Abandoned = false;
            landers.BidsCloseUtc = market.NowUtc.AddMonths(3);
            market.RestoreProgrammes(market.ProgrammeEpochUtc.AddMonths(-120), new[] { moon });
            Assert.That(corvane.KnownTech, Does.Contain(Tech.NuclearThermal), "rivals have learnt what ten years bring");

            RunMonths(player, market, 1);
            Assert.That(market.Programmes.Any(p => p.Id == "mars-base"), Is.False);
            Assert.That(market.Programmes.Any(p => p.Id == "fuel-depot"), Is.True, "programmes that wait for nothing are announced");
            mars = market.UpcomingProgrammes.Single(u => u.programme.Id == "mars-base");
            Assert.That(mars.waitsFor, Is.EqualTo("Artemis Moon base"));
            Assert.That(mars.announceUtc, Is.GreaterThanOrEqualTo(landers.BidsCloseUtc));

            RunMonths(player, market, 4);
            Assert.That(landers.Awards.Count, Is.GreaterThan(0));
            var announced = market.Programmes.Single(p => p.Id == "mars-base");
            Assert.That(announced.AnnouncedUtc, Is.EqualTo(landers.Awards[0].StartUtc), "announced the month the landers were awarded");
            Assert.That(market.UpcomingProgrammes.Any(u => u.programme.Id == "mars-base"), Is.False);
            Assert.That(market.UpcomingProgrammes.Single(u => u.programme.Id == "rotating-station").waitsFor, Is.EqualTo("Mars base"));
        }

        [Test]
        public void BiddingNeedsTheTechnologyAndAFairPrice()
        {
            var player = Maker();
            var market = Market(player);
            var crew = Lot(market, "iss", "crew");
            Assert.That(market.LotBidProblem(crew, crew.GuideMillions), Does.Contain("Orbital crew capsule").And.Contain("Autonomous docking"));

            player.Research.Learn(Tech.CrewCapsule);
            player.Research.Learn(Tech.AutonomousDocking);
            Assert.That(market.LotBidProblem(crew, crew.GuideMillions), Is.Null);
            Assert.That(market.LotBidProblem(crew, crew.GuideMillions * 1.1), Does.Contain("budget"));
            Assert.That(market.LotBidProblem(crew, crew.GuideMillions * 0.3), Does.Contain("won't believe"));

            int before = market.PlayerCommitments;
            market.PlaceLotBid(crew, crew.GuideMillions * 0.8);
            Assert.That(market.PlayerCommitments, Is.EqualTo(before + 1), "a bid takes a contract slot");
            market.WithdrawLotBid(crew);
            Assert.That(crew.PlayerBidMillions, Is.Null);
        }

        [Test]
        public void DevelopmentWorkPaysEveryMonthAndTeaches()
        {
            var player = Maker();
            var market = Market(player);
            player.Research.Learn(Tech.CrewCapsule);
            player.Research.Learn(Tech.AutonomousDocking);
            var crew = Lot(market, "iss", "crew");
            double bid = Math.Round(crew.GuideMillions * 0.8, 1);
            market.PlaceLotBid(crew, bid);
            double reputation = market.PlayerReputation;
            ProgrammeLot won = null;
            market.PlayerWonLot += lot => won = lot;

            RunMonths(player, market, 5);
            Assert.That(won, Is.SameAs(crew), "only one rival can fly crews, and there are two places");
            var award = crew.PlayerAward;
            Assert.That(award.PriceMillions, Is.EqualTo(bid));
            Assert.That(market.PlayerReputation, Is.GreaterThan(reputation));
            Assert.That(market.PlayerCommitments, Is.EqualTo(1), "the work takes a contract slot");

            double revenue = Booked(player.Finances, LedgerCategory.ProgrammeRevenue);
            double work = Booked(player.Finances, LedgerCategory.ProgrammeWork);
            double docking = player.Research.ExperienceMonths(Tech.AutonomousDocking);
            int paidBefore = award.MonthsPaid;
            RunMonths(player, market, 6);
            int paid = award.MonthsPaid - paidBefore;
            Assert.That(paid, Is.GreaterThanOrEqualTo(5));
            Assert.That(Booked(player.Finances, LedgerCategory.ProgrammeRevenue) - revenue, Is.EqualTo(bid / 12 * paid).Within(1e-6));
            double costs = -(Booked(player.Finances, LedgerCategory.ProgrammeWork) - work);
            double full = crew.GuideMillions * ContractMarket.ProgrammeWorkCostShare / 12 * paid;
            Assert.That(costs, Is.LessThanOrEqualTo(full + 1e-9));
            Assert.That(costs, Is.GreaterThan(full * (1 - ContractMarket.ProgrammeExpertiseSaving)), "a little cheaper as the team learns");
            Assert.That(player.Research.ExperienceMonths(Tech.AutonomousDocking) - docking, Is.GreaterThan(paid * 1.5),
                "programme work counts twice: the month itself, and hands-on practice");

            ProgrammeLot finished = null;
            market.PlayerFinishedLot += lot => finished = lot;
            RunMonths(player, market, 30);
            Assert.That(award.Finished, Is.True);
            Assert.That(award.MonthsPaid, Is.EqualTo(crew.Years * 12));
            Assert.That(finished, Is.SameAs(crew));
            Assert.That(market.PlayerCommitments, Is.EqualTo(0), "the slot is free again");
        }

        [Test]
        public void ALaunchLotBecomesARunOfFlights()
        {
            var player = new Company("Rocket Co", new FinancialStart { CashMillions = 1_000 }.Create(Start), CompanyFocus.LaunchProvider, team: ResearchTeam.None);
            var market = Market(player);
            market.PlayerLiftKg = (alt, inc) => 20_000;
            var cargo = Lot(market, "iss", "cargo-launches");
            Assert.That(market.LotCapabilityProblem(cargo), Is.Null);
            double bid = Math.Round(cargo.GuideMillions * 0.55, 1);
            market.PlaceLotBid(cargo, bid);
            RunMonths(player, market, 5);
            var award = cargo.PlayerAward;
            Assert.That(award, Is.Not.Null, "a cheap bid wins one of the two places");
            var flights = market.PlayerActive.Where(c => c.SeriesId == award.SeriesId).OrderBy(c => c.LaunchByUtc).ToList();
            Assert.That(flights.Count, Is.EqualTo(cargo.Flights));
            Assert.That(flights.All(c => c.PriceMillions == bid && c.PayloadKg == cargo.PayloadKg && market.IsProgrammeFlight(c)), Is.True);
            Assert.That((flights[1].LaunchByUtc - flights[0].LaunchByUtc).TotalDays, Is.EqualTo(182).Within(4), "two flights a year");
            Assert.That(Booked(player.Finances, LedgerCategory.LaunchServices), Is.EqualTo(bid * cargo.Flights * ClientContract.AdvanceShare).Within(1e-6),
                "every flight's advance on signing");
            Assert.That(market.PlayerCommitments, Is.EqualTo(1), "the run counts once");
            Assert.That(market.LotOfFlight(flights[0]), Is.SameAs(cargo));

            market.CompletePlayerContract(flights[0], flights[0].LaunchByUtc.AddDays(-3));
            Assert.That(market.FlightsOf(award), Is.EqualTo((1, 0, cargo.Flights - 1)));
        }

        [Test]
        public void ALotNobodyCanDoIsAskedForAgainThenDropped()
        {
            var player = Maker();
            var market = Market(player, new List<RivalCompany>());
            var crew = Lot(market, "iss", "crew");
            RunMonths(player, market, 5);
            Assert.That(crew.IsOpen, Is.True);
            Assert.That(crew.Retries, Is.EqualTo(1));
            Assert.That(crew.BidsCloseUtc, Is.EqualTo(Start.AddMonths(5 + ProgrammeCatalog.RetryMonths)));
            RunMonths(player, market, 25);
            Assert.That(crew.Abandoned, Is.True);
            Assert.That(crew.IsOpen, Is.False);
        }

        [Test]
        public void ProgrammeStateSurvivesASaveAndLoad()
        {
            var player = Maker();
            var market = Market(player);
            player.Research.Learn(Tech.CrewCapsule);
            player.Research.Learn(Tech.AutonomousDocking);
            player.Research.Learn(Tech.StationModules);
            player.Research.Learn(Tech.DeepSpaceNavigation);
            market.PlaceLotBid(Lot(market, "iss", "crew"), 200);
            RunMonths(player, market, 14);
            market.PlaceLotBid(Lot(market, "gateway", "habitat"), 150.5);
            var data = new SaveData { Name = "x", SavedAtUtc = market.NowUtc, NowUtc = market.NowUtc, Company = player, Market = market };
            string json = SaveGame.Write(data);
            var loaded = SaveGame.Read(json, 1);
            Assert.That(SaveGame.Write(new SaveData { Name = "x", SavedAtUtc = market.NowUtc, NowUtc = market.NowUtc, Company = loaded.Company, Market = loaded.Market }),
                Is.EqualTo(json));
            var crew = Lot(loaded.Market, "iss", "crew");
            Assert.That(crew.PlayerAward, Is.Not.Null);
            Assert.That(crew.PlayerAward.MonthsPaid, Is.EqualTo(Lot(market, "iss", "crew").PlayerAward.MonthsPaid));
            Assert.That(Lot(loaded.Market, "gateway", "habitat").PlayerBidMillions, Is.EqualTo(150.5));
            Assert.That(loaded.Market.ProgrammeEpochUtc, Is.EqualTo(market.ProgrammeEpochUtc));

            // The work goes on paying after loading.
            int paid = crew.PlayerAward.MonthsPaid;
            RunMonths(loaded.Company, loaded.Market, 2);
            Assert.That(crew.PlayerAward.MonthsPaid, Is.GreaterThan(paid));
        }

        [Test]
        public void BuyingACompanyBringsItsProgrammeWork()
        {
            var player = Maker(cash: 100_000);
            var market = Market(player);
            RunMonths(player, market, 6);
            var holder = market.Programmes.SelectMany(p => p.Lots).Where(l => l.Kind == LotKind.Development).SelectMany(l => l.Awards)
                .Select(a => market.Rivals.FirstOrDefault(r => r.Id == a.CompanyId)).Where(r => r != null)
                .OrderBy(market.AcquisitionPrice).First();
            var awards = market.Programmes.SelectMany(p => p.Lots).SelectMany(l => l.Awards).Where(a => a.CompanyId == holder.Id).ToList();
            Assume.That(market.AcquireProblem(holder), Is.Null);
            market.Acquire(holder);
            Assert.That(awards.All(a => a.IsPlayer), Is.True);
            double revenue = Booked(player.Finances, LedgerCategory.ProgrammeRevenue);
            RunMonths(player, market, 2);
            Assert.That(Booked(player.Finances, LedgerCategory.ProgrammeRevenue), Is.GreaterThan(revenue), "the agency now pays the player");
        }
    }
}
