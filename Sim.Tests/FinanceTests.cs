using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class FinanceTests
    {
        private static readonly DateTime Start = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static CompanyFinances Startup(StartingCapital capital = StartingCapital.Standard) =>
            StartingCapitalInfo.FinancialStart(capital).Create(Start);

        [Test]
        public void MonthlyCostsAreBookedAtMonthEnd()
        {
            var books = Startup();
            Assert.That(books.Cash, Is.EqualTo(250));
            books.Advance(new DateTime(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Cash, Is.EqualTo(250), "nothing booked mid-month");

            books.Advance(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Cash, Is.EqualTo(250 - 1.6).Within(1e-9));
            var entry = books.Entries.Last();
            Assert.That(entry.Category, Is.EqualTo(LedgerCategory.StaffAndFacilities));
            Assert.That(entry.Utc.Month, Is.EqualTo(1), "dated inside January");
        }

        [Test]
        public void QuarterCloseWritesAReport()
        {
            var books = Startup();
            QuarterReport closed = null;
            books.QuarterClosed += r => closed = r;
            books.Advance(new DateTime(2027, 4, 15, 0, 0, 0, DateTimeKind.Utc));

            Assert.That(closed, Is.Not.Null);
            Assert.That(closed.Label, Is.EqualTo("Q1 2027"));
            Assert.That(closed.IsOpen, Is.False);
            Assert.That(closed.Revenue, Is.EqualTo(0));
            Assert.That(closed.OperatingCosts, Is.EqualTo(4.8).Within(1e-9));
            Assert.That(closed.Depreciation, Is.EqualTo(20.0 / 80).Within(1e-9), "workshop: $20M over 20 years");
            Assert.That(closed.NetIncome, Is.EqualTo(-4.8 - 0.25).Within(1e-9));
            Assert.That(closed.CashStart, Is.EqualTo(250));
            Assert.That(closed.CashEnd, Is.EqualTo(250 - 4.8).Within(1e-9));
            Assert.That(closed.CashChange, Is.EqualTo(-4.8).Within(1e-9));
            Assert.That(books.Reports.Count, Is.EqualTo(1));
            Assert.That(books.CurrentQuarter.Label, Is.EqualTo("Q2 2027"));
            Assert.That(books.History.Count, Is.EqualTo(4), "start plus three month ends");
            Assert.That(books.AssetsBookValue, Is.EqualTo(20 - 0.25).Within(1e-9));
        }

        [Test]
        public void NetWorthIsCashPlusAssetsMinusDebt()
        {
            var books = Startup();
            Assert.That(books.NetWorth, Is.EqualTo(250 + 20));
            var offer = books.LoanOffers.First();
            books.TakeLoan(offer);
            Assert.That(books.Cash, Is.EqualTo(250 + offer.AmountMillions));
            Assert.That(books.Debt, Is.EqualTo(offer.AmountMillions));
            Assert.That(books.NetWorth, Is.EqualTo(270).Within(1e-9), "borrowing doesn't change net worth");
        }

        [Test]
        public void SatellitesEarnFromTheDayTheyLaunch()
        {
            var books = new FinancialStart { CashMillions = 100 }.Create(Start);
            books.Advance(new DateTime(2027, 1, 16, 12, 0, 0, DateTimeKind.Utc)); // half of January left
            var sat = books.BuyAsset("Sat-1", AssetKind.Satellite, 40, 10, monthlyRevenueMillions: 2);
            Assert.That(books.Cash, Is.EqualTo(60));
            Assert.That(books.NetWorth, Is.EqualTo(100), "cash turned into an asset");

            books.Advance(new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            double expected = 2 * (15.5 / 31) + 2; // half of January, all of February
            Assert.That(books.Cash, Is.EqualTo(60 + expected).Within(1e-6));
            Assert.That(books.CurrentQuarter.Total(LedgerCategory.SatelliteServices), Is.EqualTo(expected).Within(1e-6));
            Assert.That(sat.BookValue, Is.EqualTo(40), "written down at quarter end");
        }

        [Test]
        public void AssetsAreWrittenDownAndRetire()
        {
            var books = new FinancialStart { CashMillions = 10 }.Create(Start);
            var sat = books.BuyAsset("Short-lived", AssetKind.Satellite, 8, 1, monthlyRevenueMillions: 1);
            books.Advance(new DateTime(2027, 7, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(sat.BookValue, Is.EqualTo(4).Within(1e-9));
            books.Advance(new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(sat.BookValue, Is.EqualTo(0).Within(1e-9));
            Assert.That(sat.IsRetired, Is.True);

            double cash = books.Cash;
            books.Advance(new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Cash, Is.EqualTo(cash), "a retired satellite earns nothing");
        }

        [Test]
        public void LoansAreRepaidInQuarterlyInstalments()
        {
            var books = new FinancialStart { CashMillions = 1_000 }.Create(Start);
            var loan = new Loan("Test Bank", 100, 8, 4, Start);
            books.AddExistingLoan(loan);
            Assert.That(loan.QuarterlyPaymentMillions, Is.EqualTo(Loan.Instalment(100, 8, 4)));

            books.Advance(new DateTime(2028, 1, 2, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(loan.IsPaidOff, Is.True);
            Assert.That(books.Loans, Is.Empty);
            Assert.That(books.Debt, Is.EqualTo(0));

            double interest = -books.Reports.Sum(r => r.Total(LedgerCategory.Interest));
            double principal = -books.Reports.Sum(r => r.Total(LedgerCategory.LoanRepaid));
            Assert.That(principal, Is.EqualTo(100).Within(1e-6));
            Assert.That(interest + principal, Is.EqualTo(loan.QuarterlyPaymentMillions * 4).Within(1e-6));
            Assert.That(books.Cash, Is.EqualTo(1_000 - interest - principal).Within(1e-6));
        }

        [Test]
        public void ALoanTakenMidQuarterPaysInterestOnlyAtFirst()
        {
            var books = new FinancialStart { CashMillions = 100 }.Create(Start);
            books.Advance(new DateTime(2027, 2, 15, 0, 0, 0, DateTimeKind.Utc));
            books.RefreshOffers();
            var loan = books.TakeLoan(books.LoanOffers.First());
            double balance = loan.BalanceMillions;
            books.Advance(new DateTime(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(loan.BalanceMillions, Is.EqualTo(balance), "no principal yet");
            Assert.That(books.Reports[0].Interest, Is.GreaterThan(0));
            Assert.That(books.Reports[0].Interest, Is.LessThan(balance * loan.AnnualRatePercent / 400));
        }

        [Test]
        public void LoansCanBeRepaidEarly()
        {
            var books = Startup();
            var loan = books.TakeLoan(books.LoanOffers.Last());
            Assert.That(books.CanRepay(loan), Is.True);
            books.RepayLoan(loan);
            Assert.That(books.Debt, Is.EqualTo(0));
            Assert.That(books.Cash, Is.EqualTo(250).Within(1e-9));
        }

        [Test]
        public void BiggerLoansCostMoreAndHurtTheRating()
        {
            var books = new FinancialStart { CashMillions = 500 }.Create(Start);
            var offers = books.LoanOffers;
            Assert.That(offers.Count, Is.EqualTo(3));
            Assert.That(offers[0].AmountMillions, Is.LessThan(offers[2].AmountMillions));
            Assert.That(offers[2].AmountMillions, Is.LessThanOrEqualTo(books.BorrowingCapacity));
            Assert.That(offers[0].RatingAfter, Is.LessThanOrEqualTo(offers[2].RatingAfter));
            Assert.That(offers[0].AnnualRatePercent, Is.LessThan(offers[2].AnnualRatePercent));
        }

        [Test]
        public void NewStartupsWithoutRevenueAreNotTopRated()
        {
            var books = Startup();
            Assert.That(books.Rating, Is.EqualTo(CreditRating.A).Or.EqualTo(CreditRating.BBB));
            Assert.That(books.Rating, Is.Not.EqualTo(CreditRating.AA));
        }

        [Test]
        public void OverdraftCostsInterest()
        {
            var books = new FinancialStart { CashMillions = 10 }.Create(Start);
            books.Spend(LedgerCategory.LaunchCosts, 30);
            Assert.That(books.IsOverdrawn, Is.True);
            books.Advance(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Cash, Is.EqualTo(-20 - 20 * 0.015).Within(1e-9));
            Assert.That(books.Rating, Is.GreaterThanOrEqualTo(CreditRating.B));
        }

        [Test]
        public void SellingEquityDilutesEveryone()
        {
            var books = Startup(StartingCapital.Generous);
            Assert.That(books.PlayerStakePercent, Is.EqualTo(70));
            var offer = books.EquityOffers.First(o => o.Percent == 10);
            double cash = books.Cash;
            books.AcceptEquity(offer);
            Assert.That(books.Cash, Is.EqualTo(cash + offer.AmountMillions));
            Assert.That(books.PlayerStakePercent, Is.EqualTo(63).Within(1e-9));
            Assert.That(books.CapTable.Sum(h => h.Percent), Is.EqualTo(100).Within(1e-9));
            Assert.That(books.CapTable.Any(h => h.Name == offer.Investor && h.Percent == 10), Is.True);
            Assert.That(books.Entries.Last().Category, Is.EqualTo(LedgerCategory.EquityRaised));
            Assert.Throws<InvalidOperationException>(() => books.AcceptEquity(offer), "offers can't be reused");
        }

        [Test]
        public void EquityOffersAreNearTheValuation()
        {
            var books = Startup();
            foreach (var offer in books.EquityOffers)
            {
                double fair = books.Valuation * offer.Percent / (100 - offer.Percent);
                Assert.That(offer.AmountMillions, Is.InRange(fair * 0.8, fair * 1.11));
            }
        }

        [Test]
        public void CapTableMustAddUp()
        {
            var books = Startup();
            Assert.Throws<ArgumentException>(() => books.SetCapTable(new[] { new Shareholder("Me", 60, true) }));
        }

        [Test]
        public void LaunchingASatelliteBuildsAnEarningAsset()
        {
            var books = new FinancialStart { CashMillions = 200 }.Create(Company.DefaultStartUtc);
            var company = new Company("Test Co", books, CompanyFocus.SatelliteOperator,
                new[] { Tech.CubeSats, Tech.SmallBus, Tech.MediumBus, Tech.GroundStations, Tech.Imaging }, ResearchTeam.None);
            var bp = RocketBlueprint.Pathfinder();
            var site = LaunchSiteCatalog.All.First(s => s.Id == "cape-canaveral");
            var launchTime = new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc);
            var plan = LaunchPlanner.Plan(site, bp.ToDesign(), 2_000, new LaunchTarget("LEO", 400_000, 30), launchTime);
            double total = company.LaunchTotalMillions(bp.CostMillions, PayloadKind.EarthImaging, 2_000);
            Assert.That(total, Is.EqualTo(bp.CostMillions + 2.5 + 22).Within(1e-9));

            var record = company.RecordLaunch(plan, bp.Name, "Sat-1", bp.CostMillions, PayloadKind.EarthImaging);
            Assert.That(record.CostMillions, Is.EqualTo(total).Within(1e-9));
            Assert.That(company.FundsMillions, Is.EqualTo(200 - total).Within(1e-9));
            var asset = company.Finances.Assets.Single();
            Assert.That(asset.Kind, Is.EqualTo(AssetKind.Satellite));
            // 0.45 per tonne per month, full share with its own ground stations.
            Assert.That(asset.MonthlyRevenueMillions, Is.EqualTo(0.9).Within(1e-9));
            Assert.That(company.Satellites.Single().AltitudeKm, Is.EqualTo(400).Within(1e-9));
            Assert.That(company.Satellites.Single().InclinationDeg, Is.EqualTo(30).Within(1e-9));

            double premium = company.Finances.MarketPremiumMillions;
            Assert.That(premium, Is.EqualTo(CompanyFinances.TrackRecordPerLaunchMillions));
            company.Finances.Advance(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(company.Finances.CurrentQuarter.Revenue, Is.GreaterThan(0.6));
        }

        [Test]
        public void CompanyCantSpendMoreThanItHas()
        {
            var company = new Company("Test Co", 50);
            Assert.Throws<InvalidOperationException>(() => company.Spend(60));
            company.Spend(20);
            Assert.That(company.FundsMillions, Is.EqualTo(30));
            Assert.That(company.Finances.CurrentQuarter.OperatingCosts, Is.EqualTo(20));
        }

        [Test]
        public void YoungCompanyRevenueIsAnnualised()
        {
            var books = new FinancialStart { CashMillions = 10 }.Create(Start);
            books.AddRecurring(new RecurringItem("Sales", LedgerCategory.ContractRevenue, 10));
            books.Advance(new DateTime(2027, 7, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.AnnualRevenue, Is.EqualTo(120).Within(2));
        }

        [Test]
        public void ReportsAddUpOverAYear()
        {
            var books = Startup(StartingCapital.Lean);
            books.Advance(new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Reports.Count, Is.EqualTo(4));
            Assert.That(books.History.Count, Is.EqualTo(13));
            for (int i = 1; i < 4; i++)
            {
                Assert.That(books.Reports[i].CashStart, Is.EqualTo(books.Reports[i - 1].CashEnd).Within(1e-9));
            }
            Assert.That(books.Cash, Is.EqualTo(120 - 12 * 0.9).Within(1e-6));
            Assert.That(books.Reports.Sum(r => r.CashChange), Is.EqualTo(-12 * 0.9).Within(1e-6));
        }
    }

    public class CompanyPresetTests
    {
        private static readonly DateTime Start = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static CountryAtlas _atlas;
        private static CountryAtlas Atlas => _atlas ??= CountryAtlas.Load(
            File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Data", "countries.bytes")));

        [TestCase("spacex", "SpaceX")]
        [TestCase("rocketlab", "Rocket Lab")]
        [TestCase("blueorigin", "Blue Origin")]
        [TestCase("firefly", "Firefly Aerospace")]
        [TestCase("isar", "Isar Aerospace")]
        public void PresetsAreComplete(string id, string name)
        {
            var preset = CompanyPresets.Get(id);
            Assert.That(preset, Is.Not.Null);
            Assert.That(preset.Name, Is.EqualTo(name));
            Assert.That(preset.HomeSiteIds, Is.Not.Empty);
            foreach (var site in preset.HomeSiteIds)
            {
                Assert.That(LaunchSiteCatalog.All.Any(s => s.Id == site), Is.True, site);
            }

            var country = Atlas.Find(preset.Headquarters.LatitudeDeg, preset.Headquarters.LongitudeDeg);
            Assert.That(country, Is.Not.Null);
            Assert.That(country.IsoA3, Is.EqualTo(preset.HqCountryIso));

            var profile = preset.CreateProfile();
            Assert.That(profile.PresetId, Is.EqualTo(id));
            foreach (var rocket in preset.CreateRockets())
            {
                Assert.That(rocket.IsValid, Is.True);
                foreach (var stage in rocket.Stages)
                {
                    Assert.That(stage.Engine.AvailableTo(id), Is.True);
                }
            }
        }

        [TestCase("spacex", 1_500_000, 2_500_000)]
        [TestCase("rocketlab", 25_000, 60_000)]
        [TestCase("blueorigin", 120_000, 170_000)]
        [TestCase("firefly", 2_500_000 / 1000.0, 8_000)]
        [TestCase("isar", 1_000, 3_000)]
        public void PresetBooksOpenWithHistory(string id, double minValuation, double maxValuation)
        {
            var preset = CompanyPresets.Get(id);
            var start = preset.CreateFinances();
            var books = start.Create(Start);

            Assert.That(books.Cash, Is.EqualTo(start.CashMillions));
            Assert.That(books.Valuation, Is.InRange(minValuation, maxValuation));
            Assert.That(books.Reports.Count, Is.EqualTo(4));
            Assert.That(books.Reports.All(r => r.IsEstimate), Is.True);
            Assert.That(books.Reports.Last().Quarter, Is.EqualTo(new QuarterKey(2026, 4)));
            Assert.That(books.Reports.Last().CashEnd, Is.EqualTo(start.CashMillions).Within(1e-6));
            for (int i = 1; i < 4; i++)
            {
                Assert.That(books.Reports[i].CashStart, Is.EqualTo(books.Reports[i - 1].CashEnd).Within(1e-6));
                Assert.That(books.Reports[i].Revenue, Is.GreaterThanOrEqualTo(books.Reports[i - 1].Revenue));
            }
            Assert.That(books.History.Count, Is.EqualTo(13), "a year of month ends plus day one");
            Assert.That(books.History.Last().Utc, Is.EqualTo(Start));
            Assert.That(books.History.Last().IsEstimate, Is.False);
            Assert.That(books.History.Select(h => h.Utc), Is.Ordered.And.Unique);
            Assert.That(books.CapTable.Sum(h => h.Percent), Is.EqualTo(100).Within(1e-9));
            Assert.That(books.PlayerStakePercent, Is.GreaterThan(0));
            Assert.That(books.EquityOffers, Is.Not.Empty);

            // A full game year runs without errors and keeps the books consistent.
            books.Advance(new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.That(books.Reports.Count, Is.EqualTo(8));
            Assert.That(books.Reports[4].CashStart, Is.EqualTo(start.CashMillions).Within(1e-6));
        }

        [TestCase("spacex", "cape-canaveral", 15_000, 25_000)]
        [TestCase("rocketlab", "mahia", 150, 400)]
        [TestCase("blueorigin", "cape-canaveral", 40_000, 60_000)]
        [TestCase("firefly", "vandenberg", 800, 1_400)]
        [TestCase("isar", "andoya", 700, 1_300)]
        public void RealRocketsLiftAboutTheirPublishedPayloads(string id, string siteId, double minKg, double maxKg)
        {
            var site = LaunchSiteCatalog.All.First(s => s.Id == siteId);
            var rocket = CompanyPresets.Get(id).CreateRockets()[0];
            double inclination = System.Math.Max(System.Math.Abs(site.Position.LatitudeDeg), 28.5);
            var ascent = LaunchBudget.ToCircularOrbit(site.Position.LatitudeDeg, 300_000, inclination);
            double payload = PayloadCalculator.MaxPayloadKg(rocket.ToDesign(), ascent.DeltaVMps);
            Assert.That(payload, Is.InRange(minKg, maxKg));
        }

        [Test]
        public void RealEnginesBelongToTheirMakers()
        {
            var generic = EngineCatalog.AvailableTo(null);
            Assert.That(generic.All(e => e.Maker == null || e.SoldToAll), Is.True);
            Assert.That(generic.Count(e => e.Maker == null), Is.EqualTo(7));
            Assert.That(generic.Count(e => e.SoldToAll), Is.EqualTo(5), "Corvane sells to anyone");
            var spacex = EngineCatalog.AvailableTo("spacex");
            Assert.That(spacex.Any(e => e.Id == "merlin-1d"), Is.True);
            Assert.That(spacex.Any(e => e.Id == "be-4"), Is.False);
        }

        [Test]
        public void StartupBooksMatchTheChosenCapital()
        {
            foreach (StartingCapital capital in Enum.GetValues(typeof(StartingCapital)))
            {
                var books = StartingCapitalInfo.FinancialStart(capital).Create(Start);
                Assert.That(books.Cash, Is.EqualTo(StartingCapitalInfo.FundsMillions(capital)));
                Assert.That(books.Reports, Is.Empty);
                Assert.That(books.History.Count, Is.EqualTo(1));
                Assert.That(books.Recurring.Count, Is.EqualTo(1));
                Assert.That(books.Assets.Count, Is.EqualTo(1));
            }
        }
    }
}
