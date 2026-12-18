using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The launch market: contracts clients have posted (bid on them), the contracts you've won and have to fly,
    /// and the rival launch companies you're up against.
    /// </summary>
    public sealed class MarketPanel : HudPart
    {
        private enum Tab
        {
            Open,
            Yours,
            Rivals,
        }

        private const float DefaultBidShare = 0.9f;

        private readonly Label _subtitle;
        private readonly List<(Tab tab, Button button)> _tabButtons = new List<(Tab, Button)>();
        private readonly ScrollView _content;
        private readonly Dictionary<int, float> _bidShares = new Dictionary<int, float>();
        private readonly Dictionary<string, Texture2D> _logos = new Dictionary<string, Texture2D>();
        private Tab _tab = Tab.Open;
        private string _builtKey;

        public MarketPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "market"))
        {
            Ui.Header(Root, "Market", () => Visible = false);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);

            var tabs = Ui.Element("tabs");
            foreach (var (tab, name) in new[] { (Tab.Open, "Open contracts"), (Tab.Yours, "Your contracts"), (Tab.Rivals, "Rivals") })
            {
                var t = tab;
                var button = Ui.Button(name, () => _tab = t, "btn--tab");
                _tabButtons.Add((tab, button));
                tabs.Add(button);
            }
            Root.Add(tabs);

            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("market-content");
            Root.Add(_content);
            Visible = false;
        }

        private ContractMarket Market => Game.Market;

        public override void Refresh()
        {
            if (!Visible || Market == null) return;
            var market = Market;
            int active = market.PlayerActive.Count();
            foreach (var (tab, button) in _tabButtons)
            {
                Ui.SetClass(button, "btn--active", tab == _tab);
                if (tab == Tab.Open) Ui.SetText(button, $"Open contracts ({market.Open.Count})");
                if (tab == Tab.Yours) Ui.SetText(button, active > 0 ? $"Your contracts ({active})" : "Your contracts");
            }
            Ui.SetText(_subtitle, $"Your reputation {market.PlayerReputation:0} of 100  \u00b7  {market.PlayerContractsWon} contracts won  \u00b7  " +
                                  "Clients choose on price and reputation. They pay 20% on signing and the rest after launch.");

            // Rebuild when something changed, or once a game day so the countdowns stay right.
            string version = _tab == Tab.Rivals ? market.Version.ToString() : market.BoardVersion.ToString();
            string key = $"{_tab}|{version}|{market.NowUtc:yyyyMMdd}|{Game.Company.Research.Version}|{Game.Blueprints.Count}";
            if (key == _builtKey) return;
            _builtKey = key;
            _content.Clear();
            switch (_tab)
            {
                case Tab.Open: BuildOpen(market); break;
                case Tab.Yours: BuildYours(market); break;
                default: BuildRivals(market); break;
            }
        }

        // ----- Open contracts -------------------------------------------------------------------------

        private void BuildOpen(ContractMarket market)
        {
            if (market.Open.Count == 0)
            {
                _content.Add(Ui.Label("No contracts are open right now. New ones are posted every week or so.", "muted"));
                return;
            }
            var company = Game.Company;
            if (!company.CanFlyOwnRockets)
            {
                _content.Add(Ui.Label("These are launch jobs. To bid, your company needs rockets of its own and Telemetry and range safety.",
                    "warn", "market-note"));
            }
            foreach (var contract in market.Open) _content.Add(ContractCard(market, contract));
        }

        private VisualElement ContractCard(ContractMarket market, LaunchContract contract)
        {
            var card = Ui.Element("contract-card");
            Ui.SetClass(card, "contract-card--bid", contract.PlayerBidMillions != null);

            var head = Ui.Row("contract-head");
            head.Add(Ui.Label(contract.ClientName, "contract-client"));
            head.Add(Ui.Label(contract.ClientCountry, "muted", "contract-country"));
            head.Add(Ui.Element("spacer"));
            head.Add(Ui.Label("Budget " + Format.Money(contract.BudgetMillions), "contract-budget"));
            card.Add(head);

            card.Add(Ui.Label($"{contract.PayloadName}  \u00b7  {contract.PayloadType}  \u00b7  {Format.Tonnes(contract.PayloadKg)}  \u00b7  {contract.OrbitDescription}",
                "contract-line"));
            int rivals = market.InterestedRivals(contract).Count();
            int days = Math.Max(0, (int)Math.Ceiling((contract.BidsCloseUtc - market.NowUtc).TotalDays));
            card.Add(Ui.Label($"Bids close {contract.BidsCloseUtc:d MMM yyyy} ({Days(days)})  \u00b7  launch within {contract.LaunchWindowMonths} months of signing  \u00b7  " +
                              (rivals == 0 ? "no rival can fly it" : rivals == 1 ? "1 rival interested" : $"{rivals} rivals interested"),
                "muted", "contract-line"));

            var option = BestOwnOption(contract);
            bool feasible = option.Exists && option.CapacityKg >= contract.PayloadKg;
            string fit;
            if (!Game.Company.CanFlyOwnRockets) fit = "Your company can't fly its own rockets yet.";
            else if (!option.Exists) fit = Game.Company.Facilities.PadSites().Any()
                ? "None of your rockets can reach this orbit from your launch pads."
                : "You have no working launch pad. Build one in Facilities.";
            else if (feasible) fit = $"{option.Rocket.Name} from {option.Site.Name} can lift {Format.Tonnes(option.CapacityKg)} to this orbit.";
            else fit = $"Too heavy for your rockets: the best, {option.Rocket.Name} from {option.Site.Name}, lifts {Format.Tonnes(option.CapacityKg)}.";
            card.Add(Ui.Label(fit, feasible ? "good" : "warn", "contract-line"));

            if (contract.PlayerBidMillions is double mine)
            {
                var mineRow = Ui.Row("contract-bid");
                mineRow.Add(Ui.Label($"Your bid: {Format.Money(mine)}  ({mine / contract.BudgetMillions:P0} of budget). " +
                                     $"The client decides on {contract.BidsCloseUtc:d MMM}.", "contract-mybid"));
                mineRow.Add(Ui.Element("spacer"));
                mineRow.Add(Ui.Button("Withdraw", () => market.WithdrawBid(contract), "btn--small"));
                card.Add(mineRow);
            }
            var bidRow = Ui.Row("contract-bid");
            if (feasible)
            {
                float share = _bidShares.TryGetValue(contract.Id, out var s) ? s : DefaultBidShare;
                var value = Ui.Label("", "value-label", "contract-bid-value");
                void ShowValue(float f) => value.text = $"{Format.Money(BidFor(contract, f))} ({f:P0})";
                var slider = Ui.Slider(0.5f, 1f, share, e =>
                {
                    float f = Mathf.Round(e.newValue * 100) / 100;
                    _bidShares[contract.Id] = f;
                    ShowValue(f);
                });
                slider.AddToClassList("contract-slider");
                ShowValue(share);
                bidRow.Add(Ui.Label(contract.PlayerBidMillions == null ? "Your price" : "New price", "stat-name", "contract-bid-label"));
                bidRow.Add(slider);
                bidRow.Add(value);
                bidRow.Add(Ui.Button(contract.PlayerBidMillions == null ? "Place bid" : "Change bid", () =>
                {
                    float f = _bidShares.TryGetValue(contract.Id, out var v) ? v : DefaultBidShare;
                    market.PlaceBid(contract, BidFor(contract, f));
                }, contract.PlayerBidMillions == null ? "btn--primary" : "btn--small"));
            }
            if (bidRow.childCount > 0) card.Add(bidRow);
            return card;
        }

        private static double BidFor(LaunchContract contract, float share) =>
            Math.Round(contract.BudgetMillions * share, contract.BudgetMillions < 20 ? 2 : 1);

        /// <summary>The company's best rocket and pad for a contract's orbit: only sites with a working pad big enough for the rocket.</summary>
        private LaunchOption BestOwnOption(LaunchContract contract)
        {
            var company = Game.Company;
            if (!company.CanFlyOwnRockets) return default;
            var rockets = Game.Blueprints.Where(b => b.IsValid && b.Stages.Count <= company.MaxStages).ToList();
            foreach (var bp in rockets) bp.Tech = company.RocketTech;
            var best = default(LaunchOption);
            foreach (var site in company.Facilities.PadSites())
            {
                double capTonnes = company.Facilities.PadCapacityTonnes(site);
                var fits = rockets.Where(b => b.ToDesign().WetMassKg / 1000 + contract.PayloadKg / 1000 <= capTonnes);
                var option = LaunchCapability.Best(fits, new[] { site }, contract.AltitudeKm, contract.InclinationDeg, company.AscentLossesMps);
                if (option.Exists && option.CapacityKg > best.CapacityKg) best = option;
            }
            return best;
        }

        // ----- Your contracts -------------------------------------------------------------------------

        private void BuildYours(ContractMarket market)
        {
            var active = market.PlayerActive.OrderBy(c => c.LaunchByUtc).ToList();
            _content.Add(Ui.Label("TO FLY", "section"));
            if (active.Count == 0) _content.Add(Ui.Label("Nothing to fly yet. Win a contract on the Open contracts tab.", "muted"));
            foreach (var contract in active)
            {
                var card = Ui.Element("contract-card", "contract-card--won");
                var head = Ui.Row("contract-head");
                head.Add(Ui.Label(contract.ClientName, "contract-client"));
                head.Add(Ui.Label(contract.ClientCountry, "muted", "contract-country"));
                head.Add(Ui.Element("spacer"));
                head.Add(Ui.Label("Price " + Format.Money(contract.PriceMillions), "contract-budget"));
                card.Add(head);
                card.Add(Ui.Label($"{contract.PayloadName}  \u00b7  {contract.PayloadType}  \u00b7  {Format.Tonnes(contract.PayloadKg)}  \u00b7  {contract.OrbitDescription}",
                    "contract-line"));
                int days = (int)Math.Ceiling((contract.LaunchByUtc - market.NowUtc).TotalDays);
                var deadline = Ui.Label($"Launch by {contract.LaunchByUtc:d MMM yyyy} ({Days(days)} left)  \u00b7  {Format.Money(contract.AdvanceMillions)} advance received, " +
                                        $"{Format.Money(contract.PriceMillions - contract.AdvanceMillions)} on launch  \u00b7  miss it and you pay {Format.Money(contract.PenaltyMillions)}",
                    days < 30 ? "warn" : "muted", "contract-line");
                card.Add(deadline);

                var option = BestOwnOption(contract);
                bool feasible = option.Exists && option.CapacityKg >= contract.PayloadKg;
                var row = Ui.Row("contract-bid");
                row.Add(Ui.Label(feasible
                    ? $"Suggested: {option.Rocket.Name} from {option.Site.Name} ({Format.Tonnes(option.CapacityKg)} capacity)."
                    : "None of your rockets can fly this right now. Improve a design in the Hangar.", feasible ? "good" : "warn"));
                row.Add(Ui.Element("spacer"));
                var plan = Ui.Button("Plan the launch", () =>
                {
                    if (feasible)
                    {
                        Game.SelectSite(option.Site, flyTo: true);
                        Game.ActiveBlueprint = option.Rocket;
                        Hud.Launch.SelectRocket(option.Rocket);
                    }
                    Hud.Launch.SelectContract(contract);
                    Hud.ShowLaunch(true);
                }, "btn--primary");
                row.Add(plan);
                card.Add(row);
                _content.Add(card);
            }

            var bidding = market.Open.Where(c => c.PlayerBidMillions != null).ToList();
            if (bidding.Count > 0)
            {
                _content.Add(Ui.Label("YOUR BIDS", "section"));
                foreach (var c in bidding)
                {
                    _content.Add(HistoryRow(c.ClientName, $"{c.PayloadName}, {Format.Tonnes(c.PayloadKg)}",
                        $"Bid {Format.Money(c.PlayerBidMillions.Value)}, decided {c.BidsCloseUtc:d MMM yyyy}", "muted"));
                }
            }

            var history = market.Closed.Where(c => c.PlayerBidMillions != null && !(c.WonByPlayer && c.Status == ContractStatus.Awarded))
                .Take(15).ToList();
            if (history.Count > 0)
            {
                _content.Add(Ui.Label("HISTORY", "section"));
                foreach (var c in history)
                {
                    string outcome;
                    string style = "muted";
                    if (!c.WonByPlayer)
                    {
                        outcome = c.WinnerName != null
                            ? $"Lost to {c.WinnerName} at {Format.Money(c.PriceMillions)} (you bid {Format.Money(c.PlayerBidMillions.Value)})"
                            : "Cancelled";
                    }
                    else if (c.Status == ContractStatus.Completed)
                    {
                        outcome = $"Flown {c.LaunchedUtc:d MMM yyyy}, paid {Format.Money(c.PriceMillions)}";
                        style = "good";
                    }
                    else
                    {
                        outcome = $"Missed the deadline, paid a {Format.Money(c.PenaltyMillions)} penalty";
                        style = "warn";
                    }
                    _content.Add(HistoryRow(c.ClientName, $"{c.PayloadName}, {Format.Tonnes(c.PayloadKg)}", outcome, style));
                }
            }
        }

        private static VisualElement HistoryRow(string client, string payload, string outcome, string style)
        {
            var row = Ui.Row("history-row");
            row.Add(Ui.Label(client, "history-client"));
            row.Add(Ui.Label(payload, "muted", "history-payload"));
            row.Add(Ui.Label(outcome, style, "history-outcome"));
            return row;
        }

        // ----- Rivals -------------------------------------------------------------------------------

        private static readonly string[] RivalColumns = { "Company", "Rockets", "Launches this year", "Contracts won", "Waiting to fly", "Reputation" };

        private void BuildRivals(ContractMarket market)
        {
            var table = Ui.Element("rival-table");
            var head = Ui.Row("rival-row", "rival-row--head");
            for (int i = 0; i < RivalColumns.Length; i++) head.Add(Ui.Label(RivalColumns[i], "rival-cell", Column(i)));
            table.Add(head);

            var company = Game.Company;
            int year = market.NowUtc.Year;
            table.Add(RivalRow(Game.LogoTexture, company.Name + " (you)", company.Profile?.HqCountry ?? "",
                string.Join(", ", Game.Blueprints.Select(b => b.Name)),
                company.Launches.Count(l => l.LaunchUtc.Year == year), market.PlayerContractsWon, market.PlayerActive.Count(),
                market.PlayerReputation, true));

            foreach (var rival in market.Rivals.OrderByDescending(r => r.Reputation))
            {
                table.Add(RivalRow(LogoFor(rival), rival.Name, rival.Country, string.Join(", ", rival.Vehicles.Select(v => v.Name)),
                    rival.LaunchesThisYear, rival.ContractsWon, rival.BacklogCount, rival.Reputation, false));
            }
            _content.Add(table);
            _content.Add(Ui.Label("Launches include each company's own missions. Rival prices, launch rates and reliability are " +
                                  "rough game estimates, not real figures.", "muted", "finance-footnote"));
        }

        private static VisualElement RivalRow(Texture logo, string name, string country, string rockets, int launches, int won,
            int backlog, double reputation, bool you)
        {
            var row = Ui.Row("rival-row");
            Ui.SetClass(row, "rival-row--you", you);

            var nameCell = Ui.Row("rival-cell", Column(0), "rival-name-cell");
            var image = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("rival-logo");
            nameCell.Add(image);
            var text = Ui.Element("rival-name-text");
            text.Add(Ui.Label(name, "rival-name"));
            text.Add(Ui.Label(country, "muted", "rival-country"));
            nameCell.Add(text);
            row.Add(nameCell);

            row.Add(Ui.Label(rockets.Length > 0 ? rockets : "-", "rival-cell", Column(1), "wrap"));
            row.Add(Ui.Label(launches.ToString(), "rival-cell", Column(2), "rival-number"));
            row.Add(Ui.Label(won.ToString(), "rival-cell", Column(3), "rival-number"));
            row.Add(Ui.Label(backlog.ToString(), "rival-cell", Column(4), "rival-number"));

            var repCell = Ui.Row("rival-cell", Column(5), "rival-rep");
            var track = Ui.Element("rep-track");
            var fill = Ui.Element("rep-fill");
            fill.style.width = Length.Percent((float)Math.Max(0, Math.Min(100, reputation)));
            track.Add(fill);
            repCell.Add(track);
            repCell.Add(Ui.Label($"{reputation:0}", "rep-value"));
            row.Add(repCell);
            return row;
        }

        private static string Column(int index) => "rival-col-" + index;

        private Texture2D LogoFor(RivalCompany rival)
        {
            if (!_logos.TryGetValue(rival.Id, out var texture) || texture == null)
            {
                texture = LogoTextures.Render(rival.Logo, 64);
                _logos[rival.Id] = texture;
            }
            return texture;
        }

        private static string Days(int days) => days == 1 ? "1 day" : $"{days} days";
    }
}
