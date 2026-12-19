using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The company's own connectivity network: its constellation, the regions it sells in, its prices, and how it
    /// stands against rival networks. Opening a region buys its licence; prices move in steps of about 5%.
    /// </summary>
    public sealed class NetworkPanel : HudPart
    {
        private static readonly string[] Columns = { "Region", "Coverage", "Capacity", "Customers", "Demand", "Your price", "Rivals", "" };

        private const float RebuildSeconds = 1f;

        private readonly Label _customers, _customersNote, _income, _incomeNote, _used, _usedNote, _fleet, _fleetNote;
        private readonly ScrollView _content;
        private string _confirmClose;
        private string _message;
        private string _builtKey, _builtFigures, _setupKey;
        private float _builtAt = float.NegativeInfinity;

        public NetworkPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "network"))
        {
            Ui.Header(Root, "Network", () => Visible = false, Core.Graphics.UiIcon.Network);
            Root.Add(Ui.Label("Sell broadband and IoT messaging from your own communications satellites. Their orbits decide where you can " +
                              "sell; coverage, congestion, delay, your price and your reputation decide how many customers pick you over " +
                              "rivals or doing without.", "subtitle", "wrap"));

            var strip = Ui.Row("standing-strip");
            Tile(strip, "CUSTOMERS", out _customers, out _customersNote);
            Tile(strip, "LAST MONTH", out _income, out _incomeNote);
            Tile(strip, "CAPACITY USED", out _used, out _usedNote);
            Tile(strip, "SATELLITES", out _fleet, out _fleetNote);
            Root.Add(strip);

            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("network-content");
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
                    _confirmClose = null;
                    _message = null;
                }
                if (value && !base.Visible) _setupKey = null;
                base.Visible = value;
            }
        }

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            var market = Game.Market;
            var company = Game.Company;
            var now = Game.Clock.NowUtc;

            // Coverage follows the satellites, research and buildings: work it out again when any of them changes.
            string setup = $"{Game.Session}|{company.Satellites.Count}|{company.Research.Version}|{company.Facilities.Version}|{now:yyyyMM}";
            if (setup != _setupKey)
            {
                _setupKey = setup;
                market.RecomputeNetwork();
                _builtKey = null;
            }

            var network = market.Network;
            RefreshTiles(network, company, now);

            string key = $"{Game.Session}|{_confirmClose}|{_message}|{network.Player.OpenRegions}";
            string figures = $"{network.Version}|{market.Version}";
            if (key == _builtKey && (figures == _builtFigures || Time.unscaledTime - _builtAt < RebuildSeconds)) return;
            _builtKey = key;
            _builtFigures = figures;
            _builtAt = Time.unscaledTime;
            Build(market, network);
        }

        private void RefreshTiles(ConnectivityMarket network, Core.Business.Company company, DateTime now)
        {
            var me = network.Player;
            Ui.SetText(_customers, Format.Count(me.Subscribers));
            Ui.SetText(_customersNote, $"broadband, and {Format.Count(me.IotDevices)} IoT devices.");
            var month = network.LastMonth;
            if (month != null)
            {
                Ui.SetText(_income, Format.Money(month.RevenueMillions));
                Ui.SetText(_incomeNote, $"earned; costs {Format.Money(month.CostMillions)}, net {Format.Change(month.NetMillions)}.");
                Ui.SetClass(_income, "co-up", month.NetMillions > 0);
            }
            else
            {
                Ui.SetText(_income, "-");
                Ui.SetText(_incomeNote, "Figures arrive at the end of each month.");
            }
            double capacity = me.Offers.Where(o => o.Open).Sum(o => o.CapacityUnits);
            double used = me.Offers.Where(o => o.Open).Sum(o => o.UsedUnits);
            Ui.SetText(_used, capacity > 0 ? $"{Math.Min(999, used / capacity * 100):0}%" : "-");
            Ui.SetText(_usedNote, me.OpenRegions == 0 ? "Open a region to start selling." : $"in {me.OpenRegions} region{(me.OpenRegions == 1 ? "" : "s")} you sell in.");
            int satellites = company.SatelliteCount(PayloadKind.Communications, now);
            Ui.SetText(_fleet, satellites.ToString("N0"));
            int orbits = me.Shells.Count;
            Ui.SetText(_fleetNote, satellites == 0 ? "No communications satellites yet." : $"communications satellites in {orbits} orbit{(orbits == 1 ? "" : "s")}.");
        }

        // ----- Building the page -----------------------------------------------------------------------

        private void Build(ContractMarket market, ConnectivityMarket network)
        {
            _content.Clear();
            var me = network.Player;

            var constellationHead = Ui.Row("net-section-head");
            constellationHead.Add(Ui.Label("YOUR CONSTELLATION", "section"));
            constellationHead.Add(Ui.Element("spacer"));
            constellationHead.Add(Ui.Button("Design satellites", () => Hud.ShowSatelliteDesigner(true), "btn--small"));
            _content.Add(constellationHead);
            if (me.Shells.Count == 0)
            {
                _content.Add(Ui.Label("You have no communications satellites in orbit. Design one (better antennas, power and links come from " +
                                      "research), then in Launch pick the design, how many, and an orbit. Low orbits (500-1,200 km) give fast " +
                                      "service and need many satellites; medium orbits (around 8,000 km) cover a lot with a few but are slower. " +
                                      "The inclination decides how far north and south they reach.", "muted", "wrap"));
            }
            foreach (var shell in me.Shells)
            {
                var row = Ui.Row("net-shell");
                row.Add(Ui.Label($"{shell.Count:N0} \u00d7 {Format.Tonnes(shell.MassKg)}", "net-shell-count"));
                row.Add(Ui.Label(shell.Describe(), "net-shell-orbit"));
                double reach = Math.Min(90, (shell.InclinationDeg > 90 ? 180 - shell.InclinationDeg : shell.InclinationDeg) +
                                            Coverage.FootprintDeg(shell, NetworkProduct.Broadband));
                string reachText = shell.IsGeostationary ? shell.OrbitClass : $"{shell.OrbitClass}, reaches {reach:0}\u00b0 N and S";
                row.Add(Ui.Label($"{reachText}; connection {Coverage.LatencyFactor(shell) * 100:0}%", "muted", "net-shell-note"));
                row.Add(Ui.Label($"{Format.Count(Coverage.CapacityUnits(shell) * me.CapacityMultiplier)} units", "net-shell-cap"));
                _content.Add(row);
            }

            _content.Add(Ui.Label("PRICES", "section"));
            var prices = Ui.Row("net-prices");
            prices.Add(Ui.Label("IoT plan", "net-price-name"));
            prices.Add(Ui.Button("\u2212", () => Act(() => market.SetIotPrice(Math.Round(me.IotPriceUsd - 0.1, 2))), "btn--small", "net-step"));
            prices.Add(Ui.Label($"{Format.Usd(me.IotPriceUsd)} a device a month (world average; usual {Format.Usd(NetworkRegions.IotBasePriceUsd)})", "net-price-value"));
            prices.Add(Ui.Button("+", () => Act(() => market.SetIotPrice(Math.Round(me.IotPriceUsd + 0.1, 2))), "btn--small", "net-step"));
            prices.Add(Ui.Element("spacer"));
            prices.Add(Ui.Label("All broadband prices", "net-price-name"));
            prices.Add(Ui.Button("\u22125%", () => Act(() => market.ChangeAllNetworkPrices(-0.05)), "btn--small"));
            prices.Add(Ui.Button("+5%", () => Act(() => market.ChangeAllNetworkPrices(0.05)), "btn--small"));
            _content.Add(prices);

            _content.Add(Ui.Label("REGIONS", "section"));
            var table = Ui.Element("co-table", "net-table");
            var head = Ui.Row("co-row", "co-row--head");
            for (int i = 0; i < Columns.Length; i++) head.Add(Ui.Label(Columns[i], "co-cell", Column(i)));
            table.Add(head);
            foreach (var offer in me.Offers) table.Add(RegionRow(market, network, offer));
            _content.Add(table);
            if (_message != null) _content.Add(Ui.Label(_message, "warn"));

            if (network.Rivals.Count > 0)
            {
                _content.Add(Ui.Label("RIVAL NETWORKS", "section"));
                foreach (var rival in network.Rivals)
                {
                    int regions = rival.OpenRegions;
                    string iot = rival.SellsIot && rival.IotDevices > 0 ? $" and {Format.Count(rival.IotDevices)} IoT devices" : "";
                    string orbits = string.Join(", ", rival.Shells.GroupBy(s => s.OrbitClass).Select(g => $"{g.Sum(s => s.Count):N0} in {g.Key.ToLowerInvariant()}"));
                    _content.Add(Ui.Label($"{rival.Name}: {Format.Count(rival.Subscribers)} subscribers{iot} in {regions} regions; satellites {orbits}.",
                        "muted", "wrap", "net-rival"));
                }
            }

            _content.Add(Ui.Label(
                $"Coverage is the share of the time a satellite is in view (broadband / IoT). Broadband customers won't sign up below 50% and most " +
                $"want 95% or more; IoT devices only need a satellite now and then. Each new broadband customer costs {Format.Usd(ConnectivityMarket.TerminalUsd)} " +
                $"for a dish, support costs {Format.Usd(ConnectivityMarket.SupportUsdPerSubscriber)} a month each, and capacity nobody uses is sold wholesale. " +
                "A busy, reliable network builds your reputation; a congested or patchy one costs it. Customer numbers and prices are game estimates.",
                "muted", "wrap", "finance-footnote"));
        }

        private VisualElement RegionRow(ContractMarket market, ConnectivityMarket network, NetworkOffer offer)
        {
            var region = offer.Region;
            var row = Ui.Row("co-row");
            Ui.SetClass(row, "co-row--you", offer.Open);

            var name = Ui.Element("co-cell", Column(0));
            name.Add(Ui.Label(region.Name, "rival-name"));
            name.Add(Ui.Label(Latitudes(region), "muted", "rival-country"));
            row.Add(name);

            var coverage = Ui.Element("co-cell", Column(1));
            var broadband = Ui.Label($"{offer.Availability * 100:0}% / {offer.IotAvailability * 100:0}%", "co-number");
            Ui.SetClass(broadband, "co-up", offer.Availability >= 0.95);
            Ui.SetClass(broadband, "co-down", offer.Availability < 0.5);
            coverage.Add(broadband);
            if (offer.Availability > 0 && offer.LatencyFactor < 0.99) coverage.Add(Ui.Label("slower link", "muted", "net-sub"));
            row.Add(coverage);

            var capacity = Ui.Element("co-cell", Column(2));
            capacity.Add(Ui.Label(Format.Count(offer.CapacityUnits), "co-number"));
            if (offer.Open && offer.CapacityUnits > 0)
            {
                var use = Ui.Label($"{Math.Min(999, offer.Utilisation * 100):0}% used", "muted", "net-sub");
                Ui.SetClass(use, "co-down", offer.Utilisation > 1);
                capacity.Add(use);
            }
            row.Add(capacity);

            var customers = Ui.Element("co-cell", Column(3));
            customers.Add(Ui.Label(offer.Open ? Format.Count(offer.Subscribers) : "-", "co-number"));
            if (offer.Open && offer.IotDevices >= 1) customers.Add(Ui.Label($"{Format.Count(offer.IotDevices)} IoT", "muted", "net-sub"));
            row.Add(customers);

            var demand = Ui.Element("co-cell", Column(4));
            if (offer.Open)
            {
                demand.Add(Ui.Label(Format.Count(offer.Demand), "co-number"));
                demand.Add(Ui.Label($"{Format.Count(offer.IotDemand)} IoT", "muted", "net-sub"));
            }
            else
            {
                demand.Add(Ui.Label(Format.Count(network.BroadbandPotential(region.Id)), "co-number", "co-plain"));
                demand.Add(Ui.Label("could buy", "muted", "net-sub"));
            }
            row.Add(demand);

            var price = Ui.Row("co-cell", Column(5), "net-price-cell");
            if (offer.Open)
            {
                price.Add(Ui.Button("\u2212", () => Act(() => market.SetNetworkPrice(region.Id, ConnectivityMarket.PriceStep(offer.PriceUsd, -1))), "btn--small", "net-step"));
                var value = Ui.Element("net-price-stack");
                value.Add(Ui.Label(Format.Usd(offer.PriceUsd), "co-number"));
                value.Add(Ui.Label($"usual {Format.Usd(region.ReferencePriceUsd)}", "muted", "net-sub"));
                price.Add(value);
                price.Add(Ui.Button("+", () => Act(() => market.SetNetworkPrice(region.Id, ConnectivityMarket.PriceStep(offer.PriceUsd, 1))), "btn--small", "net-step"));
            }
            else
            {
                var value = Ui.Element("net-price-stack");
                value.Add(Ui.Label(Format.Usd(region.ReferencePriceUsd), "co-number", "co-plain"));
                value.Add(Ui.Label("usual price", "muted", "net-sub"));
                price.Add(value);
            }
            row.Add(price);

            var rivals = Ui.Element("co-cell", Column(6));
            var present = network.Rivals.Select(r => (r, o: r.Offer(region.Id))).Where(x => x.o.Open && x.o.Subscribers >= 1)
                .OrderByDescending(x => x.o.Subscribers).ToList();
            if (present.Count == 0)
            {
                var pending = network.Rivals.FirstOrDefault(r => r.Offer(region.Id).OpensUtc != null);
                rivals.Add(Ui.Label(pending != null ? $"{Short(pending.Name)} from {pending.Offer(region.Id).OpensUtc:MMM yyyy}" : "none yet", "muted", "wrap"));
            }
            foreach (var (r, o) in present.Take(2))
            {
                rivals.Add(Ui.Label($"{Short(r.Name)} {Format.Usd(o.PriceUsd)}, {Format.Count(o.Subscribers)}", "net-rival-cell"));
            }
            row.Add(rivals);

            var action = Ui.Element("co-cell", Column(7), "net-action");
            if (offer.Open)
            {
                if (_confirmClose == region.Id)
                {
                    action.Add(Ui.Button("Keep", () => _confirmClose = null, "btn--small"));
                    action.Add(Ui.Button("Close it", () => Close(market, region.Id), "btn--small", "btn--danger"));
                }
                else
                {
                    action.Add(Ui.Button("Close", () =>
                    {
                        _confirmClose = region.Id;
                        _message = offer.Subscribers + offer.IotDevices >= 1
                            ? $"Closing {region.Name} loses its {Format.Count(offer.Subscribers + offer.IotDevices)} customers and costs reputation."
                            : null;
                    }, "btn--small"));
                }
            }
            else
            {
                string problem = market.NetworkRegionProblem(region.Id);
                var open = Ui.Button($"Open \u00b7 {Format.Money(region.LicenceMillions)}", () => Open(market, region.Id), "btn--small", "btn--primary");
                open.SetEnabled(problem == null);
                open.tooltip = problem ?? $"Licence {Format.Money(region.LicenceMillions)}, then gateways {Format.Money(region.GatewayMonthlyMillions)} a month.";
                action.Add(open);
            }
            row.Add(action);
            return row;
        }

        /// <summary>Runs a button's action and shows its result at once instead of on the next timed rebuild.</summary>
        private void Act(Action action)
        {
            action();
            _builtKey = null;
        }

        private void Open(ContractMarket market, string regionId)
        {
            string problem = market.NetworkRegionProblem(regionId);
            if (problem != null)
            {
                _message = problem;
                return;
            }
            market.OpenNetworkRegion(regionId);
            var region = NetworkRegions.Get(regionId);
            _message = $"Licensed in {region.Name}. Customers sign up over the coming months if your satellites cover them.";
        }

        private void Close(ContractMarket market, string regionId)
        {
            _confirmClose = null;
            market.CloseNetworkRegion(regionId);
            _message = null;
        }

        /// <summary>Where a region's customers are, north to south, so the player can pick an inclination that reaches them.</summary>
        private static string Latitudes(NetworkRegion region)
        {
            if (region.Id == NetworkRegions.Oceans) return "on every ocean";
            double min = region.Points.Min(p => p.lat), max = region.Points.Max(p => p.lat);
            return $"customers {Lat(min)} to {Lat(max)}";
        }

        private static string Lat(double lat) => $"{Math.Abs(lat):0}\u00b0{(lat >= 0 ? "N" : "S")}";

        private static string Short(string name)
        {
            int space = name.IndexOf(' ');
            return space > 0 ? name.Substring(0, space) : name;
        }

        private static string Column(int index) => "net-col-" + index;
    }
}
