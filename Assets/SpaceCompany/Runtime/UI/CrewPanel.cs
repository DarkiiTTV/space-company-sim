using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Crewed flights: ticket prices and waiting lists for tourist hops, trips to orbit and station visits, which rockets are
    /// human-rated, and a button to plan the next flight.
    /// </summary>
    public sealed class CrewPanel : HudPart
    {
        private readonly Label _status;
        private readonly ScrollView _content;
        private string _builtKey;

        public CrewPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "crew"))
        {
            Ui.Header(Root, "Crew flights", () => Visible = false, Core.Graphics.UiIcon.Crew);
            Root.Add(Ui.Label("Sell seats on your own capsules. People sign up at the start of each month: more when the ticket is " +
                              "cheaper, your name better known and your record clean. Crews fly only on human-rated rockets of your own.",
                "subtitle", "wrap"));
            _status = Ui.Label("", "hint", "crew-status");
            Root.Add(_status);
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("crew-content");
            Root.Add(_content);
            Visible = false;
        }

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            // Never rebuild under a dragged slider.
            if (Root.panel != null && Root.panel.GetCapturingElement(PointerId.mousePointerId) != null) return;
            var market = Game.Market;
            var company = Game.Company;
            string key = $"{Game.Session}|{market.CrewVersion}|{company.Research.Version}|{company.Launches.Count}|{Game.Blueprints.Count}|" +
                         $"{(int)market.PlayerReputation}|{market.CrewGrounded}|{Game.Clock.NowUtc:yyyyMM}";
            if (key == _builtKey) return;
            _builtKey = key;
            Build(market);
        }

        private void Build(ContractMarket market)
        {
            _content.Clear();
            string status = market.CrewGrounded
                ? $"Grounded after losing a crew: no one may fly until {market.CrewGroundedUntilUtc.Value:MMMM yyyy}."
                : market.CrewConfidence < 0.99
                    ? $"Public confidence {market.CrewConfidence * 100:0}% after your last accident: fewer people sign up until it comes back."
                    : "Public confidence is high.";
            if (market.CrewLost > 0) status += $" Lost on your flights so far: {market.CrewLost}.";
            status += $" If a rocket fails, the launch escape system saves the crew {market.CrewAbortSurvival * 100:0}% of the time.";
            Ui.SetText(_status, status);

            foreach (var sales in market.CrewSales) _content.Add(MissionCard(market, sales));
            _content.Add(RocketsCard(market));
        }

        private VisualElement MissionCard(ContractMarket market, CrewSales sales)
        {
            var info = sales.Info;
            var card = Ui.Element("stage-card", "crew-card");
            var top = Ui.Row("crew-card-top");
            top.Add(Ui.Label($"{info.Name}  \u00b7  {info.Seats} seats", "stage-title"));
            top.Add(Ui.Element("spacer"));
            bool canSell = market.CanSellCrew(info.Mission);
            if (canSell)
            {
                top.Add(Ui.Button("Plan a flight", () =>
                {
                    Hud.ShowLaunch(true);
                    Hud.Launch.SelectCrew(info.Mission);
                }, "btn--primary", "btn--small"));
            }
            card.Add(top);
            card.Add(Ui.Label(info.Summary, "muted", "wrap"));

            if (!canSell)
            {
                var missing = market.MissingCrewTech(info.Mission).Select(t => TechTree.Get(t)?.Name ?? t).ToList();
                var row = Ui.Row("crew-locked");
                row.Add(Ui.Label($"Needs research: {string.Join(", ", missing)}.", "warn", "wrap"));
                row.Add(Ui.Element("spacer"));
                string first = market.MissingCrewTech(info.Mission).First();
                row.Add(Ui.Button("Open Research", () =>
                {
                    Hud.ShowResearch(true);
                    Hud.Research.Select(first);
                }, "btn--small"));
                card.Add(row);
                return card;
            }

            // Ticket price on a log scale around the going rate.
            var priceRow = Ui.Field(card, "Ticket");
            float reference = (float)info.ReferenceTicketMillions;
            var priceValue = Ui.Label(PriceText(sales.TicketMillions, reference), "value-label", "crew-price");
            var signUps = Ui.Label("", "muted", "wrap");
            var slider = Ui.Slider(Mathf.Log10((float)ContractMarket.MinTicketShare), Mathf.Log10((float)ContractMarket.MaxTicketShare),
                Mathf.Log10((float)(sales.TicketMillions / reference)), e =>
                {
                    double price = NicePrice(reference * Mathf.Pow(10, e.newValue), reference);
                    market.SetTicketPrice(info.Mission, price);
                    priceValue.text = PriceText(sales.TicketMillions, reference);
                    signUps.text = SignUpText(market, sales);
                });
            priceRow.Add(slider);
            priceRow.Add(priceValue);

            signUps.text = SignUpText(market, sales);
            card.Add(signUps);

            var rivals = market.CrewRivals(info.Mission).Select(r => r.Name).ToList();
            string share = rivals.Count == 0
                ? "No rival sells these seats yet: the buyers are all yours."
                : $"{string.Join(" and ", rivals)} also sell{(rivals.Count == 1 ? "s" : "")} these seats: you get about " +
                  $"{market.CrewMarketShare(info.Mission) * 100:0}% of buyers.";
            card.Add(Ui.Label(share, "muted", "wrap"));

            double full = info.Seats * sales.TicketMillions;
            string flown = sales.Flights == 0 ? "No flights yet."
                : $"Flown {sales.Flights} time{(sales.Flights == 1 ? "" : "s")}, {sales.Passengers} passenger{(sales.Passengers == 1 ? "" : "s")}.";
            card.Add(Ui.Label($"A full flight sells {Format.Price(full)} of tickets; the capsule and crew cost " +
                              $"{Format.Price(SpaceCompanyGame.CrewOperationsMillions(info, false))}, plus the rocket. {flown}", "muted", "wrap"));
            return card;
        }

        private static string PriceText(double ticket, double reference) =>
            $"{Format.Price(ticket)}  ({ticket / reference * 100:0}% of the going rate)";

        /// <summary>Rounds a ticket to steps that read well: $10k for hops, $0.5M for orbit.</summary>
        private static double NicePrice(double millions, double reference)
        {
            double step = reference < 5 ? 0.01 : 0.5;
            return System.Math.Max(step, System.Math.Round(millions / step) * step);
        }

        private static string SignUpText(ContractMarket market, CrewSales sales)
        {
            double perMonth = market.CrewSignUpsPerMonth(sales.Mission);
            string waiting = sales.Ready == 1 ? "1 person is waiting" : $"{sales.Ready} people are waiting";
            string rate = perMonth >= 1 ? $"about {perMonth:0.0} sign up a month" : $"about one signs up every {1 / System.Math.Max(0.01, perMonth):0} months";
            return $"{waiting}; at this price {rate} (a few give up each month while they wait).";
        }

        private VisualElement RocketsCard(ContractMarket market)
        {
            var card = Ui.Element("stage-card", "crew-card");
            card.Add(Ui.Label("Your rockets", "stage-title"));
            card.Add(Ui.Label($"A rocket may carry people once its design has flown {ContractMarket.HumanRatingFlights} times and fails less than " +
                              $"{ContractMarket.HumanRatingMaxFailure * 100:0}% of the time. Test flights of a capsule count.", "muted", "wrap"));
            var own = Game.Blueprints.Where(b => !b.IsHired).ToList();
            if (own.Count == 0)
            {
                card.Add(Ui.Label("You have no rocket designs yet. Design one in the Hangar.", "muted"));
                return card;
            }
            foreach (var bp in own)
            {
                string problem = market.HumanRatingProblem(bp);
                var row = Ui.Row("crew-rocket");
                row.Add(Ui.Label(bp.Name, "crew-rocket-name"));
                row.Add(Ui.Label(problem ?? $"Human-rated: fails {Game.Company.FailureChance(bp) * 100:0.0}% of the time.",
                    problem == null ? "good" : "muted", "wrap"));
                card.Add(row);
            }
            return card;
        }
    }
}
