using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;

namespace SpaceCompany.Tests
{
    /// <summary>Other companies' books, market values and P/E, and buying companies.</summary>
    public class CompaniesTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Player(double cash) =>
            new Company("Player Co", new FinancialStart { CashMillions = cash }.Create(Start), team: ResearchTeam.Small);

        private static ContractMarket Market(Company player, int seed = 7) =>
            new ContractMarket(player, Start, seed, RivalCatalog.Create(null), 30);

        /// <summary>An established company with a year of history: revenue 50 a month, costs 30, R&D 5.</summary>
        private static CompanyFinances Established(double growthPerQuarter = 1.05)
        {
            var start = new FinancialStart
            {
                CashMillions = 200, MarketPremiumMillions = 500, IsPublic = true,
                HistoryQuarters = 4, HistoryGrowthPerQuarter = growthPerQuarter,
            };
            start.Recurring.Add(new RecurringItem("Sales", LedgerCategory.ExistingBusinessRevenue, 50));
            start.Recurring.Add(new RecurringItem("Running costs", LedgerCategory.ExistingBusinessCosts, 30));
            start.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 5));
            return start.Create(Start);
        }

        private static RecurringItem Programmes(CompanyFinances books) =>
            books.Recurring.First(r => r.Name == CompanyFinances.ResearchProgrammesName);

        [Test]
        public void EveryCompanyHasBooksFromDayOne()
        {
            var market = Market(Player(100));
            Assert.That(market.Rivals.Count, Is.GreaterThanOrEqualTo(15));
            foreach (var r in market.Rivals)
            {
                Assert.That(r.Books, Is.Not.Null, r.Name);
                Assert.That(r.Books.Reports.Count, Is.EqualTo(4), r.Name + " has a year of history");
                Assert.That(r.MarketCapMillions, Is.GreaterThan(100), r.Name);
                Assert.That(r.Books.AnnualRevenue, Is.GreaterThan(0), r.Name);
                Assert.That(r.Books.Sentiment, Is.EqualTo(1).Within(1e-9), r.Name + " starts valued as estimated");
                Assert.That(r.Kind, Is.Not.Empty);
                Assert.That(r.About, Is.Not.Empty);
            }
            Assert.That(market.Rivals.Count(r => r.Books.PriceEarnings != null), Is.GreaterThanOrEqualTo(5), "several companies make money");
            Assert.That(market.Rivals.Count(r => r.Books.PriceEarnings == null), Is.GreaterThanOrEqualTo(3), "and several don't yet");
            var spacex = market.Rivals.First(r => r.Id == "spacex");
            Assert.That(spacex.MarketCapMillions, Is.EqualTo(market.Rivals.Max(r => r.MarketCapMillions)));
        }

        [Test]
        public void CompaniesRunTheirBooksAsTimeGoesBy()
        {
            var player = Player(100);
            var market = Market(player);
            var later = Start.AddYears(3);
            player.Advance(later);
            market.Advance(later);
            foreach (var r in market.Rivals)
            {
                Assert.That(r.Books.Reports.Count(q => !q.IsEstimate), Is.GreaterThanOrEqualTo(11), r.Name + " closed its quarters");
                Assert.That(r.Books.Cash, Is.GreaterThan(-1), r.Name + " raises money before it runs out");
                Assert.That(r.MarketCapMillions, Is.GreaterThan(0), r.Name);
            }
            var launchers = market.Rivals.Where(r => r.Launches && r.ContractsWon > 0).ToList();
            Assert.That(launchers, Is.Not.Empty);
            Assert.That(launchers.Any(r => r.Books.Reports.Any(q => !q.IsEstimate && q.Total(LedgerCategory.LaunchServices) > 0)), Is.True,
                "contract launches show up in the books");
            Assert.That(market.Rivals.Select(r => r.Books.Sentiment).Distinct().Count(), Is.GreaterThan(5), "investors' moods differ");
        }

        [Test]
        public void MoreResearchLiftsTheValueAndACutDropsItAtOnce()
        {
            var books = Established();
            double before = books.Valuation;
            Assert.That(books.ResearchTrendFactor, Is.EqualTo(1).Within(1e-9), "day one: spending as in the past year");

            books.SetRecurringAmount(Programmes(books), 6);
            Assert.That(books.Valuation, Is.GreaterThan(before), "raising R&D lifts the value straight away");

            books.SetRecurringAmount(Programmes(books), 1);
            Assert.That(books.Valuation, Is.LessThan(before * 0.9), "a deep cut drops it straight away");
            Assert.That(books.PriceEarnings, Is.Not.Null);
        }

        [Test]
        public void FastGrowersAreWorthMoreForTheirEarnings()
        {
            var steady = Established();
            var grower = Established();
            // The grower spends a lot on R&D and its business keeps growing fast.
            grower.SetRecurringAmount(Programmes(grower), 20);
            grower.BusinessGrowth = 0.4;
            var later = Start.AddYears(2);
            steady.Advance(later);
            grower.Advance(later);
            Assert.That(grower.RevenueGrowth, Is.GreaterThan(steady.RevenueGrowth));
            Assert.That(grower.ResearchShare, Is.GreaterThan(steady.ResearchShare));
            Assert.That(grower.Sentiment, Is.GreaterThan(steady.Sentiment));
            Assert.That(grower.AnnualRevenue, Is.GreaterThan(steady.AnnualRevenue));
        }

        [Test]
        public void WithoutResearchTheBusinessSlowsDown()
        {
            var books = Established(growthPerQuarter: 1.1);
            double growth = books.BusinessGrowth;
            books.SetRecurringAmount(Programmes(books), 0);
            books.Advance(Start.AddYears(3));
            Assert.That(books.BusinessGrowth, Is.LessThan(growth));
            Assert.That(books.BusinessGrowth, Is.LessThan(0.02), "no R&D: the business stalls");
            Assert.That(books.Sentiment, Is.LessThan(1));
        }

        [Test]
        public void LossMakersHaveNoPriceEarnings()
        {
            var books = new FinancialStart { CashMillions = 50 }.Create(Start);
            books.AddRecurring(new RecurringItem("Staff", LedgerCategory.StaffAndFacilities, 2));
            books.Advance(Start.AddMonths(4));
            Assert.That(books.AnnualNetIncome, Is.LessThan(0));
            Assert.That(books.PriceEarnings, Is.Null);
        }

        [Test]
        public void TheResearchBudgetAddsScienceAndCountsAsResearch()
        {
            var company = Player(500);
            company.SetResearchTeam(ResearchTeam.None);
            company.SetResearchBudget(6);
            double science = company.Research.Science;
            company.Advance(Start.AddMonths(2));
            Assert.That(company.Research.Science - science, Is.EqualTo(2 * ResearchTeamInfo.ScienceFromBudget(6)).Within(1e-9));
            Assert.That(company.Finances.CurrentQuarter.Total(LedgerCategory.Research), Is.EqualTo(-12).Within(1e-9));
            Assert.That(ResearchTeamInfo.ScienceFromBudget(12), Is.LessThan(2 * ResearchTeamInfo.ScienceFromBudget(6)), "diminishing returns");
        }

        [Test]
        public void RealCompaniesStartWithTheirOwnResearchBudget()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var company = new Company(preset.Name, preset.CreateFinances().Create(Start), CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team);
            Assert.That(company.ResearchBudgetMillions, Is.EqualTo(30));
            Assert.That(company.Finances.Recurring.Count(r => r.Name == CompanyFinances.ResearchProgrammesName), Is.EqualTo(1));
        }

        [Test]
        public void BuyingACompanyNeedsTheCash()
        {
            var player = Player(100);
            var market = Market(player);
            var kestrel = market.Rivals.First(r => r.Id == "kestrel");
            Assert.That(market.AcquisitionPrice(kestrel), Is.EqualTo(kestrel.MarketCapMillions * 1.3).Within(0.1));
            Assert.That(market.AcquireProblem(kestrel), Does.Contain("You need"));
            Assert.Throws<InvalidOperationException>(() => market.Acquire(kestrel));
        }

        [Test]
        public void BuyingALaunchCompanyBringsItsPadsKnowHowAndRockets()
        {
            // A satellite operator: no rockets, no rocket factory, no launch know-how of its own.
            var player = new Company("Player Co", new FinancialStart { CashMillions = 5_000 }.Create(Start), CompanyFocus.SatelliteOperator);
            var market = Market(player);
            var kestrel = market.Rivals.First(r => r.Id == "kestrel");
            Assert.That(player.Facilities.Get(FacilityKind.RocketFactory).IsBuilt, Is.False);
            double budget = player.ResearchBudgetMillions;
            double price = market.AcquisitionPrice(kestrel);
            double theirCash = kestrel.Books.Cash;
            double revenue = player.Finances.AnnualRevenue;
            Assert.That(player.Research.Knows(Tech.Telemetry), Is.False);

            var deal = market.Acquire(kestrel, new[] { "Kestrel" });

            Assert.That(market.Rivals, Does.Not.Contain(kestrel));
            Assert.That(market.Acquisitions.Single(), Is.SameAs(deal));
            Assert.That(market.Owns("Kestrel Launch Services"), Is.True);
            Assert.That(player.FundsMillions, Is.EqualTo(5_000 - price + theirCash).Within(1e-6), "pay the price, keep its cash");
            Assert.That(player.Finances.Assets.Count(a => a.Name.Contains("Kestrel")), Is.EqualTo(2));
            Assert.That(player.Facilities.PadAt("saxavord")?.Level, Is.EqualTo(1));
            Assert.That(player.Facilities.Get(FacilityKind.RocketFactory).IsBuilt, Is.True);
            Assert.That(player.Facilities.Get(FacilityKind.RocketFactory).Count(ModuleCatalog.TankLine), Is.EqualTo(1));
            Assert.That(player.Research.Knows(Tech.Telemetry), Is.True);
            Assert.That(player.CanFlyOwnRockets, Is.True);
            Assert.That(deal.Tech, Does.Contain("Telemetry and range safety"));
            Assert.That(deal.Rockets.Single().Name, Is.EqualTo("Kestrel (Kestrel Launch Services)"), "renamed: the player has a Kestrel already");
            Assert.That(deal.Rockets.Single().IsHired, Is.False);
            Assert.That(player.FlightsOf(deal.Rockets.Single()), Is.GreaterThanOrEqualTo(14), "its flight record comes along");
            Assert.That(player.ResearchBudgetMillions, Is.EqualTo(budget + 1.5).Within(1e-9), "its R&D joins the budget");
            Assert.That(player.Finances.Recurring.Any(r => r.Name.StartsWith("Kestrel Launch Services: ")), Is.True);

            player.Advance(Start.AddMonths(4));
            Assert.That(player.Finances.AnnualRevenue, Is.GreaterThan(revenue), "its business now earns for the player");
            Assert.That(player.Finances.Reports.Last().Total(LedgerCategory.Acquisitions), Is.EqualTo(theirCash - price).Within(1e-6));
        }

        [Test]
        public void BoughtContractsBecomeYours()
        {
            var player = Player(20_000);
            var market = Market(player, seed: 5);
            var now = Start;
            RivalCompany builder = null;
            for (int day = 5; day < 400 && builder == null; day += 5)
            {
                now = Start.AddDays(day);
                player.Advance(now);
                market.Advance(now);
                builder = market.Rivals.FirstOrDefault(r => r.BuildsSatellites && r.BacklogCount > 0 && market.AcquireProblem(r) == null);
            }
            Assert.That(builder, Is.Not.Null, "a satellite maker won work");
            int backlog = builder.BacklogCount;
            double cash = player.FundsMillions;

            var deal = market.Acquire(builder);
            Assert.That(deal.Contracts, Is.EqualTo(backlog));
            Assert.That(market.PlayerActive.Count(c => c.Type == ContractType.SatelliteBuild), Is.EqualTo(backlog));
            Assert.That(player.Facilities.SatelliteBuildSlots, Is.GreaterThan(0), "its satellite factory came along");
            Assert.That(market.PlayerActive.All(c => c.WinnerName == player.Name), Is.True);

            // The satellites are delivered and the clients pay the player.
            var later = now.AddYears(2);
            player.Advance(later);
            market.Advance(later);
            Assert.That(market.Closed.Count(c => c.WonByPlayer && c.Type == ContractType.SatelliteBuild && c.Status == ContractStatus.Completed),
                Is.EqualTo(backlog));
            Assert.That(player.Finances.Entries.Any(e => e.Note.EndsWith("delivered")), Is.True);
        }

        [Test]
        public void BuyingAnOperatorBringsItsSatellitesAndServices()
        {
            var player = Player(20_000);
            var market = Market(player, seed: 5);
            var now = Start;
            var skyweave = market.Rivals.First(r => r.Id == "skyweave");
            for (int day = 5; day < 600 && skyweave.Services.Count == 0; day += 5)
            {
                now = Start.AddDays(day);
                player.Advance(now);
                market.Advance(now);
            }
            Assert.That(skyweave.Services.Count, Is.GreaterThan(0), "it sells connectivity");
            int services = skyweave.Services.Count;

            var deal = market.Acquire(skyweave);
            Assert.That(deal.Satellites, Is.EqualTo(6));
            Assert.That(player.ServiceCapacity(PayloadKind.Communications, now), Is.GreaterThanOrEqualTo(services));
            Assert.That(market.PlayerActive.Count(c => c.Type == ContractType.Service), Is.EqualTo(services));
            Assert.That(player.Research.Knows(Tech.Comms), Is.True);

            double before = player.FundsMillions;
            var later = now.AddMonths(3);
            player.Advance(later);
            market.Advance(later);
            Assert.That(player.Finances.Entries.Count(e => e.Category == LedgerCategory.SatelliteServices && e.AmountMillions > 0), Is.GreaterThan(0),
                "clients pay the player each month");
            Assert.That(market.Closed.Count(c => c.WonByPlayer && c.Status == ContractStatus.Failed), Is.EqualTo(0), "no service is dropped");
        }

        [Test]
        public void BuyingARealCompanyBringsItsEngines()
        {
            var player = Player(100_000);
            var market = Market(player);
            var rocketLab = market.Rivals.First(r => r.Id == "rocketlab");
            Assert.That(player.AvailableEngines.Any(e => e.Id == "rutherford"), Is.False);

            var deal = market.Acquire(rocketLab);
            Assert.That(player.AvailableEngines.Any(e => e.Id == "rutherford"), Is.True);
            Assert.That(deal.Rockets.Single().Name, Is.EqualTo("Electron"));
            Assert.That(player.FlightsOf(deal.Rockets.Single()), Is.GreaterThanOrEqualTo(75));
            Assert.That(player.Facilities.PadAt("mahia"), Is.Not.Null);
            Assert.That(player.Finances.MarketPremiumMillions, Is.GreaterThan(20_000), "investors pay for its brand");
            Assert.That(market.PlayerReputation, Is.GreaterThan(50), "some of its good name rubs off");
        }

        [Test]
        public void ModulesStopAtTheirLimitWhenBuildingsMerge()
        {
            var player = Player(100);
            var lab = player.Facilities.Get(FacilityKind.ResearchLab);
            int added = player.Facilities.TakeOver(FacilityKind.ResearchLab, Enumerable.Repeat(ModuleCatalog.ProjectWing, 5));
            Assert.That(added, Is.EqualTo(ModuleCatalog.Get(ModuleCatalog.ProjectWing).MaxCount));
            Assert.That(lab.IsBuilt, Is.True);
            Assert.That(player.Facilities.TakeOverPad("kourou", 2), Is.True);
            Assert.That(player.Facilities.TakeOverPad("kourou", 1), Is.False, "a smaller pad adds nothing");
        }
    }
}
