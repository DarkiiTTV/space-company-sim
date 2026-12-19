using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Every company in the game with its market value, revenue, earnings and P/E, yours included. Pick one to see what
    /// buying it would bring, and buy it.
    /// </summary>
    public sealed class CompaniesPanel : HudPart
    {
        private static readonly string[] Columns = { "Company", "Business", "Market value", "Revenue (year)", "Earnings (year)", "P/E", "R&D", "Growth" };

        /// <summary>Real seconds between rebuilds while the game runs (the figures change every few game days).</summary>
        private const float RebuildSeconds = 1f;

        private readonly VisualElement _you;
        private readonly Label _youValue, _youValueNote, _pe, _peNote, _mood, _moodNote, _cash, _cashNote;
        private readonly ScrollView _content;
        private readonly Dictionary<string, Texture2D> _logos = new Dictionary<string, Texture2D>();
        private string _selected;
        private string _confirming;
        private string _message;
        private string _builtKey;
        private float _builtAt = float.NegativeInfinity;

        public CompaniesPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "companies"))
        {
            Ui.Header(Root, "Companies", () => Visible = false, Core.Graphics.UiIcon.Companies);
            Root.Add(Ui.Label("What every company is worth, and what it earned over the last year. Investors pay more for fast growth " +
                              "and heavy R&D, and mark a company down the moment it cuts back. Pick a company to see what buying it brings.",
                "subtitle", "wrap"));

            _you = Ui.Row("standing-strip");
            Tile(_you, "YOUR MARKET VALUE", out _youValue, out _youValueNote);
            Tile(_you, "YOUR P/E", out _pe, out _peNote);
            Tile(_you, "INVESTORS' MOOD", out _mood, out _moodNote);
            Tile(_you, "CASH TO BUY WITH", out _cash, out _cashNote);
            Root.Add(_you);

            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("companies-content");
            Root.Add(_content);
            Visible = false;
        }

        private static void Tile(VisualElement parent, string caption, out Label value, out Label note)
        {
            var tile = Ui.Element("standing-tile");
            tile.Add(Ui.Label(caption, "standing-caption"));
            value = Ui.Label("", "standing-value");
            tile.Add(value);
            note = Ui.Label("", "standing-note");
            tile.Add(note);
            parent.Add(tile);
        }

        public override bool Visible
        {
            get => base.Visible;
            set
            {
                if (!value)
                {
                    _confirming = null;
                    _message = null;
                }
                base.Visible = value;
            }
        }

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            var market = Game.Market;
            var books = Game.Company.Finances;
            RefreshYou(books);

            if (_selected != null && market.Rivals.All(r => r.Id != _selected)) _selected = null;
            // Rebuild at once after a click; otherwise when the figures move, at most once a second so buttons stay put.
            string key = $"{Game.Session}|{_selected}|{_confirming}|{_message}|{market.Acquisitions.Count}|{market.Rivals.Count}";
            string figures = $"{market.Version}|{books.Version}";
            if (key == _builtKey && (figures == _builtFigures || Time.unscaledTime - _builtAt < RebuildSeconds)) return;
            _builtKey = key;
            _builtFigures = figures;
            _builtAt = Time.unscaledTime;
            Build(market);
        }

        private string _builtFigures;

        private void RefreshYou(CompanyFinances books)
        {
            Ui.SetText(_youValue, Format.Money(books.Valuation));
            Ui.SetText(_youValueNote, books.IsPublic ? "Listed on the stock market." : "What investors would pay (you're not listed).");
            var pe = books.PriceEarnings;
            Ui.SetText(_pe, pe is double p ? $"{p:0.0}" : "n/a");
            Ui.SetText(_peNote, pe != null
                ? $"Value over a year's earnings of {Format.Money(books.AnnualNetIncome)}."
                : books.AnnualNetIncome < 0 ? $"Losing {Format.Money(-books.AnnualNetIncome)} a year." : "No earnings yet.");
            Ui.SetText(_mood, $"{books.Sentiment:0.00}\u00d7");
            Ui.SetText(_moodNote, MoodNote(books));
            Ui.SetText(_cash, Format.Money(books.Cash));
            Ui.SetText(_cashNote, "Borrow or sell shares in Finances for more.");
        }

        /// <summary>Why investors feel as they do, in a few words.</summary>
        private static string MoodNote(CompanyFinances books)
        {
            var parts = new List<string>
            {
                $"growth {Signed(books.RevenueGrowth * 100)}%",
                $"R&D {Percent(books.ResearchShare)} of revenue",
            };
            double trend = books.ResearchTrendFactor;
            if (trend < 0.97) parts.Add("R&D cut: marked down");
            else if (trend > 1.03) parts.Add("R&D rising");
            return string.Join(", ", parts) + ".";
        }

        private static string Signed(double v) => (v >= 0 ? "+" : "") + v.ToString("0");

        private static string Percent(double share) => share >= 10 ? ">999%" : $"{share * 100:0}%";

        // ----- The list -------------------------------------------------------------------------------

        private void Build(ContractMarket market)
        {
            _content.Clear();
            var table = Ui.Element("co-table");
            var head = Ui.Row("co-row", "co-row--head");
            for (int i = 0; i < Columns.Length; i++) head.Add(Ui.Label(Columns[i], "co-cell", Column(i)));
            table.Add(head);

            var company = Game.Company;
            var rows = new List<(double cap, VisualElement row)>();
            var you = Row(Game.LogoTexture, company.Name + " (you)", company.Profile?.HqCountry ?? "", company.FocusInfo.Name, company.Finances,
                true, ContractMarket.PlayerId);
            rows.Add((company.Finances.Valuation, you));
            foreach (var rival in market.Rivals)
            {
                rows.Add((rival.MarketCapMillions, Row(LogoFor(rival), rival.Name, rival.Country, rival.Kind, rival.Books, false, rival.Id)));
            }
            foreach (var (_, row) in rows.OrderByDescending(r => r.cap)) table.Add(row);
            _content.Add(table);

            var selected = market.Rivals.FirstOrDefault(r => r.Id == _selected);
            if (selected != null) _content.Add(Detail(market, selected));
            else if (_selected == null)
            {
                _content.Add(Ui.Label("Pick a company to see what it owns and what buying it would bring.", "muted", "co-hint"));
            }

            if (market.Acquisitions.Count > 0)
            {
                _content.Add(Ui.Label("COMPANIES YOU BOUGHT", "section"));
                foreach (var a in market.Acquisitions)
                {
                    _content.Add(Ui.Label($"{a.CompanyName}: bought {a.Utc:d MMM yyyy} for {Format.Money(a.PriceMillions)}.", "muted"));
                }
            }
            _content.Add(Ui.Label("Market value is net worth plus what investors pay for revenue, brand and technology; P/E is that value over a " +
                                  "year's earnings. All figures are rough game estimates, not real financial data.", "muted", "finance-footnote"));
        }

        private VisualElement Row(Texture logo, string name, string country, string kind, CompanyFinances books, bool you, string id)
        {
            var row = Ui.Row("co-row");
            Ui.SetClass(row, "co-row--you", you);
            Ui.SetClass(row, "co-row--selected", id == _selected);
            if (!you)
            {
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    _selected = _selected == id ? null : id;
                    _confirming = null;
                    _message = null;
                });
            }

            var nameCell = Ui.Row("co-cell", Column(0), "rival-name-cell");
            var image = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("rival-logo");
            nameCell.Add(image);
            var text = Ui.Element("rival-name-text");
            text.Add(Ui.Label(name, "rival-name"));
            text.Add(Ui.Label(country + (books != null && books.IsPublic ? "  \u00b7  listed" : ""), "muted", "rival-country"));
            nameCell.Add(text);
            row.Add(nameCell);
            row.Add(Ui.Label(kind, "co-cell", Column(1), "wrap", "muted"));
            if (books == null) return row;

            row.Add(Ui.Label(Format.Money(books.Valuation), "co-cell", Column(2), "co-number"));
            row.Add(Ui.Label(Format.Money(books.AnnualRevenue), "co-cell", Column(3), "co-number"));
            double earnings = books.AnnualNetIncome;
            row.Add(Ui.Label(Format.Money(earnings), "co-cell", Column(4), "co-number", earnings >= 0 ? "co-up" : "co-down"));
            var pe = books.PriceEarnings;
            row.Add(Ui.Label(pe is double p ? (p >= 1000 ? ">999" : p.ToString("0.0")) : "loss", "co-cell", Column(5), "co-number",
                pe == null ? "co-down" : "co-plain"));
            row.Add(Ui.Label(Percent(books.ResearchShare), "co-cell", Column(6), "co-number", "co-plain"));
            double growth = books.RevenueGrowth;
            row.Add(Ui.Label($"{Signed(growth * 100)}%", "co-cell", Column(7), "co-number", growth >= 0 ? "co-up" : "co-down"));
            return row;
        }

        // ----- What a company brings ---------------------------------------------------------------------

        private VisualElement Detail(ContractMarket market, RivalCompany rival)
        {
            var books = rival.Books;
            var card = Ui.Element("co-detail");

            var top = Ui.Row("co-detail-top");
            var image = new Image { image = LogoFor(rival), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("co-detail-logo");
            top.Add(image);
            var title = Ui.Element("co-detail-title");
            title.Add(Ui.Label(rival.Name, "co-detail-name"));
            title.Add(Ui.Label($"{rival.Kind}  \u00b7  {rival.Country}  \u00b7  reputation {rival.Reputation:0}", "muted"));
            title.Add(Ui.Label(rival.About, "wrap"));
            top.Add(title);
            card.Add(top);

            var columns = Ui.Row("co-detail-columns");

            var money = Ui.Element("co-detail-col");
            money.Add(Ui.Label("BOOKS", "section"));
            Stat(money, "Cash", Format.Money(books.Cash));
            Stat(money, "Debt", Format.Money(books.Debt));
            Stat(money, "Net worth", Format.Money(books.NetWorth));
            Stat(money, "R&D", $"{Format.Money(books.ResearchRunRate / 12)} a month");
            Stat(money, "Investors' mood", $"{books.Sentiment:0.00}\u00d7");
            money.Add(Ui.Label(MoodNote(books), "muted", "wrap", "co-note"));
            columns.Add(money);

            // Who it buys from and sells to: engines, satellites and launches.
            var trade = market.TradeLines(rival).ToList();
            if (trade.Count > 0)
            {
                var trades = Ui.Element("co-detail-col");
                trades.Add(Ui.Label("BUYS AND SELLS", "section"));
                foreach (var line in trade) trades.Add(Ui.Label("\u2022  " + line, "wrap", "co-bring"));
                columns.Add(trades);
            }

            var brings = Ui.Element("co-detail-col");
            brings.Add(Ui.Label("BUYING IT BRINGS", "section"));
            foreach (var line in Brings(market, rival)) brings.Add(Ui.Label("\u2022  " + line, "wrap", "co-bring"));
            columns.Add(brings);
            card.Add(columns);

            double price = market.AcquisitionPrice(rival);
            var buy = Ui.Row("co-buy");
            var priceText = Ui.Element("co-price");
            priceText.Add(Ui.Label($"Price {Format.Money(price)}", "co-price-value"));
            priceText.Add(Ui.Label($"Market value plus a {ContractMarket.TakeoverPremium * 100:0}% takeover premium, paid in cash. " +
                                   $"Its {Format.Money(Math.Max(0, books.Cash))} of cash comes to you.", "muted", "wrap"));
            buy.Add(priceText);

            string problem = market.AcquireProblem(rival);
            if (_confirming == rival.Id && problem == null)
            {
                buy.Add(Ui.Button("Cancel", () => _confirming = null, "btn--small"));
                buy.Add(Ui.Button($"Yes, buy {rival.Name}", () => Buy(rival), "btn--primary"));
            }
            else
            {
                var button = Ui.Button($"Buy for {Format.Money(price)}", () =>
                {
                    _confirming = rival.Id;
                    _message = null;
                }, "btn--primary");
                button.SetEnabled(problem == null);
                buy.Add(button);
            }
            card.Add(buy);
            if (problem != null) card.Add(Ui.Label(problem, "warn"));
            else if (_confirming == rival.Id) card.Add(Ui.Label("This can't be undone: the company becomes part of yours.", "warn"));
            if (_message != null) card.Add(Ui.Label(_message, "warn"));
            return card;
        }

        private static void Stat(VisualElement parent, string name, string value)
        {
            var row = Ui.Element("stat-row");
            row.Add(Ui.Label(name, "stat-name"));
            row.Add(Ui.Label(value, "stat-value"));
            parent.Add(row);
        }

        /// <summary>What the player would get, in plain lines.</summary>
        private IEnumerable<string> Brings(ContractMarket market, RivalCompany rival)
        {
            var company = Game.Company;
            var books = rival.Books;
            double revenue = books.Recurring.Where(r => r.Category == LedgerCategory.ExistingBusinessRevenue).Sum(r => r.MonthlyMillions);
            if (revenue > 0) yield return $"Its business: about {Format.Money(revenue)} of revenue a month.";
            if (rival.Vehicles.Count > 0)
            {
                yield return (rival.Vehicles.Count == 1 ? "Its rocket: " : "Its rockets: ") + string.Join(", ", rival.Vehicles.Select(v => v.Name)) +
                             ", with its flight record.";
            }
            foreach (var (siteId, level) in rival.Pads)
            {
                var mine = company.Facilities.PadAt(siteId);
                string site = Core.World.LaunchSiteCatalog.Get(siteId)?.Name ?? siteId;
                if (mine == null) yield return $"A level {level} launch pad at {site}.";
                else if (mine.Level < level) yield return $"Your pad at {site} raised to level {level}.";
            }
            foreach (var pair in rival.Buildings)
            {
                var mine = company.Facilities.Get(pair.Key);
                int modules = pair.Value.Count(id => ModuleCatalog.Get(id) != null);
                string name = FacilityCatalog.Name(pair.Key).ToLowerInvariant();
                if (!mine.IsBuilt) yield return modules > 0 ? $"A {name} with {modules} module{(modules == 1 ? "" : "s")}." : $"A {name}.";
                else if (modules > 0) yield return $"Up to {modules} module{(modules == 1 ? "" : "s")} for your {name}.";
            }
            var newTech = rival.KnownTech.Where(id => TechTree.Exists(id) && !company.Research.Knows(id)).Select(id => TechTree.Get(id).Name).ToList();
            if (newTech.Count > 0)
            {
                yield return newTech.Count <= 3
                    ? $"Know-how you don't have: {string.Join(", ", newTech)}."
                    : $"{newTech.Count} technologies you don't have, such as {string.Join(", ", newTech.Take(2))}.";
            }
            int contracts = rival.BacklogCount;
            if (contracts > 0) yield return $"{contracts} contract{(contracts == 1 ? "" : "s")} in hand (clients give you {ContractMarket.TakeoverGraceMonths} extra months).";
            // A rival with its own connectivity network hands over its constellation and customers; its other satellites come as they are.
            var network = market.Network?.RivalNetwork(rival.Id);
            if (network != null && network.Satellites > 0)
            {
                string iot = network.IotDevices >= 1 ? $" and {Format.Count(network.IotDevices)} IoT devices" : "";
                yield return $"Its connectivity network: {network.Satellites:N0} satellites, {Format.Count(network.Subscribers)} subscribers{iot} " +
                             $"in {network.OpenRegions} regions. The customers and licences become yours.";
            }
            int satellites = rival.Fleet.Where(f => network == null || f.Kind != PayloadKind.Communications).Sum(f => f.Count);
            if (satellites > 0) yield return $"{satellites} satellite{(satellites == 1 ? "" : "s")} in orbit.";
            double research = books.ResearchRunRate / 12;
            if (research > 0) yield return $"Its R&D programmes ({Format.Money(research)} a month), added to your budget.";
            if (books.Debt > 0) yield return $"Its debt: {Format.Money(books.Debt)} becomes yours.";
            yield return $"Some of its good name: your reputation moves halfway to its {rival.Reputation:0} if that's higher.";
        }

        private void Buy(RivalCompany rival)
        {
            _confirming = null;
            string problem = Game.BuyCompany(rival);
            if (problem != null) _message = problem;
            else _selected = null;
        }

        private static string Column(int index) => "co-col-" + index;

        private Texture2D LogoFor(RivalCompany rival)
        {
            if (!_logos.TryGetValue(rival.Id, out var texture) || texture == null)
            {
                texture = LogoTextures.Render(rival.Logo, 64);
                _logos[rival.Id] = texture;
            }
            return texture;
        }
    }
}
