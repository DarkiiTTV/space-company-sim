using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceCompany.Core.Finance
{
    /// <summary>
    /// The company's books: cash, assets, loans, owners, and quarterly reports. Time moves forward with
    /// <see cref="Advance"/>; monthly income and costs are booked at the end of each month, and depreciation,
    /// loan instalments and the quarterly report at the end of each quarter.
    /// </summary>
    /// <remarks>All amounts are in millions of US dollars.</remarks>
    public sealed class CompanyFinances
    {
        /// <summary>Interest charged per month on a negative cash balance, in percent.</summary>
        public const double OverdraftMonthlyRatePercent = 1.5;

        /// <summary>Investors value a company at this many years of revenue, on top of its net worth.</summary>
        public const double RevenueMultiple = 5;

        /// <summary>Each successful orbital launch adds this much to the company's market premium.</summary>
        public const double TrackRecordPerLaunchMillions = 15;

        /// <summary>Most recent ledger entries kept for the transaction list.</summary>
        public const int EntriesKept = 500;

        private static readonly string[] Lenders =
        {
            "Northgate Bank", "Amberline Credit", "Carrow & Finch", "Halden Trust", "Seaborne Capital", "Brightwater Lending",
        };

        private static readonly string[] Investors =
        {
            "Halvard Ventures", "Kestrel Growth Fund", "Ostara Partners", "Vellum Capital", "Bluefield Ventures",
            "Strand Capital", "Larkspur Partners", "Tessaract Fund",
        };

        private readonly List<LedgerEntry> _entries = new List<LedgerEntry>();
        private readonly List<CompanyAsset> _assets = new List<CompanyAsset>();
        private readonly List<Loan> _loans = new List<Loan>();
        private readonly List<RecurringItem> _recurring = new List<RecurringItem>();
        private readonly List<Shareholder> _capTable = new List<Shareholder>();
        private readonly List<QuarterReport> _reports = new List<QuarterReport>();
        private readonly List<MonthPoint> _history = new List<MonthPoint>();
        private readonly List<LoanOffer> _loanOffers = new List<LoanOffer>();
        private readonly List<EquityOffer> _equityOffers = new List<EquityOffer>();
        private readonly int _seed;
        private QuarterReport _current;
        private DateTime _nextMonth;

        public CompanyFinances(DateTime startUtc, double startingCashMillions, int seed = 1)
        {
            StartUtc = startUtc;
            NowUtc = startUtc;
            Cash = startingCashMillions;
            _seed = seed;
            _current = new QuarterReport(QuarterKey.Of(startUtc), Cash);
            _nextMonth = new DateTime(startUtc.Year, startUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
            _capTable.Add(new Shareholder("Founders", 100, isPlayer: true));
        }

        public DateTime StartUtc { get; }
        public DateTime NowUtc { get; private set; }

        public double Cash { get; private set; }
        public double Debt => _loans.Sum(l => l.BalanceMillions);
        public double AssetsBookValue => _assets.Sum(a => a.BookValue);
        public double NetWorth => Cash + AssetsBookValue - Debt;

        /// <summary>Listed on a stock exchange: raises money by selling shares to the market.</summary>
        public bool IsPublic { get; set; }

        /// <summary>What investors pay beyond net worth and revenue: brand, technology and expected growth.</summary>
        public double MarketPremiumMillions { get; set; }

        public bool IsOverdrawn => Cash < 0;

        /// <summary>Goes up whenever anything in the books changes, so views know when to redraw.</summary>
        public int Version { get; private set; }

        public IReadOnlyList<LedgerEntry> Entries => _entries;
        public IReadOnlyList<CompanyAsset> Assets => _assets;
        public IReadOnlyList<Loan> Loans => _loans;
        public IReadOnlyList<RecurringItem> Recurring => _recurring;
        public IReadOnlyList<Shareholder> CapTable => _capTable;
        public IReadOnlyList<LoanOffer> LoanOffers => _loanOffers;
        public IReadOnlyList<EquityOffer> EquityOffers => _equityOffers;

        /// <summary>Closed quarters, oldest first.</summary>
        public IReadOnlyList<QuarterReport> Reports => _reports;

        /// <summary>The quarter in progress, with everything booked so far.</summary>
        public QuarterReport CurrentQuarter => _current;

        /// <summary>Position at each month end, oldest first.</summary>
        public IReadOnlyList<MonthPoint> History => _history;

        /// <summary>Raised after each month's income and costs are booked, with the month's end.</summary>
        public event Action<DateTime> MonthClosed;

        /// <summary>Raised after each quarter closes.</summary>
        public event Action<QuarterReport> QuarterClosed;

        public double PlayerStakePercent => _capTable.Where(s => s.IsPlayer).Sum(s => s.Percent);

        /// <summary>Revenue over the last four quarters; extrapolated for a company younger than a year.</summary>
        public double AnnualRevenue
        {
            get
            {
                int n = _reports.Count;
                if (n >= 4) return _reports.Skip(n - 4).Sum(r => r.Revenue);
                double earned = _reports.Sum(r => r.Revenue) + _current.Revenue;
                DateTime from = n > 0 ? Max(StartUtc, _reports[0].Quarter.StartUtc) : StartUtc;
                double days = (NowUtc - from).TotalDays;
                return earned * 365.25 / System.Math.Max(90, days);
            }
        }

        /// <summary>Net income over the last four closed quarters (or as many as there are).</summary>
        public double TrailingNetIncome => _reports.Skip(System.Math.Max(0, _reports.Count - 4)).Sum(r => r.NetIncome);

        public double Valuation => System.Math.Max(0, NetWorth) + MarketPremiumMillions + RevenueMultiple * AnnualRevenue;

        /// <summary>Total debt lenders will accept: half the net worth plus 1.5 years of revenue.</summary>
        public double BorrowingCapacity => System.Math.Max(0, 0.5 * System.Math.Max(0, NetWorth) + 1.5 * AnnualRevenue);

        public CreditRating Rating => RatingFor(Debt, Cash);

        // ----- Booking -------------------------------------------------------------------------------

        /// <summary>Books a signed amount now (positive comes in, negative goes out).</summary>
        public LedgerEntry Record(LedgerCategory category, double signedMillions, string note = null)
        {
            var entry = new LedgerEntry(NowUtc, category, signedMillions, note);
            Version++;
            _entries.Add(entry);
            if (_entries.Count > EntriesKept) _entries.RemoveRange(0, _entries.Count - EntriesKept);
            if (LedgerCategoryInfo.MovesCash(category)) Cash += signedMillions;
            _current.Add(category, signedMillions);
            return entry;
        }

        public LedgerEntry Spend(LedgerCategory category, double amountMillions, string note = null)
        {
            if (amountMillions < 0) throw new ArgumentOutOfRangeException(nameof(amountMillions));
            return Record(category, -amountMillions, note);
        }

        public LedgerEntry Earn(LedgerCategory category, double amountMillions, string note = null)
        {
            if (amountMillions < 0) throw new ArgumentOutOfRangeException(nameof(amountMillions));
            return Record(category, amountMillions, note);
        }

        /// <summary>Pays cash for something that keeps its value, and puts it on the balance sheet.</summary>
        public CompanyAsset BuyAsset(string name, AssetKind kind, double costMillions, double usefulLifeYears,
            double monthlyRevenueMillions = 0)
        {
            var asset = new CompanyAsset(name, kind, NowUtc, costMillions, usefulLifeYears, monthlyRevenueMillions);
            Record(LedgerCategory.CapitalSpending, -costMillions, name);
            _assets.Add(asset);
            return asset;
        }

        /// <summary>Adds an asset the company already owns (no cash changes hands). Used for starting positions.</summary>
        public void AddExistingAsset(CompanyAsset asset)
        {
            _assets.Add(asset ?? throw new ArgumentNullException(nameof(asset)));
            Version++;
        }

        /// <summary>Adds a loan the company already has (no cash changes hands). Used for starting positions.</summary>
        public void AddExistingLoan(Loan loan)
        {
            _loans.Add(loan ?? throw new ArgumentNullException(nameof(loan)));
            Version++;
        }

        public void AddRecurring(RecurringItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (item.StartUtc < NowUtc) item.StartUtc = NowUtc;
            _recurring.Add(item);
            Version++;
        }

        /// <summary>Changes the size of a monthly item, such as the research team's salaries.</summary>
        public void SetRecurringAmount(RecurringItem item, double monthlyMillions)
        {
            if (monthlyMillions < 0) throw new ArgumentOutOfRangeException(nameof(monthlyMillions));
            item.MonthlyMillions = monthlyMillions;
            Version++;
        }

        public void SetCapTable(IEnumerable<Shareholder> holders)
        {
            var list = holders.ToList();
            double total = list.Sum(h => h.Percent);
            if (System.Math.Abs(total - 100) > 0.01) throw new ArgumentException("Cap table must add up to 100%.", nameof(holders));
            _capTable.Clear();
            _capTable.AddRange(list);
        }

        /// <summary>Call once the starting position is set up: records the first history point and makes offers.</summary>
        public void MarkStart()
        {
            _current.CashStart = Cash;
            _history.RemoveAll(p => !p.IsEstimate);
            _history.Add(Snapshot(NowUtc, false));
            RefreshOffers();
        }

        // ----- Time ----------------------------------------------------------------------------------

        /// <summary>Moves the books forward to <paramref name="nowUtc"/>, closing any months and quarters passed.</summary>
        public void Advance(DateTime nowUtc)
        {
            if (nowUtc <= NowUtc) return;
            while (_nextMonth <= nowUtc)
            {
                DateTime boundary = _nextMonth;
                NowUtc = boundary.AddSeconds(-1); // book the closing entries inside the month they belong to
                CloseMonth(boundary);
                MonthClosed?.Invoke(boundary);
                if (boundary.Month % 3 == 1) CloseQuarter(boundary);
                NowUtc = boundary;
                _history.Add(Snapshot(boundary, false));
                _nextMonth = boundary.AddMonths(1);
                Version++;
            }
            NowUtc = nowUtc;
        }

        private void CloseMonth(DateTime boundary)
        {
            DateTime monthStart = boundary.AddMonths(-1);
            foreach (var item in _recurring)
            {
                double f = Fraction(item.StartUtc, monthStart, boundary);
                if (f > 0 && item.MonthlyMillions > 0) Record(item.Category, item.SignedMonthlyMillions * f, item.Name);
            }

            double serviceIncome = 0;
            int earning = 0;
            foreach (var asset in _assets)
            {
                if (asset.IsRetired || asset.MonthlyRevenueMillions <= 0) continue;
                double f = Fraction(asset.AcquiredUtc, monthStart, boundary);
                if (f <= 0) continue;
                serviceIncome += asset.MonthlyRevenueMillions * f;
                earning++;
            }
            if (serviceIncome > 0)
            {
                Record(LedgerCategory.SatelliteServices, serviceIncome, earning == 1 ? "1 satellite in service" : $"{earning} satellites in service");
            }

            if (Cash < 0) Record(LedgerCategory.Interest, Cash * OverdraftMonthlyRatePercent / 100, "Overdraft interest");
        }

        private void CloseQuarter(DateTime boundary)
        {
            DateTime quarterStart = boundary.AddMonths(-3);

            double depreciation = 0;
            foreach (var asset in _assets)
            {
                if (asset.IsRetired) continue;
                double f = Fraction(asset.AcquiredUtc, quarterStart, boundary);
                double amount = System.Math.Min(asset.BookValue, asset.QuarterlyDepreciation * f);
                asset.AccumulatedDepreciation += amount;
                depreciation += amount;
                if (asset.BookValue <= 1e-6) asset.IsRetired = true;
            }
            if (depreciation > 0) Record(LedgerCategory.Depreciation, -depreciation, "Assets written down");

            foreach (var loan in _loans.ToList())
            {
                double f = Fraction(loan.TakenUtc, quarterStart, boundary);
                if (f <= 0) continue;
                double interest = loan.BalanceMillions * loan.AnnualRatePercent / 400 * f;
                // A loan taken during the quarter pays only interest for the part-quarter; instalments start next quarter.
                double principal = 0;
                if (f > 0.999)
                {
                    principal = loan.QuartersLeft <= 1
                        ? loan.BalanceMillions
                        : System.Math.Min(loan.BalanceMillions, System.Math.Max(0, loan.QuarterlyPaymentMillions - interest));
                }
                if (interest > 0) Record(LedgerCategory.Interest, -interest, loan.Lender + " loan");
                if (principal > 0)
                {
                    Record(LedgerCategory.LoanRepaid, -principal, loan.Lender + " loan");
                    loan.BalanceMillions -= principal;
                    loan.QuartersPaid++;
                }
                if (loan.IsPaidOff) _loans.Remove(loan);
            }

            var report = _current;
            report.IsOpen = false;
            report.CashEnd = Cash;
            report.DebtEnd = Debt;
            report.AssetsEnd = AssetsBookValue;
            report.NetWorthEnd = NetWorth;
            _reports.Add(report);
            _current = new QuarterReport(QuarterKey.Of(boundary), Cash);
            report.ValuationEnd = Valuation;

            RefreshOffers();
            QuarterClosed?.Invoke(report);
        }

        private MonthPoint Snapshot(DateTime utc, bool estimate) => new MonthPoint(utc, Cash, Debt, NetWorth, Valuation, estimate);

        // ----- Loans ---------------------------------------------------------------------------------

        public CreditRating RatingFor(double debt, double cash)
        {
            double capacity = BorrowingCapacity;
            debt += System.Math.Max(0, -cash); // an overdraft is debt too
            int notch;
            if (debt <= 1e-9) notch = 0;
            else if (capacity <= 0) notch = 5;
            else
            {
                double used = debt / capacity;
                notch = used < 0.25 ? 0 : used < 0.45 ? 1 : used < 0.65 ? 2 : used < 0.8 ? 3 : used < 0.95 ? 4 : 5;
            }
            if (AnnualRevenue <= 0) notch++;     // nothing to repay from yet
            if (TrailingNetIncome < 0) notch++;  // losing money
            if (cash < 0) notch += 2;
            return (CreditRating)System.Math.Max(0, System.Math.Min(5, notch));
        }

        public Loan TakeLoan(LoanOffer offer)
        {
            if (offer == null || !_loanOffers.Contains(offer)) throw new InvalidOperationException("That offer is no longer available.");
            var loan = new Loan(offer.Lender, offer.AmountMillions, offer.AnnualRatePercent, offer.TermQuarters, NowUtc);
            _loans.Add(loan);
            Record(LedgerCategory.LoanTaken, offer.AmountMillions, offer.Lender + " loan");
            RefreshOffers();
            return loan;
        }

        public bool CanRepay(Loan loan) => loan != null && _loans.Contains(loan) && Cash >= loan.BalanceMillions;

        /// <summary>Pays off the rest of a loan early, with no penalty.</summary>
        public void RepayLoan(Loan loan)
        {
            if (loan == null || !_loans.Contains(loan)) throw new InvalidOperationException("Unknown loan.");
            if (Cash < loan.BalanceMillions) throw new InvalidOperationException("Not enough cash to repay this loan.");
            Record(LedgerCategory.LoanRepaid, -loan.BalanceMillions, loan.Lender + " loan repaid early");
            loan.BalanceMillions = 0;
            _loans.Remove(loan);
            RefreshOffers();
        }

        // ----- Equity --------------------------------------------------------------------------------

        /// <summary>Sells new shares to an investor: cash comes in and everyone else's share shrinks.</summary>
        public void AcceptEquity(EquityOffer offer)
        {
            if (offer == null || !_equityOffers.Contains(offer)) throw new InvalidOperationException("That offer is no longer available.");
            Record(LedgerCategory.EquityRaised, offer.AmountMillions, $"{offer.Percent:0.#}% to {offer.Investor}");
            double keep = 1 - offer.Percent / 100;
            foreach (var holder in _capTable) holder.Percent *= keep;
            var existing = _capTable.FirstOrDefault(h => !h.IsPlayer && h.Name == offer.Investor);
            if (existing != null) existing.Percent += offer.Percent;
            else _capTable.Add(new Shareholder(offer.Investor, offer.Percent));
            RefreshOffers();
        }

        // ----- Offers --------------------------------------------------------------------------------

        /// <summary>Recomputes what lenders and investors offer. Happens each quarter and after every deal.</summary>
        public void RefreshOffers()
        {
            Version++;
            var quarter = QuarterKey.Of(NowUtc);
            var random = new Random(_seed * 7919 + quarter.Year * 4 + quarter.Quarter);
            _loanOffers.Clear();
            _equityOffers.Clear();

            double room = BorrowingCapacity - Debt;
            double[] shares = { 0.2, 0.5, 0.9 };
            int[] terms = { 8, 16, 28 };
            double[] termPremium = { 0, 0.5, 1.0 };
            int lender = random.Next(Lenders.Length);
            for (int i = 0; i < shares.Length; i++)
            {
                double jitter = random.NextDouble() * 0.5 - 0.25;
                double amount = RoundDown(room * shares[i]);
                if (amount < 1) continue;
                var ratingAfter = RatingFor(Debt + amount, Cash + amount);
                double rate = System.Math.Round((CreditRatingInfo.AnnualRatePercent(ratingAfter) + termPremium[i] + jitter) * 20) / 20;
                _loanOffers.Add(new LoanOffer(Lenders[(lender + i) % Lenders.Length], amount, rate, terms[i], ratingAfter));
            }

            double pre = Valuation;
            if (pre <= 0) return;
            double[] stakes = IsPublic ? new[] { 2.0, 5.0, 10.0 } : new[] { 5.0, 10.0, 20.0 };
            int investor = random.Next(Investors.Length);
            for (int i = 0; i < stakes.Length; i++)
            {
                double s = stakes[i] / 100;
                double factor = IsPublic ? 0.90 + random.NextDouble() * 0.07 : 0.85 + random.NextDouble() * 0.25;
                double amount = RoundDown(pre * s / (1 - s) * factor);
                if (amount < 1) continue;
                string name = IsPublic ? "New shares on the stock market" : Investors[(investor + i) % Investors.Length];
                _equityOffers.Add(new EquityOffer(name, stakes[i], amount, pre));
            }
        }

        // ----- Starting history ----------------------------------------------------------------------

        /// <summary>
        /// Fills in rough reports for the quarters before the game starts, from the current monthly items,
        /// assets and loans, so a real company starts with charts and a track record. Call before <see cref="MarkStart"/>.
        /// </summary>
        public void AddEstimatedHistory(int quarters, double growthPerQuarter)
        {
            if (quarters <= 0 || _reports.Count > 0) return;
            if (growthPerQuarter <= 0) throw new ArgumentOutOfRangeException(nameof(growthPerQuarter));

            var start = QuarterKey.Of(StartUtc);
            double depreciation = _assets.Sum(a => a.QuarterlyDepreciation);
            double interest = _loans.Sum(l => l.BalanceMillions * l.AnnualRatePercent / 400);
            double debt = Debt;
            double assetsNow = AssetsBookValue;

            // Build the quarters newest first, walking cash backwards from today's balance.
            var built = new List<QuarterReport>();
            double cashEnd = Cash;
            var key = start;
            for (int k = 1; k <= quarters; k++)
            {
                key = key.Previous;
                double scale = System.Math.Pow(growthPerQuarter, -k);
                var report = new QuarterReport(key, 0) { IsOpen = false, IsEstimate = true };
                foreach (var item in _recurring)
                {
                    bool grows = LedgerCategoryInfo.Kind(item.Category) == LedgerKind.Revenue || LedgerCategoryInfo.Kind(item.Category) == LedgerKind.Cost;
                    report.Add(item.Category, item.SignedMonthlyMillions * 3 * (grows ? scale : 1));
                }
                if (depreciation > 0) report.Add(LedgerCategory.Depreciation, -depreciation);
                if (interest > 0) report.Add(LedgerCategory.Interest, -interest);

                report.CashEnd = cashEnd;
                report.CashStart = cashEnd - report.CashChange;
                report.DebtEnd = debt;
                report.AssetsEnd = assetsNow + depreciation * (k - 1);
                report.NetWorthEnd = report.CashEnd + report.AssetsEnd - debt;
                report.ValuationEnd = System.Math.Max(0, report.NetWorthEnd) + MarketPremiumMillions + RevenueMultiple * report.Revenue * 4;
                built.Add(report);
                cashEnd = report.CashStart;
            }

            built.Reverse();
            _reports.AddRange(built);

            foreach (var report in built)
            {
                for (int m = 0; m < 3; m++)
                {
                    // Points at the quarter's start and the next two month ends; its own end is the next
                    // quarter's start, or the game start, which MarkStart records.
                    DateTime t = report.Quarter.StartUtc.AddMonths(m);
                    double f = m / 3.0;
                    double cash = report.CashStart + (report.CashEnd - report.CashStart) * f;
                    double assets = report.AssetsEnd + depreciation * (1 - f);
                    double netWorth = cash + assets - debt;
                    double valuation = System.Math.Max(0, netWorth) + MarketPremiumMillions + RevenueMultiple * report.Revenue * 4;
                    _history.Add(new MonthPoint(t, cash, debt, netWorth, valuation, true));
                }
            }
        }

        // ----- Saving ----------------------------------------------------------------------------------

        internal int Seed => _seed;
        internal DateTime NextMonthUtc => _nextMonth;

        /// <summary>
        /// Puts the books back as they were saved. Monthly items are restored separately with
        /// <see cref="RestoreRecurring"/>, once the company has added its own (research salaries, upkeep).
        /// </summary>
        internal void Restore(DateTime nowUtc, double cash, DateTime nextMonthUtc, bool isPublic, double marketPremiumMillions,
            IEnumerable<LedgerEntry> entries, IEnumerable<CompanyAsset> assets, IEnumerable<Loan> loans, IEnumerable<Shareholder> capTable,
            IEnumerable<QuarterReport> reports, QuarterReport current, IEnumerable<MonthPoint> history)
        {
            NowUtc = nowUtc;
            Cash = cash;
            _nextMonth = nextMonthUtc;
            IsPublic = isPublic;
            MarketPremiumMillions = marketPremiumMillions;
            _entries.Clear();
            _entries.AddRange(entries);
            _assets.Clear();
            _assets.AddRange(assets);
            _loans.Clear();
            _loans.AddRange(loans);
            var holders = capTable.ToList();
            if (holders.Count > 0)
            {
                _capTable.Clear();
                _capTable.AddRange(holders);
            }
            _reports.Clear();
            _reports.AddRange(reports);
            if (current != null) _current = current;
            _history.Clear();
            _history.AddRange(history);
            Version++;
        }

        /// <summary>
        /// Restores the saved monthly items in their saved order. Items the company already has (research salaries,
        /// facility upkeep) are matched by name and updated rather than added twice.
        /// </summary>
        internal void RestoreRecurring(IEnumerable<(string name, LedgerCategory category, double monthlyMillions, DateTime startUtc)> saved)
        {
            var existing = new List<RecurringItem>(_recurring);
            var ordered = new List<RecurringItem>();
            foreach (var (name, category, monthly, startUtc) in saved)
            {
                var item = existing.FirstOrDefault(r => r.Name == name && r.Category == category);
                if (item != null) existing.Remove(item);
                else item = new RecurringItem(name, category, monthly);
                item.MonthlyMillions = monthly;
                item.StartUtc = startUtc;
                ordered.Add(item);
            }
            ordered.AddRange(existing);
            _recurring.Clear();
            _recurring.AddRange(ordered);
            Version++;
        }

        // ----- Helpers -------------------------------------------------------------------------------

        /// <summary>Share of [from, to) during which something that started at <paramref name="since"/> was active.</summary>
        private static double Fraction(DateTime since, DateTime from, DateTime to)
        {
            if (since >= to) return 0;
            if (since <= from) return 1;
            return (to - since).TotalSeconds / (to - from).TotalSeconds;
        }

        private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

        /// <summary>Rounds down to two significant figures, so offers read as round numbers.</summary>
        private static double RoundDown(double value)
        {
            if (value <= 0) return 0;
            double magnitude = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(value)) - 1);
            return System.Math.Floor(value / magnitude) * magnitude;
        }
    }
}
