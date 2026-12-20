using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The big programmes: space stations, the Lunar Gateway, Moon and Mars bases. Each is split into lots that companies bid
    /// on; an agency picks one or more winners per lot, and each gets years of work. Lists programmes on the left
    /// (open, under way, coming) and the chosen programme's lots on the right, with bidding.
    /// </summary>
    public sealed class ProgrammesPanel : HudPart
    {
        /// <summary>Real seconds between rebuilds while the game runs, so buttons and sliders stay put.</summary>
        private const float RebuildSeconds = 1f;

        private const float DefaultBidShare = 0.9f;

        private readonly ScrollView _list;
        private readonly ScrollView _detail;
        private readonly Dictionary<string, float> _bidShares = new Dictionary<string, float>();
        private string _selected;
        private string _message;
        private string _builtKey, _builtFigures;
        private float _builtAt = float.NegativeInfinity;

        public ProgrammesPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "programmes"))
        {
            Ui.Header(Root, "Programmes", () => Visible = false, Core.Graphics.UiIcon.Programmes);
            Root.Add(Ui.Label("Big multi-year work from space agencies. Each programme is split into lots; an agency picks one or " +
                              "more companies per lot on price and reputation, and every winner gets the whole lot at its own price. " +
                              "Research the technologies a lot needs before its bids close.", "subtitle", "wrap"));
            var body = Ui.Row("prog-body");
            _list = new ScrollView(ScrollViewMode.Vertical);
            _list.AddToClassList("prog-list");
            body.Add(_list);
            _detail = new ScrollView(ScrollViewMode.Vertical);
            _detail.AddToClassList("prog-detail");
            body.Add(_detail);
            Root.Add(body);
            Visible = false;
        }

        public override bool Visible
        {
            get => base.Visible;
            set
            {
                if (!value) _message = null;
                base.Visible = value;
            }
        }

        /// <summary>Opens the panel on a programme.</summary>
        public void Select(string programmeId) => _selected = programmeId;

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            var market = Game.Market;
            // Never rebuild under a dragged slider.
            if (Root.panel != null && Root.panel.GetCapturingElement(PointerId.mousePointerId) != null) return;
            int bids = market.Programmes.Sum(p => p.Lots.Sum(l => l.Awards.Count * 7 + (l.PlayerBidMillions != null ? 1 : 0) + l.Retries * 3));
            string key = $"{Game.Session}|{_selected}|{_message}|{market.Programmes.Count}|{bids}";
            string figures = $"{market.Version}|{Game.Company.Research.Version}";
            if (key == _builtKey && (figures == _builtFigures || Time.unscaledTime - _builtAt < RebuildSeconds)) return;
            _builtKey = key;
            _builtFigures = figures;
            _builtAt = Time.unscaledTime;
            Build(market);
        }

        // ----- The list ---------------------------------------------------------------------------------

        private void Build(ContractMarket market)
        {
            var upcoming = market.UpcomingProgrammes.ToList();
            var open = market.Programmes.Where(p => p.HasOpenLots).ToList();
            var running = market.Programmes.Where(p => !p.HasOpenLots).ToList();
            if (_selected == null || (market.Programmes.All(p => p.Id != _selected) && upcoming.All(u => u.programme.Id != _selected)))
            {
                _selected = open.FirstOrDefault()?.Id ?? running.FirstOrDefault()?.Id ?? upcoming.FirstOrDefault().programme?.Id;
            }

            _list.Clear();
            if (open.Count > 0) _list.Add(Ui.Label("TAKING BIDS", "section", "prog-section"));
            foreach (var p in open) _list.Add(ListItem(market, p, null));
            if (running.Count > 0) _list.Add(Ui.Label("UNDER WAY", "section", "prog-section"));
            foreach (var p in running) _list.Add(ListItem(market, p, null));
            if (upcoming.Count > 0) _list.Add(Ui.Label("COMING UP", "section", "prog-section"));
            foreach (var (p, when, waitsFor) in upcoming) _list.Add(ListItem(market, p, when, waitsFor));

            _detail.Clear();
            var chosen = market.Programmes.FirstOrDefault(p => p.Id == _selected);
            if (chosen != null)
            {
                BuildDetail(market, chosen, null, null);
            }
            else
            {
                var (programme, when, waitsFor) = upcoming.FirstOrDefault(u => u.programme.Id == _selected);
                if (programme != null) BuildDetail(market, programme, when, waitsFor);
            }
        }

        private VisualElement ListItem(ContractMarket market, Programme p, DateTime? announce, string waitsFor = null)
        {
            string id = p.Id;
            var item = Ui.Button("", () => _selected = id, "prog-item");
            item.text = "";
            Ui.SetClass(item, "prog-item--selected", id == _selected);
            Ui.SetClass(item, "prog-item--upcoming", announce != null);
            item.Add(Ui.Label(p.Name, "prog-item-name"));
            item.Add(Ui.Label(p.Agency, "prog-item-agency"));

            string status;
            if (announce is DateTime when)
            {
                status = waitsFor != null ? $"After {waitsFor}, {when:MMM yyyy} at the earliest" : $"Expected {when:MMM yyyy}";
            }
            else if (p.HasOpenLots)
            {
                var close = p.Lots.Where(l => l.IsOpen).Min(l => l.BidsCloseUtc);
                int mine = p.Lots.Count(l => l.IsOpen && l.PlayerBidMillions != null);
                status = $"Bids close {close:d MMM yyyy}" + (mine > 0 ? $"  \u00b7  you bid on {mine}" : "");
            }
            else
            {
                int won = p.Lots.Count(l => l.PlayerAward != null);
                status = won > 0 ? $"You work on {won} lot{(won == 1 ? "" : "s")}" : "Work under way";
            }
            var statusLabel = Ui.Label(status, "prog-item-status");
            Ui.SetClass(statusLabel, "prog-item-status--mine", announce == null && p.Lots.Any(l => l.PlayerAward != null || (l.IsOpen && l.PlayerBidMillions != null)));
            item.Add(statusLabel);
            return item;
        }

        // ----- One programme ----------------------------------------------------------------------------

        private void BuildDetail(ContractMarket market, Programme p, DateTime? announce, string waitsFor)
        {
            var head = Ui.Element("prog-head");
            head.Add(Ui.Label(p.Name, "prog-title"));
            head.Add(Ui.Label($"{p.Agency}, {p.Country}", "muted"));
            head.Add(Ui.Label(p.Summary, "wrap", "prog-summary"));
            double total = p.Lots.Sum(l => l.TotalGuideMillions * l.Winners);
            head.Add(Ui.Label((announce is DateTime when
                                  ? (waitsFor != null
                                        ? $"Agencies will announce it once bidding on {waitsFor} is over: {when:MMMM yyyy} at the earliest. "
                                        : $"Agencies plan to announce it in {when:MMMM yyyy}. ") +
                                    $"Bids will then stay open {ProgrammeCatalog.BidMonths} months.  \u00b7  "
                                  : $"Announced {p.AnnouncedUtc:d MMM yyyy}.  \u00b7  ") +
                              $"Worth about {Format.Money(total)} to all winners together.", "muted", "wrap"));
            _detail.Add(head);
            if (_message != null) _detail.Add(Ui.Label(_message, "warn", "wrap", "prog-message"));

            foreach (var lot in p.Lots) _detail.Add(LotCard(market, lot, announce != null));
        }

        private VisualElement LotCard(ContractMarket market, ProgrammeLot lot, bool upcoming)
        {
            var research = Game.Company.Research;
            var award = lot.PlayerAward;
            var card = Ui.Element("lot-card");
            Ui.SetClass(card, "lot-card--mine", award != null);
            Ui.SetClass(card, "lot-card--bid", award == null && lot.IsOpen && lot.PlayerBidMillions != null);
            Ui.SetClass(card, "lot-card--closed", lot.Abandoned || (!lot.IsOpen && award == null));

            var top = Ui.Row("lot-head");
            top.Add(Ui.Label(lot.Name, "lot-name"));
            top.Add(Ui.Label(lot.Kind == LotKind.Development ? "Development" : "Launches", "chip", "lot-chip"));
            top.Add(Ui.Label(lot.Winners == 1 ? "1 winner" : $"{lot.Winners} winners", "chip", "lot-chip"));
            top.Add(Ui.Element("spacer"));
            top.Add(Ui.Label($"Budget {Format.Money(lot.GuideMillions)} {lot.PriceUnit}", "lot-budget"));
            card.Add(top);
            card.Add(Ui.Label(lot.Description, "wrap", "lot-line"));
            card.Add(Ui.Label(lot.Kind == LotKind.Development
                    ? $"{lot.Years} years of work, paid monthly: {Format.Money(lot.TotalGuideMillions)} in all for each winner at the full budget."
                    : $"{lot.Flights} flights over {lot.Years} years, {Format.Tonnes(lot.PayloadKg)} each to {lot.OrbitDescription}. " +
                      $"{Format.Money(lot.TotalGuideMillions)} in all for each winner at the full budget.",
                "muted", "wrap", "lot-line"));

            var needs = Ui.Row("lot-needs");
            needs.Add(Ui.Label(lot.RequiredTech.Count == 0 ? "Needs a rocket that can fly it" : "Needs", "stat-name", "lot-needs-label"));
            foreach (var id in lot.RequiredTech)
            {
                bool known = research.Knows(id);
                var chip = Ui.Label(TechTree.Get(id).Name, "chip", known ? "chip--good" : "chip--out", "lot-tech");
                chip.RegisterCallback<ClickEvent>(_ => OpenResearch(id));
                needs.Add(chip);
            }
            card.Add(needs);

            if (upcoming) return card;

            if (lot.Abandoned)
            {
                card.Add(Ui.Label("Nobody could do this work, so the agency dropped it.", "muted", "lot-line"));
                return card;
            }
            if (lot.IsOpen)
            {
                AddBidding(market, lot, card);
                return card;
            }

            // Awarded.
            string winners = string.Join(", ", lot.Awards.Select(a => $"{(a.IsPlayer ? "you" : a.CompanyName)} ({Format.Money(a.PriceMillions)})"));
            card.Add(Ui.Label($"Won by {winners}  \u00b7  {lot.BidCount} bid{(lot.BidCount == 1 ? "" : "s")}", "lot-line", "lot-winners"));
            if (award != null) AddProgress(market, lot, award, card);
            else if (lot.PlayerBidMillions is double lost)
                card.Add(Ui.Label($"Your bid of {Format.Money(lost)} {lot.PriceUnit} lost.", "muted", "lot-line"));
            return card;
        }

        private void AddBidding(ContractMarket market, ProgrammeLot lot, VisualElement card)
        {
            int rivals = market.RivalsAbleToBid(lot).Count();
            string again = lot.Retries > 0 ? "  \u00b7  nobody could bid last time, so the agency asks again" : "";
            card.Add(Ui.Label($"Bids close {lot.BidsCloseUtc:d MMM yyyy}  \u00b7  " +
                              (rivals == 0 ? "no rival can do it yet" : rivals == 1 ? "1 rival can bid" : $"{rivals} rivals can bid") + again,
                "muted", "lot-line"));

            if (lot.PlayerBidMillions is double mine)
            {
                var mineRow = Ui.Row("lot-bid");
                mineRow.Add(Ui.Label($"Your bid: {Format.Money(mine)} {lot.PriceUnit} ({mine / lot.GuideMillions:P0} of budget).", "contract-mybid"));
                mineRow.Add(Ui.Element("spacer"));
                mineRow.Add(Ui.Button("Withdraw", () =>
                {
                    market.WithdrawLotBid(lot);
                    _message = null;
                }, "btn--small"));
                card.Add(mineRow);
            }

            string problem = market.LotCapabilityProblem(lot);
            if (problem != null)
            {
                card.Add(Ui.Label(problem, "warn", "wrap", "lot-line"));
                return;
            }

            string key = lot.Programme.Id + "/" + lot.Id;
            float share = _bidShares.TryGetValue(key, out var s) ? s : DefaultBidShare;
            var row = Ui.Row("lot-bid", "contract-bid");
            var value = Ui.Label("", "value-label", "lot-bid-value");
            var outlook = Ui.Label("", "muted", "wrap", "lot-line");
            void Show(float f)
            {
                double price = BidFor(lot, f);
                value.text = $"{Format.Money(price)} ({f:P0})";
                outlook.text = Outlook(market, lot, price);
            }
            var slider = Ui.Slider((float)ContractMarket.MinLotBidShare, 1f, share, e =>
            {
                float f = Mathf.Round(e.newValue * 100) / 100;
                _bidShares[key] = f;
                Show(f);
            });
            slider.AddToClassList("contract-slider");
            Show(share);
            row.Add(Ui.Label(lot.PlayerBidMillions == null ? "Your price" : "New price", "stat-name", "contract-bid-label"));
            row.Add(slider);
            row.Add(value);
            row.Add(Ui.Button(lot.PlayerBidMillions == null ? "Place bid" : "Change bid", () =>
            {
                float f = _bidShares.TryGetValue(key, out var v) ? v : DefaultBidShare;
                string why = market.LotBidProblem(lot, BidFor(lot, f));
                if (why != null)
                {
                    _message = why;
                    return;
                }
                market.PlaceLotBid(lot, BidFor(lot, f));
                _message = null;
            }, lot.PlayerBidMillions == null ? "btn--primary" : "btn--small"));
            card.Add(row);
            card.Add(outlook);
        }

        /// <summary>What winning at this price would mean for the company, and how it compares with what rivals usually bid.</summary>
        private static string Outlook(ContractMarket market, ProgrammeLot lot, double price) => Chances(market, lot, price) + Terms(market, lot, price);

        private static string Chances(ContractMarket market, ProgrammeLot lot, double price)
        {
            double? toWin = market.LotWinningBidEstimate(lot);
            if (toWin == null) return "No rival can do this work yet, so any fair bid should win.  ";
            if (toWin.Value < lot.GuideMillions * ContractMarket.MinLotBidShare)
                return "Rivals here are hard to beat on price for a newcomer; reputation and expertise will help.  ";
            return price <= toWin.Value
                ? $"Likely to win: bids under about {Format.Money(toWin.Value)} usually beat the rivals.  "
                : $"Probably too high: bids under about {Format.Money(toWin.Value)} usually beat the rivals.  ";
        }

        private static string Terms(ContractMarket market, ProgrammeLot lot, double price)
        {
            if (lot.Kind == LotKind.Launches)
            {
                return $"Each flight pays {Format.Money(price)} ({ClientContract.AdvanceShare:P0} on signing); you pay for the rocket. " +
                       $"Flights are due every {lot.FlightIntervalMonths} months, the first {lot.FlightIntervalMonths} months after the award.";
            }
            double cost = market.PlayerLotMonthlyCostMillions(lot) * 12;
            double profit = price - cost;
            return $"The work costs you about {Format.Money(cost)} a year (less as you master its technologies): " +
                   (profit >= 0 ? $"about {Format.Money(profit)} a year profit" : $"a loss of about {Format.Money(-profit)} a year") +
                   $", plus science, reputation and expertise. A lot takes a contract slot at mission control.";
        }

        private void AddProgress(ContractMarket market, ProgrammeLot lot, LotAward award, VisualElement card)
        {
            var bar = Ui.Element("progress", "lot-progress");
            var fill = Ui.Element("progress-fill");
            bar.Add(fill);
            if (lot.Kind == LotKind.Development)
            {
                int months = lot.Years * 12;
                fill.style.width = Length.Percent(100f * Math.Min(1, award.MonthsPaid / (float)months));
                card.Add(bar);
                double cost = market.PlayerLotMonthlyCostMillions(lot);
                string line = award.Finished
                    ? $"Finished {award.EndUtc:MMM yyyy}. You earned {Format.Money(award.PriceMillions / 12 * award.MonthsPaid)}."
                    : $"Month {award.MonthsPaid} of {months}  \u00b7  {Format.Money(award.PriceMillions / 12)} a month in, about {Format.Money(cost)} out  \u00b7  " +
                      $"due to finish {award.EndUtc:MMM yyyy}";
                card.Add(Ui.Label(line, "good", "wrap", "lot-line"));
                if (award.MonthsPaused > 0 && !award.Finished)
                    card.Add(Ui.Label($"Paused {award.MonthsPaused} month{(award.MonthsPaused == 1 ? "" : "s")} while you had no working factory.", "warn", "lot-line"));
                return;
            }
            var (flown, failed, toFly) = market.FlightsOf(award);
            int all = Math.Max(1, flown + failed + toFly);
            fill.style.width = Length.Percent(100f * (flown + failed) / all);
            card.Add(bar);
            var next = market.PlayerActive.Where(c => c.SeriesId == award.SeriesId).OrderBy(c => c.LaunchByUtc).FirstOrDefault();
            card.Add(Ui.Label($"{flown} of {all} flights flown" + (failed > 0 ? $", {failed} lost" : "") +
                              (next != null ? $"  \u00b7  next due {next.LaunchByUtc:d MMM yyyy}: fly it from the Launch planner" : "  \u00b7  all done"),
                "good", "wrap", "lot-line"));
        }

        private static double BidFor(ProgrammeLot lot, float share) => Math.Round(lot.GuideMillions * share, 1);

        private void OpenResearch(string techId)
        {
            Hud.ShowResearch(true);
            Hud.Research.Select(techId);
        }
    }
}
