using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The company's ground station network: the price of a pass, who rents antenna time, the stations and their antennas, and
    /// the places a new station could go (shown on the globe while this is open).
    /// </summary>
    public sealed class GroundPanel : HudPart
    {
        private readonly Label _status;
        private readonly ScrollView _content;
        private string _builtKey;

        public GroundPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "ground"))
        {
            Ui.Header(Root, "Ground stations", () => Visible = false, Core.Graphics.UiIcon.Dish);
            Root.Add(Ui.Label("Rent antenna time to other companies' satellites: each pass is a few minutes of contact to download pictures and " +
                              "send commands. Polar satellites, most of the market, pass over the far north and south on every orbit; the " +
                              "tropics see the low-inclination and geostationary ones. Free sites show as grey dots on the globe.",
                "subtitle", "wrap"));
            _status = Ui.Label("", "hint", "ground-status");
            Root.Add(_status);
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("ground-content");
            Root.Add(_content);
            Visible = false;
        }

        public override bool Visible
        {
            get => base.Visible;
            set
            {
                base.Visible = value;
                // The free sites show on the globe while the player is choosing.
                if (Game != null) Game.ShowGroundSiteChoices = value;
            }
        }

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            // Never rebuild under a dragged slider.
            if (Root.panel != null && Root.panel.GetCapturingElement(PointerId.mousePointerId) != null) return;
            var market = Game.Market;
            var company = Game.Company;
            string key = $"{Game.Session}|{market.GroundVersion}|{company.Research.Version}|{(int)company.FundsMillions}|{(int)market.PlayerReputation}|" +
                         $"{Game.Clock.NowUtc:yyyyMM}";
            if (key == _builtKey) return;
            _builtKey = key;
            Build(market);
        }

        private void Build(ContractMarket market)
        {
            _content.Clear();
            var now = Game.Clock.NowUtc;
            var stations = market.GroundStations;
            var month = market.EstimateGroundMonth(now);
            SetStatus(market, month, stations.Count);

            if (!market.CanBuildGroundStations && stations.Count == 0)
            {
                var row = Ui.Row("ground-locked");
                row.Add(Ui.Label("Research Ground stations to build your own.", "warn", "wrap"));
                row.Add(Ui.Element("spacer"));
                row.Add(Ui.Button("Open Research", () =>
                {
                    Hud.ShowResearch(true);
                    Hud.Research.Select(Tech.GroundStations);
                }, "btn--small"));
                _content.Add(row);
                return;
            }

            if (stations.Count > 0)
            {
                // Price of a pass on a log scale around the going rate.
                var priceRow = Ui.Field(_content, "Price a pass");
                float reference = (float)ContractMarket.ReferencePassPriceThousands;
                var priceValue = Ui.Label(PriceText(market.PassPriceThousands), "value-label", "ground-price");
                var estimate = Ui.Label(EstimateText(month), "muted", "wrap");
                var slider = Ui.Slider(Mathf.Log10((float)ContractMarket.MinPassPriceShare), Mathf.Log10((float)ContractMarket.MaxPassPriceShare),
                    Mathf.Log10((float)(market.PassPriceThousands / reference)), e =>
                    {
                        double price = System.Math.Round(reference * Mathf.Pow(10, e.newValue) * 100) / 100;
                        market.SetPassPrice(price);
                        priceValue.text = PriceText(market.PassPriceThousands);
                        var m = market.EstimateGroundMonth(Game.Clock.NowUtc);
                        estimate.text = EstimateText(m);
                        SetStatus(market, m, market.GroundStations.Count);
                    });
                priceRow.Add(slider);
                priceRow.Add(priceValue);
                _content.Add(estimate);

                _content.Add(Ui.Label("WHO RENTS GROUND TIME", "section"));
                foreach (var seg in month.Segments) _content.Add(SegmentRow(seg));
                _content.Add(Ui.Label("Satellites renting ground time grow about 7% a year, faster than other networks add antennas.", "muted", "wrap"));
            }

            _content.Add(Ui.Label("YOUR STATIONS", "section"));
            if (stations.Count == 0) _content.Add(Ui.Label("None yet. Build one below: the far north is the place to start.", "muted", "wrap"));
            foreach (var s in stations) _content.Add(StationCard(market, s));

            if (!market.CanBuildGroundStations) return;
            _content.Add(Ui.Label("BUILD A STATION", "section"));
            _content.Add(Ui.Label($"A station comes with its first antenna. More antennas cost {Format.Money(market.AntennaCost)} each and work " +
                                  $"{ContractMarket.AntennaBuildMonths} months after you order them. \"Sees\" is how much of today's market a " +
                                  "site serves well.", "muted", "wrap"));
            foreach (var site in GroundSites.All.Where(s => market.StationAt(s.Id) == null).OrderByDescending(s => market.SiteQuality(s, now)))
            {
                _content.Add(SiteRow(market, site, now));
            }
        }

        private void SetStatus(ContractMarket market, GroundMonth month, int stations)
        {
            if (stations == 0)
            {
                Ui.SetText(_status, "No ground stations yet.");
                return;
            }
            int pending = market.GroundStations.Sum(s => s.PendingAntennas + (s.IsReady(Game.Clock.NowUtc) ? 0 : s.Antennas));
            Ui.SetText(_status, $"{stations} station{(stations == 1 ? "" : "s")}, {month.Antennas} working antenna{(month.Antennas == 1 ? "" : "s")}" +
                                (pending > 0 ? $" ({pending} more being built)" : "") +
                                $". Selling {month.SoldPerDay:N0} passes a day ({month.Utilisation * 100:0}% of what the antennas could fly): " +
                                $"{Format.Price(month.RevenueMillions)} a month against {Format.Price(month.UpkeepMillions)} of upkeep.");
        }

        private static string PriceText(double thousands) =>
            $"${thousands * 1000:N0}  ({thousands / ContractMarket.ReferencePassPriceThousands * 100:0}% of the going rate)";

        private static string EstimateText(GroundMonth month)
        {
            string fill = month.Utilisation >= 0.98 ? "Your antennas are fully booked: you could charge more, or add antennas."
                : month.Utilisation < 0.6 ? "Your antennas sit idle much of the day: a lower price brings more customers."
                : "Most of your antenna time is sold.";
            return $"At this price: {month.SoldPerDay:N0} of {month.OfferedPerDay:N0} possible passes a day, {Format.Price(month.RevenueMillions)} a month. {fill}";
        }

        private static VisualElement SegmentRow(GroundSegmentMonth seg)
        {
            var row = Ui.Row("ground-segment");
            row.Add(Ui.Label(GroundSites.SegmentName(seg.Segment), "ground-segment-name"));
            row.Add(Ui.Label($"{seg.Satellites:N0} satellites, {seg.DemandPerDay:N0} passes a day", "muted", "ground-segment-demand"));
            row.Add(Ui.Element("spacer"));
            row.Add(Ui.Label($"you sell {seg.SoldPerDay:N0} ({seg.Share * 100:0.0}%)", seg.SoldPerDay > 0 ? "good" : "muted"));
            return row;
        }

        private VisualElement StationCard(ContractMarket market, GroundStation s)
        {
            var now = Game.Clock.NowUtc;
            var card = Ui.Element("stage-card", "ground-card");
            var top = Ui.Row("ground-card-top");
            top.Add(Ui.Label($"{s.Name}  \u00b7  {s.Site.Country}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            string problem = market.AntennaProblem(s);
            var add = Ui.Button($"Add an antenna ({Format.Money(market.AntennaCost)})", () => market.AddAntenna(s), "btn--small");
            add.SetEnabled(problem == null);
            top.Add(add);
            card.Add(top);
            string state = s.IsReady(now) ? $"{s.Antennas} antenna{(s.Antennas == 1 ? "" : "s")} working" : $"Being built: works from {s.ReadyUtc:MMMM yyyy}";
            if (s.PendingAntennas > 0) state += $", {s.PendingAntennas} more from {s.PendingReadyUtc:MMMM yyyy}";
            card.Add(Ui.Label($"{state}. {Latitude(s.Site)}; sees {market.SiteQuality(s.Site, now) * 100:0}% of the market well. " +
                              $"Upkeep {Format.Price(s.Site.UpkeepMillions + (s.Antennas + s.PendingAntennas) * ContractMarket.AntennaUpkeepMillions)} a month.",
                "muted", "wrap"));
            return card;
        }

        private VisualElement SiteRow(ContractMarket market, GroundSiteInfo site, System.DateTime now)
        {
            var row = Ui.Row("ground-site");
            row.Add(Ui.Label($"{site.Name}, {site.Country}", "ground-site-name"));
            row.Add(Ui.Label($"{Latitude(site)}  \u00b7  sees {market.SiteQuality(site, now) * 100:0}%  \u00b7  {site.BuildMonths} months  \u00b7  " +
                             $"upkeep {Format.Price(site.UpkeepMillions)}/mo", "muted"));
            row.Add(Ui.Element("spacer"));
            string problem = market.GroundStationProblem(site);
            var build = Ui.Button($"Build ({Format.Money(market.GroundStationCostMillions(site))})", () =>
            {
                var station = market.BuildGroundStation(site);
                Hud.Status.Toast($"Building a ground station at {station.Name}: it works from {station.ReadyUtc:MMMM yyyy}.", 5f);
            }, "btn--small");
            build.SetEnabled(problem == null);
            row.Add(build);
            return row;
        }

        private static string Latitude(GroundSiteInfo site) =>
            $"{System.Math.Abs(site.Position.LatitudeDeg):0}\u00b0{(site.Position.LatitudeDeg >= 0 ? "N" : "S")}";
    }
}
