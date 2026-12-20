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
            News,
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
            Ui.Header(Root, "Market", () => Visible = false, Core.Graphics.UiIcon.Market);
            // Your standing: reputation, how much work mission control can take on, and your record.
            var standing = Ui.Row("standing-strip");
            _repTile = StandingTile(standing, "REPUTATION", out _repValue, out _repNote, out _repFill);
            var marker = Ui.Element("standing-marker");
            marker.style.left = Length.Percent((float)ContractMarket.SeriesMinReputation);
            _repFill.parent.Add(marker);
            StandingTile(standing, "CONTRACTS IN HAND", out _slotsValue, out _slotsNote, out _slotsFill);
            StandingTile(standing, "TRACK RECORD", out _recordValue, out _recordNote, out _);
            Root.Add(standing);

            _subtitle = Ui.Label("", "subtitle", "market-terms");
            Root.Add(_subtitle);

            var tabs = Ui.Element("tabs");
            foreach (var (tab, name) in new[] { (Tab.Open, "Open contracts"), (Tab.Yours, "Your contracts"), (Tab.Rivals, "Rivals"), (Tab.News, "World news") })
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

        private readonly VisualElement _repTile;
        private readonly Label _repValue, _repNote, _slotsValue, _slotsNote, _recordValue, _recordNote;
        private readonly VisualElement _repFill, _slotsFill;

        private static VisualElement StandingTile(VisualElement parent, string caption, out Label value, out Label note, out VisualElement fill)
        {
            var tile = Ui.Element("standing-tile");
            tile.Add(Ui.Label(caption, "standing-caption"));
            value = Ui.Label("", "standing-value");
            tile.Add(value);
            var track = Ui.Element("standing-track");
            fill = Ui.Element("standing-fill");
            track.Add(fill);
            tile.Add(track);
            note = Ui.Label("", "standing-note");
            tile.Add(note);
            parent.Add(tile);
            return tile;
        }

        private void RefreshStanding(ContractMarket market)
        {
            double reputation = market.PlayerReputation;
            Ui.SetText(_repValue, $"{reputation:0}  {ReputationInfo.Label(reputation)}");
            _repFill.style.width = Length.Percent((float)reputation);
            Ui.SetClass(_repTile, "standing-tile--deals", reputation >= ContractMarket.SeriesMinReputation);
            Ui.SetText(_repNote, reputation >= ContractMarket.SeriesMinReputation
                ? "Clients may offer you long-term deals."
                : $"Long-term deals from {ContractMarket.SeriesMinReputation:0} (the mark on the bar).");

            int used = market.PlayerCommitments;
            int slots = market.PlayerContractSlots;
            Ui.SetText(_slotsValue, $"{used} of {slots}");
            _slotsFill.style.width = Length.Percent(slots <= 0 ? 0 : Math.Min(100f, 100f * used / slots));
            Ui.SetClass(_slotsFill, "standing-fill--full", used >= slots);
            Ui.SetText(_slotsNote, used >= slots ? "Full: add consoles to mission control." : "Bids count, services don't; a long-term deal counts once.");

            var launches = Game.Company.Launches;
            int failures = launches.Count(l => !l.Success);
            Ui.SetText(_recordValue, $"{market.PlayerContractsWon} won");
            Ui.SetText(_recordNote, launches.Count == 0 ? "No launches yet."
                : $"{launches.Count} launch{(launches.Count == 1 ? "" : "es")}, {failures} failure{(failures == 1 ? "" : "s")}.");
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
                if (tab == Tab.News)
                {
                    int running = market.ActiveEvents.Count();
                    Ui.SetText(button, running > 0 ? $"World news ({running})" : "World news");
                }
            }
            RefreshStanding(market);
            Ui.SetText(_subtitle, "Clients choose on price and reputation. Launches and builds pay 20% on signing and the rest when done; " +
                                  "services pay monthly. A lost payload pays nothing more and costs reputation.");

            // Until the player picks, show the work their kind of company does.
            if (_filterCompany != Game.Company)
            {
                _filterCompany = Game.Company;
                _filterChosen = false;
            }
            if (!_filterChosen) _filter = DefaultFilter(Game.Company.Focus);

            // Rebuild when something changed, or once a game day so the countdowns stay right.
            string version = _tab == Tab.Rivals ? market.Version.ToString() : _tab == Tab.News ? market.EventsVersion.ToString() : market.BoardVersion.ToString();
            string designs = string.Join(";", Game.Blueprints.Select(Estimates.Signature));
            string key = $"{Game.Session}|{_tab}|{version}|{market.NowUtc:yyyyMMdd}|{Game.Company.Research.Version}|{designs}|" +
                         $"{Game.Company.Facilities.Version}|{Game.Company.Satellites.Count}|{_filter}";
            if (key == _builtKey) return;
            _builtKey = key;
            _content.Clear();
            switch (_tab)
            {
                case Tab.Open: BuildOpen(market); break;
                case Tab.Yours: BuildYours(market); break;
                case Tab.News: BuildNews(market); break;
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

            if (market.Offers.Count > 0 && (_filter == null || _filter == ContractType.Launch))
            {
                _content.Add(Ui.Label("OFFERED TO YOU", "section"));
                foreach (var offer in market.Offers) _content.Add(OfferCard(market, offer));
                _content.Add(Ui.Label("OPEN FOR BIDS", "section"));
            }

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

        /// <summary>A long-term deal a client offers you directly: accept or decline, no bidding.</summary>
        private VisualElement OfferCard(ContractMarket market, SeriesOffer offer)
        {
            var card = Ui.Element("contract-card", "contract-card--offer");
            var head = Ui.Row("contract-head");
            head.Add(Ui.Label(offer.ClientName, "contract-client"));
            head.Add(Ui.Label(offer.ClientCountry, "muted", "contract-country"));
            head.Add(Ui.Element("spacer"));
            head.Add(Ui.Label($"{Format.Money(offer.TotalValueMillions)} in all", "contract-budget"));
            card.Add(head);

            card.Add(Ui.Label($"Long-term deal: {offer.Launches} launches for {offer.ProgramName}  \u00b7  {Format.Tonnes(offer.PayloadKg)} each  \u00b7  " +
                              offer.OrbitDescription, "contract-line"));
            card.Add(Ui.Label($"{Format.Money(offer.PricePerLaunchMillions)} a launch, one due every {offer.IntervalMonths} months over " +
                              $"{offer.DurationMonths / 12.0:0.#} years  \u00b7  {Format.Money(offer.AdvanceMillions)} paid on signing, the rest launch by launch  \u00b7  " +
                              $"each missed launch costs {Format.Money(offer.PricePerLaunchMillions * ClientContract.LatePenaltyShare)}",
                "muted", "contract-line"));
            int days = Math.Max(0, (int)Math.Ceiling((offer.ExpiresUtc - market.NowUtc).TotalDays));
            card.Add(Ui.Label($"Offered to you because of your reputation. Answer by {offer.ExpiresUtc:d MMM yyyy} ({Days(days)}).",
                "muted", "contract-line"));

            var (feasible, fit) = Fit(market, offer.SampleLaunch());
            card.Add(Ui.Label(fit, feasible ? "good" : "warn", "contract-line"));

            var row = Ui.Row("contract-bid");
            string problem = market.AcceptProblem(offer);
            if (problem != null) row.Add(Ui.Label(problem, "warn", "contract-mybid"));
            row.Add(Ui.Element("spacer"));
            row.Add(Ui.Button("Decline", () => market.DeclineOffer(offer), "btn--small"));
            var accept = Ui.Button("Accept deal", () => market.AcceptOffer(offer), "btn--primary");
            accept.SetEnabled(problem == null);
            row.Add(accept);
            card.Add(row);
            return card;
        }

        /// <summary>One line on what the contract asks for.</summary>
        private static string WhatLine(ClientContract c)
        {
            switch (c.Type)
            {
                case ContractType.SatelliteBuild:
                    return (c.Count > 1
                               ? $"Build: {c.Count} {c.PayloadType.ToLowerInvariant()}  \u00b7  {Format.Tonnes(c.PayloadKg)} each"
                               : $"Build: {c.PayloadType}  \u00b7  {Format.Tonnes(c.PayloadKg)}") +
                           $"  \u00b7  takes about {c.BuildMonths} months  \u00b7  deliver within {c.LaunchWindowMonths} months of signing";
                case ContractType.Service:
                    return $"Service: {c.PayloadName}  \u00b7  {c.PayloadType.ToLowerInvariant()} for {c.ServiceMonths} months, paid monthly";
                default:
                    return c.Count > 1
                        ? $"Launch: {c.PayloadName}  \u00b7  {c.Count} {c.PayloadType.ToLowerInvariant()}  \u00b7  {Format.Tonnes(c.PayloadKg)} in all  \u00b7  {c.OrbitDescription}"
                        : $"Launch: {c.PayloadName}  \u00b7  {c.PayloadType}  \u00b7  {Format.Tonnes(c.PayloadKg)}  \u00b7  {c.OrbitDescription}";
            }
        }

        /// <summary>What happens with a company's own order: who pays, and where the satellites go.</summary>
        private static string CompanyOrderNote(ClientContract c) =>
            c.Type == ContractType.SatelliteBuild
                ? $"{c.ClientName} pays from its own cash, and books a launch for them once they're built."
                : $"These are {c.ClientName}'s own satellites: once in orbit they join its fleet and earn for it.";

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
                    double cost = market.PlayerBuildCostMillions(contract);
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
                        return (false, !company.Facilities.PadSites().Any()
                            ? "You have no working launch pad. Build one in Facilities."
                            : WhyNotBigger(contract) ?? "None of your rockets can reach this orbit from your launch pads.");
                    if (feasible) return (true, $"{option.Rocket.Name} from {option.Site.Name} can lift {Format.Tonnes(option.CapacityKg)} to this orbit.");
                    return (false, WhyNotBigger(contract) ??
                                   $"Too heavy for your rockets: the best, {option.Rocket.Name} from {option.Site.Name}, lifts {Format.Tonnes(option.CapacityKg)}.");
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
            if (contract.FromCompany) head.Add(Ui.Label("company in the market", "contract-company"));
            head.Add(Ui.Element("spacer"));
            head.Add(Ui.Label("Budget " + Money(contract, contract.BudgetMillions), "contract-budget"));
            card.Add(head);

            card.Add(Ui.Label(WhatLine(contract), "contract-line"));
            if (contract.FromCompany) card.Add(Ui.Label(CompanyOrderNote(contract), "muted", "wrap", "contract-line"));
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

        /// <summary>
        /// When a design could do the job but isn't counted (too heavy for the pads, or more stages than the company
        /// can build), says why, so a new rocket doesn't look ignored. Null if no design could do it anyway.
        /// </summary>
        private string WhyNotBigger(ClientContract contract)
        {
            var company = Game.Company;
            var sites = company.Facilities.PadSites().ToList();
            if (!company.CanFlyOwnRockets || sites.Count == 0) return null;
            foreach (var bp in Game.Blueprints.Where(b => b.IsValid))
            {
                bp.Tech = company.RocketTech;
                var option = LaunchCapability.Best(new[] { bp }, sites, contract.AltitudeKm, contract.InclinationDeg, company.AscentLossesMps);
                if (!option.Exists || option.CapacityKg < contract.PayloadKg) continue;
                if (bp.Stages.Count > company.MaxStages)
                {
                    return $"{bp.Name} could lift it, but it has {bp.Stages.Count} stages and your company can only build {company.MaxStages} " +
                           "until it researches Fairings and staging.";
                }
                double liftoffTonnes = (bp.ToDesign().WetMassKg + contract.PayloadKg) / 1000;
                double padTonnes = company.Facilities.PadCapacityTonnes(option.Site);
                return $"{bp.Name} could lift it from {option.Site.Name}, but at {liftoffTonnes:N0} t it's too heavy for your pad there " +
                       $"(takes up to {padTonnes:N0} t). Upgrade the pad in Facilities.";
            }
            return null;
        }

        /// <summary>The company's best rocket and pad for a contract's orbit: only sites with a working pad big enough for the rocket.</summary>
        private LaunchOption BestOwnOption(ClientContract contract) =>
            Game.BestOwnOption(contract.AltitudeKm, contract.InclinationDeg, contract.PayloadKg);

        // ----- Your contracts -------------------------------------------------------------------------

        private void BuildYours(ContractMarket market)
        {
            var all = market.PlayerActive.OrderBy(c => c.LaunchByUtc).ToList();
            var active = market.PlayerLaunchesDueNext.OrderBy(c => c.LaunchByUtc).ToList();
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
                if (contract.IsSeries)
                {
                    int left = market.PlayerLaunchesToFly.Count(c => c.SeriesId == contract.SeriesId) - 1;
                    card.Add(Ui.Label($"Long-term deal: launch {contract.SeriesIndex} of {contract.SeriesCount}" +
                                      (left > 0 ? $", {left} more after this, each due a few months after the last." : ", the last one."),
                        "muted", "contract-line"));
                }

                var option = BestOwnOption(contract);
                bool feasible = option.Exists && option.CapacityKg >= contract.PayloadKg;
                var row = Ui.Row("contract-bid");
                row.Add(Ui.Label(feasible
                    ? $"Suggested: {option.Rocket.Name} from {option.Site.Name} ({Format.Tonnes(option.CapacityKg)} capacity)."
                    : WhyNotBigger(contract) ?? "None of your rockets can fly this right now. Improve a design in the Hangar.", feasible ? "good" : "warn"));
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
                    else if (c.Type == ContractType.Launch && c.LaunchedUtc != null)
                    {
                        outcome = $"Lost in a launch failure {c.LaunchedUtc:d MMM yyyy}; paid only the advance of {Format.Money(c.AdvanceMillions)}";
                        style = "warn";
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

        // ----- World news -----------------------------------------------------------------------------

        private void BuildNews(ContractMarket market)
        {
            var now = market.NowUtc;
            var active = market.ActiveEvents.OrderBy(e => e.EndUtc).ToList();
            _content.Add(Ui.Label("HAPPENING NOW", "section"));
            if (active.Count == 0)
            {
                _content.Add(Ui.Label("A quiet time: no budget cuts, groundings or market swings right now.", "muted", "wrap"));
            }
            foreach (var e in active)
            {
                var card = Ui.Element("stage-card", "news-card");
                Ui.SetClass(card, "news-card--player", e.AffectsPlayer);
                var top = Ui.Row("news-card-top");
                top.Add(Ui.Label(e.Title, "stage-title"));
                top.Add(Ui.Element("spacer"));
                top.Add(Ui.Label(e.EndUtc > e.StartUtc ? $"until {e.EndUtc:MMM yyyy}" : $"{e.StartUtc:d MMM yyyy}", "muted"));
                card.Add(top);
                card.Add(Ui.Label(e.Effect + ".", NewsTone(e), "wrap"));
                card.Add(Ui.Label(e.Text, "muted", "wrap"));
                _content.Add(card);
            }

            var past = market.Events.Where(e => !e.IsActive(now)).OrderByDescending(e => e.StartUtc).Take(40).ToList();
            if (past.Count > 0)
            {
                _content.Add(Ui.Label("EARLIER", "section"));
                foreach (var e in past)
                {
                    var row = Ui.Row("news-row");
                    row.Add(Ui.Label(e.StartUtc.ToString("MMM yyyy"), "muted", "news-date"));
                    row.Add(Ui.Label(e.Kind == WorldEventKind.News ? e.Title : $"{e.Title}: {Lower(e.Effect)}", "wrap", "news-text"));
                    _content.Add(row);
                }
            }
            _content.Add(Ui.Label("Governments cut and boost their space budgets, rockets that fail can be grounded while the cause is " +
                                  "found, the Sun sometimes knocks out satellites (radiation-hardened ones fare far better), and " +
                                  "investors swing between greed and fear. All of it is a game's rough take on how the world works.",
                "muted", "finance-footnote", "wrap"));
        }

        private static string Lower(string text) => string.IsNullOrEmpty(text) ? "" : char.ToLowerInvariant(text[0]) + text.Substring(1);

        private static string NewsTone(WorldEvent e)
        {
            switch (e.Kind)
            {
                case WorldEventKind.SpaceRace:
                case WorldEventKind.InvestorBoom:
                    return "good";
                case WorldEventKind.News:
                    return "muted";
                default:
                    return "warn";
            }
        }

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
                table.Add(RivalRow(LogoFor(rival), rival.Name, rival.Country, rival.Offers.Length > 0 ? rival.Offers : rival.Kind,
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
