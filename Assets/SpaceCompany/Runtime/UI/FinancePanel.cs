using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The company's finances: headline numbers and charts, quarterly reports, the balance sheet,
    /// loans, and investors.
    /// </summary>
    public sealed class FinancePanel : HudPart
    {
        private enum Tab
        {
            Overview,
            Reports,
            BalanceSheet,
            Loans,
            Investors,
        }

        private static readonly (Tab tab, string name)[] Tabs =
        {
            (Tab.Overview, "Overview"),
            (Tab.Reports, "Quarterly reports"),
            (Tab.BalanceSheet, "Balance sheet"),
            (Tab.Loans, "Loans"),
            (Tab.Investors, "Investors"),
        };

        /// <summary>Closed quarters shown in the charts and report table, besides the one in progress.</summary>
        private const int QuartersShown = 8;
        private const int ReportColumns = 4;

        private readonly Label _subtitle;
        private readonly List<(Tab tab, Button button)> _tabButtons = new List<(Tab, Button)>();
        private readonly ScrollView _content;
        private Tab _tab = Tab.Overview;
        private int _builtVersion = -1;
        private Tab _builtTab;
        private CompanyFinances _builtFor;

        public FinancePanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "finance"))
        {
            Ui.Header(Root, "Finances", () => Visible = false, Core.Graphics.UiIcon.Finances);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);

            var tabs = Ui.Element("tabs");
            foreach (var (tab, name) in Tabs)
            {
                var t = tab;
                var button = Ui.Button(name, () => _tab = t, "btn--tab");
                _tabButtons.Add((tab, button));
                tabs.Add(button);
            }
            Root.Add(tabs);

            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("finance-content");
            Root.Add(_content);
            Visible = false;
        }

        private CompanyFinances Books => Game.Company.Finances;

        public override void Refresh()
        {
            if (!Visible) return;
            var books = Books;
            foreach (var (tab, button) in _tabButtons) Ui.SetClass(button, "btn--active", tab == _tab);

            var profile = Game.Company.Profile;
            string kind = books.IsPublic ? "Listed on the stock market" : "Privately owned";
            string note = Game.Company.PresetId != null ? "  \u00b7  Starting figures are rough game estimates, not real financial data." : "";
            Ui.SetText(_subtitle, $"{Game.Company.Name}  \u00b7  {kind}  \u00b7  {books.NowUtc:d MMM yyyy}{note}");

            if (books == _builtFor && books.Version == _builtVersion && _tab == _builtTab) return;
            _builtFor = books;
            _builtVersion = books.Version;
            _builtTab = _tab;
            _content.Clear();
            switch (_tab)
            {
                case Tab.Overview: BuildOverview(books); break;
                case Tab.Reports: BuildReports(books); break;
                case Tab.BalanceSheet: BuildBalanceSheet(books); break;
                case Tab.Loans: BuildLoans(books); break;
                case Tab.Investors: BuildInvestors(books); break;
            }
        }

        // ----- Overview ------------------------------------------------------------------------------

        private void BuildOverview(CompanyFinances books)
        {
            if (books.IsOverdrawn)
            {
                var alert = Ui.Row("finance-alert");
                alert.Add(Ui.Label("!", "finance-alert-icon"));
                alert.Add(Ui.Label($"Overdrawn: the bank charges {CompanyFinances.OverdraftMonthlyRatePercent}% a month on negative cash. " +
                                   "Take a loan or sell shares.", "finance-alert-text"));
                _content.Add(alert);
            }

            var last = books.Reports.Count > 0 ? books.Reports[books.Reports.Count - 1] : null;
            string since = last != null ? "vs end of " + last.Quarter.ShortLabel : "";
            var tiles = Ui.Row("tile-grid");
            tiles.Add(Tile("Cash", Format.Money(books.Cash), last, books.Cash - (last?.CashEnd ?? 0), since, true));
            tiles.Add(Tile("Debt", Format.Money(books.Debt), last, books.Debt - (last?.DebtEnd ?? 0), since, false));
            tiles.Add(Tile("Net worth", Format.Money(books.NetWorth), last, books.NetWorth - (last?.NetWorthEnd ?? 0), since, true));
            tiles.Add(Tile("Valuation", Format.Money(books.Valuation), last, books.Valuation - (last?.ValuationEnd ?? 0), since, true));
            tiles.Add(TextTile("Your stake", Format.Percent(books.PlayerStakePercent),
                books.CapTable.Count == 1 ? "sole owner" : $"{books.CapTable.Count} owners in all"));
            var rating = books.Rating;
            tiles.Add(TextTile("Credit rating", rating.ToString(),
                $"{CreditRatingInfo.Describe(rating)}, about {CreditRatingInfo.AnnualRatePercent(rating):0.#}%"));
            _content.Add(tiles);

            // Revenue and costs per quarter
            var revenue = new ChartSeries("Revenue", ChartPalette.Blue);
            var costs = new ChartSeries("Costs", ChartPalette.Orange);
            var groups = new List<BarGroup>();
            foreach (var r in RecentReports(books))
            {
                var g = new BarGroup
                {
                    Label = r.IsOpen ? "so far" : r.Quarter.ShortLabel,
                    Title = r.IsOpen ? r.Label + " so far" : r.IsEstimate ? r.Label + " (estimate)" : r.Label,
                    Faded = r.IsOpen,
                    Values = new[] { r.Revenue, r.TotalCosts },
                };
                g.Extra.Add(("Net income", Format.Change(r.NetIncome)));
                groups.Add(g);
            }
            var current = books.CurrentQuarter;
            var barCard = ChartCard("Revenue and costs by quarter",
                $"{current.Label} so far: revenue {Format.Money(current.Revenue)}, costs {Format.Money(current.TotalCosts)}, net income {Format.Change(current.NetIncome)}.",
                new[] { revenue, costs });
            var bars = new BarChart();
            bars.AddToClassList("chart--bars");
            bars.SetData(groups, new[] { revenue, costs });
            barCard.Add(bars);
            _content.Add(barCard);

            // Cash and net worth over time
            var cash = new ChartSeries("Cash", ChartPalette.Aqua);
            var netWorth = new ChartSeries("Net worth", ChartPalette.Yellow);
            var history = books.History.Skip(System.Math.Max(0, books.History.Count - 37)).ToList();
            var xLabels = new List<string>();
            var titles = new List<string>();
            int estimates = 0;
            foreach (var point in history)
            {
                cash.Values.Add(point.Cash);
                netWorth.Values.Add(point.NetWorth);
                xLabels.Add(point.Utc.Month == 1 || history.Count <= 13 && point.Utc.Month % 3 == 1 ? point.Utc.ToString("MMM yyyy") : null);
                titles.Add(point.Utc.ToString("d MMM yyyy") + (point.IsEstimate ? " (estimate)" : ""));
                if (point.IsEstimate) estimates++;
            }
            if (history.Count > 0 && history[history.Count - 1].Utc < books.NowUtc)
            {
                cash.Values.Add(books.Cash);
                netWorth.Values.Add(books.NetWorth);
                xLabels.Add(null);
                titles.Add("Today");
            }
            var lineCard = ChartCard("Cash and net worth by month", "Net worth is cash plus the book value of assets and unlaunched satellites, minus debt.", new[] { cash, netWorth });
            var lines = new LineChart();
            lines.AddToClassList("chart--lines");
            lines.SetData(new[] { cash, netWorth }, xLabels, titles, estimates > 0 ? estimates + 1 : 0);
            lineCard.Add(lines);
            if (cash.Values.Count < 2) lineCard.Add(Ui.Label("The chart fills in as months go by.", "muted", "chart-empty"));
            _content.Add(lineCard);

            if (books.Reports.Any(r => r.IsEstimate))
            {
                _content.Add(Ui.Label("Quarters before the game starts are rough estimates based on public reporting.", "muted", "finance-footnote"));
            }
        }

        private static IEnumerable<QuarterReport> RecentReports(CompanyFinances books)
        {
            foreach (var r in books.Reports.Skip(System.Math.Max(0, books.Reports.Count - QuartersShown))) yield return r;
            yield return books.CurrentQuarter;
        }

        private static VisualElement Tile(string name, string value, QuarterReport last, double change, string since, bool upIsGood)
        {
            var tile = Ui.Element("stat-tile");
            tile.Add(Ui.Label(name, "stat-tile-label"));
            tile.Add(Ui.Label(value, "stat-tile-value"));
            if (last == null || System.Math.Abs(change) < 0.05)
            {
                tile.Add(Ui.Label(last == null ? "first quarter" : "no change " + since, "stat-tile-delta"));
            }
            else
            {
                var delta = Ui.Label($"{Format.Change(change)} {since}", "stat-tile-delta");
                delta.AddToClassList((change > 0) == upIsGood ? "delta--good" : "delta--bad");
                tile.Add(delta);
            }
            return tile;
        }

        private static VisualElement TextTile(string name, string value, string detail)
        {
            var tile = Ui.Element("stat-tile");
            tile.Add(Ui.Label(name, "stat-tile-label"));
            tile.Add(Ui.Label(value, "stat-tile-value"));
            tile.Add(Ui.Label(detail, "stat-tile-delta"));
            return tile;
        }

        private static VisualElement ChartCard(string title, string caption, IEnumerable<ChartSeries> series)
        {
            var card = Ui.Element("chart-card");
            var header = Ui.Row("chart-card-header");
            header.Add(Ui.Label(title, "chart-title"));
            header.Add(Ui.Element("spacer"));
            header.Add(ChartParts.Legend(series));
            card.Add(header);
            card.Add(Ui.Label(caption, "muted", "chart-caption"));
            return card;
        }

        // ----- Quarterly reports ---------------------------------------------------------------------

        private void BuildReports(CompanyFinances books)
        {
            var columns = books.Reports.Skip(System.Math.Max(0, books.Reports.Count - ReportColumns)).ToList();
            columns.Add(books.CurrentQuarter);

            var table = Ui.Element("report-table");
            var head = Ui.Row("report-row", "report-row--head");
            head.Add(Ui.Label("", "report-name"));
            foreach (var r in columns)
            {
                string label = r.IsOpen ? r.Quarter.ShortLabel + " so far" : r.IsEstimate ? r.Quarter.ShortLabel + " est." : r.Quarter.ShortLabel;
                head.Add(Ui.Label(label, "report-cell"));
            }
            table.Add(head);

            Section(table, "REVENUE");
            foreach (var c in LedgerCategoryInfo.All.Where(c => LedgerCategoryInfo.Kind(c) == LedgerKind.Revenue))
            {
                if (columns.Any(r => System.Math.Abs(r.Total(c)) > 1e-6)) Row(table, LedgerCategoryInfo.Label(c), columns, r => r.Total(c));
            }
            Row(table, "Total revenue", columns, r => r.Revenue, "report-row--total");

            Section(table, "COSTS");
            foreach (var c in LedgerCategoryInfo.All.Where(c => LedgerCategoryInfo.Kind(c) == LedgerKind.Cost))
            {
                if (columns.Any(r => System.Math.Abs(r.Total(c)) > 1e-6)) Row(table, LedgerCategoryInfo.Label(c), columns, r => -r.Total(c));
            }
            Row(table, "Total costs", columns, r => r.TotalCosts, "report-row--total");
            Row(table, "Net income", columns, r => r.NetIncome, "report-row--result");

            Section(table, "CASH FLOW");
            Row(table, "From operations", columns, r => r.OperatingCashFlow);
            Row(table, "From investing", columns, r => r.InvestingCashFlow);
            Row(table, "From financing", columns, r => r.FinancingCashFlow);
            Row(table, "Cash at end", columns, r => r.IsOpen ? books.Cash : r.CashEnd, "report-row--total");
            _content.Add(table);
            _content.Add(Ui.Label("Costs are shown as positive amounts. Depreciation lowers profit but no cash leaves the company. " +
                                  "Buying satellites counts as investing, not as a cost.", "muted", "finance-footnote"));

            _content.Add(Ui.Label("EVERY MONTH", "section"));
            var monthly = Ui.Element("stage-card");
            foreach (var item in books.Recurring)
            {
                AddStat(monthly, item.Name, $"{Format.Change(item.SignedMonthlyMillions)} a month");
            }
            var earning = books.Assets.Where(a => !a.IsRetired && a.MonthlyRevenueMillions > 0).ToList();
            if (earning.Count > 0)
            {
                AddStat(monthly, earning.Count == 1 ? "1 satellite in service" : $"{earning.Count} satellites in service",
                    $"{Format.Change(earning.Sum(a => a.MonthlyRevenueMillions))} a month");
            }
            if (books.Recurring.Count == 0 && earning.Count == 0) monthly.Add(Ui.Label("Nothing yet.", "muted"));
            _content.Add(monthly);

            _content.Add(Ui.Label("RECENT TRANSACTIONS", "section"));
            var recent = Ui.Element("stage-card");
            var entries = books.Entries;
            int shown = 0;
            for (int i = entries.Count - 1; i >= 0 && shown < 12; i--, shown++)
            {
                var e = entries[i];
                var row = Ui.Row("transaction-row");
                row.Add(Ui.Label(e.Utc.ToString("d MMM yyyy"), "muted", "transaction-date"));
                row.Add(Ui.Label(string.IsNullOrEmpty(e.Note) ? LedgerCategoryInfo.Label(e.Category) : e.Note, "transaction-note"));
                row.Add(Ui.Label(LedgerCategoryInfo.Label(e.Category), "muted", "transaction-category"));
                row.Add(Ui.Label(Format.Change(e.AmountMillions), "transaction-amount"));
                recent.Add(row);
            }
            if (shown == 0) recent.Add(Ui.Label("No transactions yet. Monthly items are booked at the end of each month.", "muted"));
            _content.Add(recent);
        }

        private static void Section(VisualElement table, string name)
        {
            var row = Ui.Row("report-row", "report-row--section");
            row.Add(Ui.Label(name, "section"));
            table.Add(row);
        }

        private static void Row(VisualElement table, string name, List<QuarterReport> columns, Func<QuarterReport, double> value,
            string extraClass = null)
        {
            var row = Ui.Row("report-row");
            if (extraClass != null) row.AddToClassList(extraClass);
            row.Add(Ui.Label(name, "report-name"));
            foreach (var r in columns)
            {
                double v = value(r);
                var cell = Ui.Label(System.Math.Abs(v) < 0.005 ? "-" : Format.Money(v), "report-cell");
                if (r.IsOpen) cell.AddToClassList("report-cell--open");
                row.Add(cell);
            }
            table.Add(row);
        }

        private static void AddStat(VisualElement parent, string name, string value) => Ui.Stat(parent, name).text = value;

        // ----- Balance sheet -------------------------------------------------------------------------

        private void BuildBalanceSheet(CompanyFinances books)
        {
            var columns = Ui.Row("balance-columns");

            var assets = Ui.Element("stage-card", "balance-column");
            assets.Add(Ui.Label("WHAT THE COMPANY OWNS", "section"));
            AddStat(assets, "Cash", Format.Money(books.Cash));
            if (books.InventoryMillions > 0.005)
            {
                var row = Ui.Element("asset-row");
                var top = Ui.Element("stat-row");
                top.Add(Ui.Label("Satellites built or on order", "stat-name"));
                top.Add(Ui.Label(Format.Money(books.InventoryMillions), "stat-value"));
                row.Add(top);
                row.Add(Ui.Label("Paid for, not yet launched: they go on the books as satellites when they reach orbit.", "muted", "asset-detail"));
                assets.Add(row);
            }
            foreach (var asset in books.Assets.Where(a => !a.IsRetired).OrderByDescending(a => a.BookValue))
            {
                var row = Ui.Element("asset-row");
                var top = Ui.Element("stat-row");
                top.Add(Ui.Label(asset.Name, "stat-name"));
                top.Add(Ui.Label(Format.Money(asset.BookValue), "stat-value"));
                row.Add(top);
                double yearsLeft = System.Math.Max(0, (asset.EndOfLifeUtc - books.NowUtc).TotalDays / 365.25);
                string detail = $"{CompanyAsset.KindLabel(asset.Kind)}  \u00b7  cost {Format.Money(asset.CostMillions)}  \u00b7  {yearsLeft:0.#} years of life left";
                if (asset.MonthlyRevenueMillions > 0) detail += $"  \u00b7  earns {Format.Money(asset.MonthlyRevenueMillions)} a month";
                row.Add(Ui.Label(detail, "muted", "asset-detail"));
                assets.Add(row);
            }
            int retired = books.Assets.Count(a => a.IsRetired);
            if (retired > 0) assets.Add(Ui.Label($"{retired} fully written-off asset(s) not shown.", "muted", "asset-detail"));
            var totalAssets = Ui.Element("stat-row", "stat-row--total");
            totalAssets.Add(Ui.Label("Total", "stat-name"));
            totalAssets.Add(Ui.Label(Format.Money(books.Cash + books.AssetsBookValue + books.InventoryMillions), "stat-value"));
            assets.Add(totalAssets);
            columns.Add(assets);

            var owes = Ui.Element("stage-card", "balance-column");
            owes.Add(Ui.Label("WHAT IT OWES", "section"));
            if (books.Loans.Count == 0) owes.Add(Ui.Label("No debt.", "muted"));
            foreach (var loan in books.Loans) AddStat(owes, loan.Lender + " loan", Format.Money(loan.BalanceMillions));
            var totalDebt = Ui.Element("stat-row", "stat-row--total");
            totalDebt.Add(Ui.Label("Total debt", "stat-name"));
            totalDebt.Add(Ui.Label(Format.Money(books.Debt), "stat-value"));
            owes.Add(totalDebt);

            owes.Add(Ui.Label("NET WORTH", "section"));
            var net = Ui.Element("stat-row", "stat-row--total");
            net.Add(Ui.Label("Owned minus owed", "stat-name"));
            net.Add(Ui.Label(Format.Money(books.NetWorth), "stat-value"));
            owes.Add(net);
            owes.Add(Ui.Label($"Investors value the company at {Format.Money(books.Valuation)}: net worth, plus {CompanyFinances.RevenueMultiple:0} years of revenue " +
                              $"({Format.Money(books.AnnualRevenue)} a year) and {Format.Money(books.MarketPremiumMillions)} for its name, technology and track record, " +
                              $"times investors' mood ({books.Sentiment:0.00}×). The mood rises with revenue growth and R&D spending, and drops at once when R&D is cut.",
                "muted", "finance-note"));
            columns.Add(owes);
            _content.Add(columns);
        }

        // ----- Loans ---------------------------------------------------------------------------------

        private void BuildLoans(CompanyFinances books)
        {
            var rating = books.Rating;
            var card = Ui.Row("stage-card", "rating-card");
            card.Add(Ui.Label(rating.ToString(), "rating-letter"));
            var text = Ui.Element("rating-text");
            text.Add(Ui.Label($"{CreditRatingInfo.Describe(rating)} credit, borrowing from about {CreditRatingInfo.AnnualRatePercent(rating):0.#}% a year", "stat-tile-value-small"));
            text.Add(Ui.Label($"Debt {Format.Money(books.Debt)} of {Format.Money(books.BorrowingCapacity)} that lenders will accept. " +
                              "Lenders look at net worth, revenue, profit and existing debt; bigger loans worsen the rating.", "muted", "finance-note"));
            card.Add(text);
            _content.Add(card);

            _content.Add(Ui.Label("YOUR LOANS", "section"));
            if (books.Loans.Count == 0) _content.Add(Ui.Label("No loans.", "muted"));
            foreach (var loan in books.Loans)
            {
                var row = Ui.Row("stage-card", "offer-row");
                var info = Ui.Element("offer-info");
                info.Add(Ui.Label($"{loan.Lender}: {Format.Money(loan.BalanceMillions)} left of {Format.Money(loan.PrincipalMillions)}", "offer-title"));
                info.Add(Ui.Label($"{loan.AnnualRatePercent:0.##}% a year  \u00b7  {Format.Money(loan.QuarterlyPaymentMillions)} per quarter  \u00b7  {loan.QuartersLeft} quarters left", "muted"));
                row.Add(info);
                var l = loan;
                var repay = Ui.Button($"Repay {Format.Money(loan.BalanceMillions)}", () => Repay(l), "btn--small");
                repay.SetEnabled(books.CanRepay(loan));
                row.Add(repay);
                _content.Add(row);
            }

            _content.Add(Ui.Label("OFFERS", "section"));
            if (books.LoanOffers.Count == 0)
            {
                _content.Add(Ui.Label("No lender will offer more right now. Grow revenue, turn a profit or pay down debt.", "muted"));
            }
            foreach (var offer in books.LoanOffers)
            {
                var row = Ui.Row("stage-card", "offer-row");
                var info = Ui.Element("offer-info");
                info.Add(Ui.Label($"{Format.Money(offer.AmountMillions)} from {offer.Lender}", "offer-title"));
                info.Add(Ui.Label($"{offer.AnnualRatePercent:0.##}% a year over {offer.TermQuarters / 4.0:0.#} years  \u00b7  {Format.Money(offer.QuarterlyPaymentMillions)} per quarter  \u00b7  " +
                                  $"{Format.Money(offer.TotalInterestMillions)} interest in all  \u00b7  rating afterwards {offer.RatingAfter}", "muted"));
                row.Add(info);
                var o = offer;
                row.Add(Ui.Button("Take loan", () => TakeLoan(o), "btn--primary", "btn--small"));
                _content.Add(row);
            }
            _content.Add(Ui.Label("Instalments of interest and principal are paid at the end of each quarter. You can repay early with no penalty.",
                "muted", "finance-footnote"));
        }

        private void TakeLoan(LoanOffer offer)
        {
            try
            {
                Books.TakeLoan(offer);
                Hud.Status.Toast($"Borrowed {Format.Money(offer.AmountMillions)} from {offer.Lender}.");
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
        }

        private void Repay(Loan loan)
        {
            try
            {
                double amount = loan.BalanceMillions;
                Books.RepayLoan(loan);
                Hud.Status.Toast($"Repaid {Format.Money(amount)} to {loan.Lender}.");
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
        }

        // ----- Investors -----------------------------------------------------------------------------

        private void BuildInvestors(CompanyFinances books)
        {
            var tiles = Ui.Row("tile-grid");
            tiles.Add(TextTile("Valuation", Format.Money(books.Valuation), books.IsPublic ? "market value" : "what investors would pay"));
            tiles.Add(TextTile("Your stake", Format.Percent(books.PlayerStakePercent), $"worth {Format.Money(books.Valuation * books.PlayerStakePercent / 100)}"));
            var pe = books.PriceEarnings;
            tiles.Add(TextTile("P/E", pe is double p ? p.ToString("0.0") : "n/a",
                pe != null ? "value over a year's earnings" : "no earnings over the last year"));
            tiles.Add(TextTile("Investors' mood", $"{books.Sentiment:0.00}×",
                $"growth {books.RevenueGrowth * 100:0}%, R&D {Math.Min(999, books.ResearchShare * 100):0}% of revenue"));
            tiles.Add(TextTile("Raised so far", Format.Money(books.Reports.Sum(r => r.Total(LedgerCategory.EquityRaised)) + books.CurrentQuarter.Total(LedgerCategory.EquityRaised)),
                "since the game started"));
            _content.Add(tiles);

            _content.Add(Ui.Label("WHO OWNS THE COMPANY", "section"));
            var owners = Ui.Element("stage-card");
            foreach (var holder in books.CapTable.OrderByDescending(h => h.Percent))
            {
                var row = Ui.Row("owner-row");
                row.Add(Ui.Label(holder.Name, holder.IsPlayer ? "owner-name--you" : "owner-name"));
                var track = Ui.Element("owner-track");
                var fill = Ui.Element("owner-fill");
                if (holder.IsPlayer) fill.AddToClassList("owner-fill--you");
                fill.style.width = Length.Percent((float)holder.Percent);
                track.Add(fill);
                row.Add(track);
                row.Add(Ui.Label(Format.Percent(holder.Percent), "owner-percent"));
                owners.Add(row);
            }
            _content.Add(owners);
            if (books.PlayerStakePercent < 50)
            {
                _content.Add(Ui.Label("Outside investors own most of the company.", "muted", "finance-footnote"));
            }

            _content.Add(Ui.Label(books.IsPublic ? "SELL NEW SHARES" : "INVESTOR OFFERS", "section"));
            if (books.EquityOffers.Count == 0) _content.Add(Ui.Label("No offers right now.", "muted"));
            foreach (var offer in books.EquityOffers)
            {
                var row = Ui.Row("stage-card", "offer-row");
                var info = Ui.Element("offer-info");
                info.Add(Ui.Label(books.IsPublic
                    ? $"Sell {Format.Percent(offer.Percent)} in new shares for {Format.Money(offer.AmountMillions)}"
                    : $"{offer.Investor}: {Format.Money(offer.AmountMillions)} for {Format.Percent(offer.Percent)}", "offer-title"));
                double after = books.PlayerStakePercent * (1 - offer.Percent / 100);
                info.Add(Ui.Label($"Values the company at {Format.Money(offer.PreMoneyValuationMillions)} before the money  \u00b7  your stake afterwards {Format.Percent(after)}", "muted"));
                row.Add(info);
                var o = offer;
                row.Add(Ui.Button(books.IsPublic ? "Sell shares" : "Accept", () => AcceptEquity(o), "btn--primary", "btn--small"));
                _content.Add(row);
            }
            _content.Add(Ui.Label("Selling shares brings in cash that never has to be paid back, but every owner's share shrinks. Offers change each quarter.",
                "muted", "finance-footnote"));
        }

        private void AcceptEquity(EquityOffer offer)
        {
            try
            {
                Books.AcceptEquity(offer);
                Hud.Status.Toast($"Raised {Format.Money(offer.AmountMillions)} for {Format.Percent(offer.Percent)} of the company.");
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
        }
    }
}
