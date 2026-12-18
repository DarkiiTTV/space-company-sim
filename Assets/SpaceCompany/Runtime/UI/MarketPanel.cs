using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The market: contracts clients have posted (launches, satellite builds and satellite services; bid on them),
    /// the contracts you've won, and the rival companies you're up against.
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
        private ContractType? _filter;
        private bool _filterChosen;
        private object _filterCompany;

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
                                  $"{market.PlayerCommitments} of {market.PlayerContractSlots} contracts mission control can handle  \u00b7  " +
                                  "Clients choose on price and reputation. Launches and builds pay 20% on signing and the rest when done; services pay monthly.");

            // Until the player picks, show the work their kind of company does.
            if (_filterCompany != Game.Company)
            {
                _filterCompany = Game.Company;
                _filterChosen = false;
            }
            if (!_filterChosen) _filter = DefaultFilter(Game.Company.Focus);

            // Rebuild when something changed, or once a game day so the countdowns stay right.
            string version = _tab == Tab.Rivals ? market.Version.ToString() : market.BoardVersion.ToString();
            string key = $"{Game.Session}|{_tab}|{version}|{market.NowUtc:yyyyMMdd}|{Game.Company.Research.Version}|{Game.Blueprints.Count}|" +
                         $"{Game.Company.Facilities.Version}|{Game.Company.Satellites.Count}|{_filter}";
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

        private static ContractType? DefaultFilter(CompanyFocus focus)
        {
            switch (focus)
            {
                case CompanyFocus.LaunchProvider: return ContractType.Launch;
                case CompanyFocus.SatelliteManufacturer: return ContractType.SatelliteBuild;
                case CompanyFocus.SatelliteOperator:
                case CompanyFocus.EarthObservation: return ContractType.Service;
                default: return null;
            }
        }

        private void BuildOpen(ContractMarket market)
        {
            var filters = Ui.Row("contract-filters");
            void Chip(string name, ContractType? type)
            {
                int count = type == null ? market.Open.Count : market.Open.Count(c => c.Type == type);
                var b = Ui.Button($"{name} ({count})", () =>
                {
                    _filter = type;
                    _filterChosen = true;
                }, "btn--small", "btn--tab");
                Ui.SetClass(b, "btn--active", _filter == type);
                filters.Add(b);
            }
            Chip("All", null);
            Chip("Launches", ContractType.Launch);
            Chip("Satellite builds", ContractType.SatelliteBuild);
            Chip("Services", ContractType.Service);
            _content.Add(filters);

            var shown = market.Open.Where(c => _filter == null || c.Type == _filter).ToList();
            if (shown.Count == 0)
            {
                _content.Add(Ui.Label("No contracts like this are open right now. New ones are posted every few days.", "muted"));
                return;
            }
            var company = Game.Company;
            if (_filter == ContractType.Launch && !company.CanFlyOwnRockets)
            {
                _content.Add(Ui.Label("To bid on launches, your company needs rockets of its own and Telemetry and range safety.",
                    "warn", "market-note"));
            }
            foreach (var contract in shown) _content.Add(ContractCard(market, contract));
        }

        /// <summary>One line on what the contract asks for.</summary>
        private static string WhatLine(ClientContract c)
        {
            switch (c.Type)
            {
                case ContractType.SatelliteBuild:
                    return $"Build: {c.PayloadType}  \u00b7  {Format.Tonnes(c.PayloadKg)}  \u00b7  takes about {c.BuildMonths} months  \u00b7  " +
                           $"deliver within {c.LaunchWindowMonths} months of signing";
                case ContractType.Service:
                    return $"Service: {c.PayloadName}  \u00b7  {c.PayloadType.ToLowerInvariant()} for {c.ServiceMonths} months, paid monthly";
                default:
                    return $"Launch: {c.PayloadName}  \u00b7  {c.PayloadType}  \u00b7  {Format.Tonnes(c.PayloadKg)}  \u00b7  {c.OrbitDescription}";
            }
        }

        /// <summary>Whether the player can do the job, and how.</summary>
        private (bool ok, string text) Fit(ContractMarket market, ClientContract contract)
        {
            var company = Game.Company;
            string problem = market.CapabilityProblem(contract);
            if (problem != null) return (false, problem);
            switch (contract.Type)
            {
                case ContractType.SatelliteBuild:
                {
                    double cost = company.SatelliteCostMillions(contract.SatelliteKind, contract.PayloadKg);
                    return (true, $"Your factory can build it for {Format.Money(cost)}, paid when you win; " +
                                  $"{Format.Money(contract.BudgetMillions - cost)} margin at the full budget.");
                }
                case ContractType.Service:
                {
                    int capacity = company.ServiceCapacity(contract.SatelliteKind, market.NowUtc);
                    return (true, $"Your satellites have room: {capacity} client{(capacity == 1 ? "" : "s")} at a time in all.");
                }
                default:
                {
                    var option = BestOwnOption(contract);
                    bool feasible = option.Exists && option.CapacityKg >= contract.PayloadKg;
                    if (!company.CanFlyOwnRockets) return (false, "Your company can't fly its own rockets yet.");
                    if (!option.Exists)
                        return (false, company.Facilities.PadSites().Any()
                            ? "None of your rockets can reach this orbit from your launch pads."
                            : "You have no working launch pad. Build one in Facilities.");
                    if (feasible) return (true, $"{option.Rocket.Name} from {option.Site.Name} can lift {Format.Tonnes(option.CapacityKg)} to this orbit.");
                    return (false, $"Too heavy for your rockets: the best, {option.Rocket.Name} from {option.Site.Name}, lifts {Format.Tonnes(option.CapacityKg)}.");
                }
            }
        }

        private VisualElement ContractCard(ContractMarket market, ClientContract contract)
        {
            var card = Ui.Element("contract-card");
            Ui.SetClass(card, "contract-card--bid", contract.PlayerBidMillions != null);

            var head = Ui.Row("contract-head");
            head.Add(Ui.Label(contract.ClientName, "contract-client"));
            head.Add(Ui.Label(contract.ClientCountry, "muted", "contract-country"));
            head.Add(Ui.Element("spacer"));
            head.Add(Ui.Label("Budget " + Money(contract, contract.BudgetMillions), "contract-budget"));
            card.Add(head);

            card.Add(Ui.Label(WhatLine(contract), "contract-line"));
            int rivals = market.InterestedRivals(contract).Count();
            int days = Math.Max(0, (int)Math.Ceiling((contract.BidsCloseUtc - market.NowUtc).TotalDays));
            string who = contract.Type == ContractType.Launch ? "fly it" : contract.Type == ContractType.SatelliteBuild ? "build it" : "serve it";
            card.Add(Ui.Label($"Bids close {contract.BidsCloseUtc:d MMM yyyy} ({Days(days)})  \u00b7  " +
                              (contract.Type == ContractType.Launch ? $"launch within {contract.LaunchWindowMonths} months of signing  \u00b7  " : "") +
                              (rivals == 0 ? $"no rival can {who}" : rivals == 1 ? "1 rival interested" : $"{rivals} rivals interested"),
                "muted", "contract-line"));

            var (feasible, fit) = Fit(market, contract);
            card.Add(Ui.Label(fit, feasible ? "good" : "warn", "contract-line"));

            if (contract.PlayerBidMillions is double mine)
            {
                var mineRow = Ui.Row("contract-bid");
                mineRow.Add(Ui.Label($"Your bid: {Money(contract, mine)}  ({mine / contract.BudgetMillions:P0} of budget). " +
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
                void ShowValue(float f) => value.text = $"{Money(contract, BidFor(contract, f))} ({f:P0})";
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

        private static double BidFor(ClientContract contract, float share) =>
            Math.Round(contract.BudgetMillions * share, contract.BudgetMillions < 20 ? 2 : 1);

        /// <summary>A price; services are priced per month.</summary>
        private static string Money(ClientContract contract, double millions) =>
            contract.Type == ContractType.Service ? Format.Money(millions) + "/month" : Format.Money(millions);

        /// <summary>The company's best rocket and pad for a contract's orbit: only sites with a working pad big enough for the rocket.</summary>
        private LaunchOption BestOwnOption(ClientContract contract)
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
            var all = market.PlayerActive.OrderBy(c => c.LaunchByUtc).ToList();
            var active = all.Where(c => c.Type == ContractType.Launch).ToList();
            var builds = all.Where(c => c.Type == ContractType.SatelliteBuild).ToList();
            var services = all.Where(c => c.Type == ContractType.Service).ToList();
            if (all.Count == 0) _content.Add(Ui.Label("No contracts yet. Win one on the Open contracts tab.", "muted"));
            if (active.Count > 0) _content.Add(Ui.Label("TO FLY", "section"));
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

            if (builds.Count > 0) _content.Add(Ui.Label("IN PRODUCTION", "section"));
            foreach (var c in builds)
            {
                var card = Ui.Element("contract-card", "contract-card--won");
                var head = Ui.Row("contract-head");
                head.Add(Ui.Label(c.ClientName, "contract-client"));
                head.Add(Ui.Label(c.ClientCountry, "muted", "contract-country"));
                head.Add(Ui.Element("spacer"));
                head.Add(Ui.Label("Price " + Format.Money(c.PriceMillions), "contract-budget"));
                card.Add(head);
                card.Add(Ui.Label($"{c.PayloadName}  \u00b7  {c.PayloadType}  \u00b7  {Format.Tonnes(c.PayloadKg)}", "contract-line"));
                double total = (c.BuildDoneUtc - c.AwardedUtc).TotalDays;
                double done = total <= 0 ? 1 : Math.Max(0, Math.Min(1, (market.NowUtc - c.AwardedUtc).TotalDays / total));
                var progress = Ui.Row("contract-progress");
                var track = Ui.Element("rep-track");
                var fill = Ui.Element("rep-fill");
                fill.style.width = Length.Percent((float)(done * 100));
                track.Add(fill);
                progress.Add(track);
                progress.Add(Ui.Label($"{done:P0}", "rep-value"));
                card.Add(progress);
                bool late = c.BuildDoneUtc > c.LaunchByUtc;
                card.Add(Ui.Label($"Ready {c.BuildDoneUtc:d MMM yyyy}, due {c.LaunchByUtc:d MMM yyyy}  \u00b7  " +
                                  $"{Format.Money(c.PriceMillions - c.AdvanceMillions)} on delivery  \u00b7  late delivery costs {Format.Money(c.PenaltyMillions)}" +
                                  (late ? ". It will be late: the satellite factory was out of service." : ""),
                    late ? "warn" : "muted", "contract-line"));
                _content.Add(card);
            }

            if (services.Count > 0) _content.Add(Ui.Label("SERVICES RUNNING", "section"));
            foreach (var c in services)
            {
                _content.Add(HistoryRow(c.ClientName, $"{c.PayloadName}",
                    $"{Format.Money(c.PriceMillions)}/month until {c.LaunchByUtc:d MMM yyyy}", "good"));
            }

            var bidding = market.Open.Where(c => c.PlayerBidMillions != null).ToList();
            if (bidding.Count > 0)
            {
                _content.Add(Ui.Label("YOUR BIDS", "section"));
                foreach (var c in bidding)
                {
                    _content.Add(HistoryRow(c.ClientName, $"{c.TypeLabel}: {c.PayloadName}",
                        $"Bid {Money(c, c.PlayerBidMillions.Value)}, decided {c.BidsCloseUtc:d MMM yyyy}", "muted"));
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
                            ? $"Lost to {c.WinnerName} at {Money(c, c.PriceMillions)} (you bid {Money(c, c.PlayerBidMillions.Value)})"
                            : "Cancelled";
                    }
                    else if (c.Status == ContractStatus.Completed)
                    {
                        string verb = c.Type == ContractType.Launch ? "Flown" : c.Type == ContractType.SatelliteBuild ? "Delivered" : "Finished";
                        outcome = $"{verb} {c.LaunchedUtc:d MMM yyyy}, paid {Format.Money(c.TotalValueMillions)}";
                        style = "good";
                    }
                    else
                    {
                        outcome = c.Type == ContractType.Service
                            ? $"Dropped early, paid a {Format.Money(c.PenaltyMillions)} penalty"
                            : $"Missed the deadline, paid a {Format.Money(c.PenaltyMillions)} penalty";
                        style = "warn";
                    }
                    _content.Add(HistoryRow(c.ClientName, $"{c.TypeLabel}: {c.PayloadName}", outcome, style));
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

        private static readonly string[] RivalColumns = { "Company", "Offers", "Launches this year", "Contracts won", "Contracts in hand", "Reputation" };

        private void BuildRivals(ContractMarket market)
        {
            var table = Ui.Element("rival-table");
            var head = Ui.Row("rival-row", "rival-row--head");
            for (int i = 0; i < RivalColumns.Length; i++) head.Add(Ui.Label(RivalColumns[i], "rival-cell", Column(i)));
            table.Add(head);

            var company = Game.Company;
            int year = market.NowUtc.Year;
            var offers = new List<string>();
            if (company.CanFlyOwnRockets && Game.Blueprints.Count > 0) offers.Add(string.Join(", ", Game.Blueprints.Select(b => b.Name)));
            if (company.Facilities.WorkingLevel(Core.Buildings.FacilityKind.SatelliteFactory) > 0 && company.MaxSatelliteKg > 0)
                offers.Add($"satellites up to {Format.Tonnes(company.MaxSatelliteKg)}");
            if (company.Satellites.Count > 0) offers.Add("satellite services");
            table.Add(RivalRow(Game.LogoTexture, company.Name + " (you)", company.Profile?.HqCountry ?? "", string.Join("; ", offers),
                company.Launches.Count(l => l.LaunchUtc.Year == year).ToString(), market.PlayerContractsWon, market.PlayerActive.Count(),
                market.PlayerReputation, true));

            foreach (var rival in market.Rivals.OrderByDescending(r => r.Reputation))
            {
                table.Add(RivalRow(LogoFor(rival), rival.Name, rival.Country, rival.Offers,
                    rival.Launches ? rival.LaunchesThisYear.ToString() : "-", rival.ContractsWon, rival.BacklogCount, rival.Reputation, false));
            }
            _content.Add(table);
            _content.Add(Ui.Label("Launches include each company's own missions. Rival prices, launch rates and reliability are " +
                                  "rough game estimates, not real figures.", "muted", "finance-footnote"));
        }

        private static VisualElement RivalRow(Texture logo, string name, string country, string rockets, string launches, int won,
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
            row.Add(Ui.Label(launches, "rival-cell", Column(2), "rival-number"));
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
