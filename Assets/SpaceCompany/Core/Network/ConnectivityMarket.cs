using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceCompany.Core.Network
{
    using Math = System.Math;

    /// <summary>A network's presence in one region: whether it sells there, its price, its customers, and how well it serves them.</summary>
    public sealed class NetworkOffer
    {
        public NetworkOffer(string regionId)
        {
            RegionId = regionId;
            Region = NetworkRegions.Get(regionId);
        }

        public string RegionId { get; }
        public NetworkRegion Region { get; }

        /// <summary>Licensed and selling there.</summary>
        public bool Open { get; internal set; }
        public DateTime OpenedUtc { get; internal set; }

        /// <summary>A rival waiting for its licence starts selling on this date.</summary>
        public DateTime? OpensUtc { get; internal set; }

        /// <summary>Broadband price each month, in dollars.</summary>
        public double PriceUsd { get; internal set; }

        public double Subscribers { get; internal set; }
        public double IotDevices { get; internal set; }

        internal double SubscribersQuarterAgo { get; set; }
        internal double StartPriceUsd { get; set; }

        // Worked out from the satellites, prices and rivals each month (and when the game asks).

        /// <summary>Share of the time customers here have a satellite for broadband, 0 to 1.</summary>
        public double Availability { get; internal set; }
        /// <summary>Share of the time an IoT device here can reach a satellite.</summary>
        public double IotAvailability { get; internal set; }
        public double LatencyFactor { get; internal set; }
        /// <summary>Satellite capacity serving the region, in units (one home each).</summary>
        public double CapacityUnits { get; internal set; }
        /// <summary>1 while there's room for everyone; less as the network fills up and speeds drop.</summary>
        public double Congestion { get; internal set; } = 1;
        /// <summary>What customers think of the broadband service, 0 to about 1.</summary>
        public double Quality { get; internal set; }
        public double IotQuality { get; internal set; }
        /// <summary>Customers who would sign up at today's prices, coverage and competition.</summary>
        public double Demand { get; internal set; }
        public double IotDemand { get; internal set; }

        /// <summary>Capacity the customers use.</summary>
        public double UsedUnits => Subscribers * (Region?.UnitsPerSubscriber ?? 1) + IotDevices * Coverage.UnitsPerIotDevice;

        public double Utilisation => CapacityUnits > 0 ? UsedUnits / CapacityUnits : UsedUnits > 0 ? 10 : 0;
    }

    /// <summary>A company selling connectivity from its satellites: the player's network or a rival's.</summary>
    public sealed class NetworkOperator
    {
        private readonly Dictionary<string, NetworkOffer> _offers = new Dictionary<string, NetworkOffer>();

        public NetworkOperator(string id, string name, bool isPlayer)
        {
            Id = id;
            Name = name;
            IsPlayer = isPlayer;
            foreach (var r in NetworkRegions.All) _offers[r.Id] = new NetworkOffer(r.Id);
        }

        public string Id { get; }
        public string Name { get; internal set; }
        public bool IsPlayer { get; }

        /// <summary>Its communications satellites, by orbit.</summary>
        public List<Shell> Shells { get; } = new List<Shell>();

        public IEnumerable<NetworkOffer> Offers => NetworkRegions.All.Select(r => _offers[r.Id]);
        public NetworkOffer Offer(string regionId) => _offers.TryGetValue(regionId, out var o) ? o : null;

        public bool SellsIot { get; internal set; } = true;

        /// <summary>World-average IoT plan per device each month, in dollars; local prices follow each region's price level.</summary>
        public double IotPriceUsd { get; internal set; } = NetworkRegions.IotBasePriceUsd;

        public double IotLocalPrice(NetworkRegion region) => IotPriceUsd * region.IotPriceIndex;

        /// <summary>Extra capacity from its technology (laser links).</summary>
        public double CapacityMultiplier { get; internal set; } = 1;

        /// <summary>Customers rate its service this much better (a network operations centre).</summary>
        public double QualityBonus { get; internal set; }

        // A rival keeps launching until its constellation reaches its target size.
        internal int GrowthPerMonth { get; set; }
        internal int TargetSatellites { get; set; }
        internal int GrowthShell { get; set; }

        public int Satellites => Shells.Sum(s => s.Count);
        public double Subscribers => Offers.Sum(o => o.Subscribers);
        public double IotDevices => Offers.Sum(o => o.IotDevices);
        public int OpenRegions => Offers.Count(o => o.Open);

        /// <summary>Subscription income each month at today's customers and prices, in millions.</summary>
        public double MonthlyRevenueMillions =>
            Offers.Sum(o => o.Subscribers * o.PriceUsd + o.IotDevices * IotLocalPrice(o.Region)) / 1e6;
    }

    /// <summary>What one month of running the player's network earned and cost.</summary>
    public sealed class NetworkMonth
    {
        public DateTime MonthUtc { get; internal set; }
        public double BroadbandRevenueMillions { get; internal set; }
        public double IotRevenueMillions { get; internal set; }
        /// <summary>Spare capacity sold in bulk to other companies.</summary>
        public double WholesaleRevenueMillions { get; internal set; }
        public double SupportMillions { get; internal set; }
        public double TerminalsMillions { get; internal set; }
        public double GatewaysMillions { get; internal set; }
        public double NewSubscribers { get; internal set; }
        public double NewDevices { get; internal set; }
        public double LostSubscribers { get; internal set; }
        public double ReputationChange { get; internal set; }
        /// <summary>A customer milestone reached this month, or null.</summary>
        public string Milestone { get; internal set; }

        public double RevenueMillions => BroadbandRevenueMillions + IotRevenueMillions + WholesaleRevenueMillions;
        public double CostMillions => SupportMillions + TerminalsMillions + GatewaysMillions;
        public double NetMillions => RevenueMillions - CostMillions;
    }

    /// <summary>The player's side of the network that the market can't see: its satellites, strengths and buildings.</summary>
    public struct PlayerNetworkSetup
    {
        public IReadOnlyList<Shell> Shells;
        /// <summary>Laser links and the like.</summary>
        public double CapacityMultiplier;
        /// <summary>A network operations centre.</summary>
        public double QualityBonus;
        /// <summary>Share of support costs left after a network operations centre's savings.</summary>
        public double SupportCostMultiplier;
        /// <summary>Gateways cost this much more without the company's own ground stations.</summary>
        public double GatewayCostMultiplier;
        /// <summary>The company type's and factory's strengths on comms income, and rented ground time.</summary>
        public double WholesaleMultiplier;
        /// <summary>Share of the usual price the company pays for each new customer's dish (0 means the usual price).</summary>
        public double TerminalCostMultiplier;

        public static PlayerNetworkSetup Default(IReadOnlyList<Shell> shells) => new PlayerNetworkSetup
        {
            Shells = shells, CapacityMultiplier = 1, QualityBonus = 0, SupportCostMultiplier = 1, GatewayCostMultiplier = 1, WholesaleMultiplier = 1,
        };
    }

    /// <summary>
    /// The market for satellite connectivity, region by region. Each month every network's satellites decide how
    /// much of the time it covers each region and how much capacity it has there; customers weigh coverage,
    /// delay, congestion, price and the company's reputation against each other and against doing without, and
    /// move towards the networks they prefer, a few percent a month. The player sets prices and picks regions;
    /// rivals launch, enter new regions and change prices on their own.
    /// </summary>
    public sealed class ConnectivityMarket
    {
        public const string PlayerId = "player";

        // How customers choose: a logit over networks and an outside option (cable, mobile, or nothing).
        private const double OutsideBroadband = 6.7, OutsideIot = 2.8;
        private const double QualityWeight = 7, PriceWeight = 5, BrandWeight = 1.5;
        private const double IotQualityWeight = 3, IotPriceWeight = 2.0, IotBrandWeight = 0.5;

        /// <summary>Share of the gap to demand closed each month as customers sign up, or leave.</summary>
        public const double BroadbandSignUpRate = 0.07, BroadbandChurnRate = 0.12, IotSignUpRate = 0.05, IotChurnRate = 0.08;

        /// <summary>IoT devices work with a satellite in view this share of the time (and better beyond it).</summary>
        public const double IotFullAvailability = 0.6;

        // Running costs, in dollars.
        public const double SupportUsdPerSubscriber = 5, SupportUsdPerDevice = 0.15;
        /// <summary>A dish the company subsidises for each new broadband customer, and a modem for each IoT device.</summary>
        public const double TerminalUsd = 300, IotTerminalUsd = 4;
        /// <summary>Spare capacity sold in bulk, per unit each month.</summary>
        public const double WholesaleUsdPerUnit = 6;
        /// <summary>A rival's network costs this share of its subscription income to run.</summary>
        public const double RivalCostShare = 0.45;

        public const double MinPriceShare = 0.3, MaxPriceShare = 3;
        public const double MinIotPriceUsd = 0.5, MaxIotPriceUsd = 10;

        private static readonly (double customers, string label)[] Milestones =
        {
            (10_000, "10,000 customers"), (100_000, "100,000 customers"), (1_000_000, "a million customers"), (10_000_000, "ten million customers"),
        };

        private readonly List<NetworkOperator> _rivals = new List<NetworkOperator>();
        private readonly Dictionary<string, double> _broadbandPotential = new Dictionary<string, double>();
        private readonly Dictionary<string, double> _iotPotential = new Dictionary<string, double>();
        private readonly Dictionary<string, double> _repOf = new Dictionary<string, double>();

        public ConnectivityMarket(string playerName)
        {
            Player = new NetworkOperator(PlayerId, playerName, isPlayer: true);
            foreach (var r in NetworkRegions.All)
            {
                _broadbandPotential[r.Id] = r.BroadbandPotential;
                _iotPotential[r.Id] = r.IotPotential;
                Player.Offer(r.Id).PriceUsd = r.ReferencePriceUsd;
            }
        }

        /// <summary>A new market on day one, with the networks of the rivals in the game.</summary>
        public static ConnectivityMarket Create(string playerName, IEnumerable<(string id, string name)> rivals, DateTime startUtc)
        {
            var market = new ConnectivityMarket(playerName);
            foreach (var (id, name) in rivals)
            {
                var rival = RivalNetworkCatalog.Create(id, name, startUtc);
                if (rival != null) market._rivals.Add(rival);
            }
            market.Version++;
            return market;
        }

        public NetworkOperator Player { get; }
        public IReadOnlyList<NetworkOperator> Rivals => _rivals;
        public IEnumerable<NetworkOperator> All => new[] { Player }.Concat(_rivals);
        public NetworkOperator RivalNetwork(string id) => _rivals.FirstOrDefault(r => r.Id == id);

        /// <summary>Customers that would buy satellite broadband in a region at a fair price (it grows over the years).</summary>
        public double BroadbandPotential(string regionId) => RawBroadbandPotential(regionId) * DemandFactor;
        public double IotPotential(string regionId) => RawIotPotential(regionId) * IotDemandFactor;

        /// <summary>The potential before <see cref="DemandFactor"/> (what is saved).</summary>
        internal double RawBroadbandPotential(string regionId) => _broadbandPotential.TryGetValue(regionId, out var v) ? v : 0;
        internal double RawIotPotential(string regionId) => _iotPotential.TryGetValue(regionId, out var v) ? v : 0;

        /// <summary>
        /// Share of today's demand that exists in the game's year: 1 in the modern day; in a space-race game, nothing until the
        /// internet arrives (see <see cref="World.Eras.BroadbandDemand"/>).
        /// </summary>
        public double DemandFactor { get; internal set; } = 1;
        public double IotDemandFactor { get; internal set; } = 1;

        /// <summary>While true (a space-race game before 2027), the regions' demand doesn't grow on its own: the era factor grows it.</summary>
        public bool FreezeGrowth { get; internal set; }

        /// <summary>The last month's figures for the player's network.</summary>
        public NetworkMonth LastMonth { get; internal set; }

        /// <summary>Customer milestones already celebrated.</summary>
        public HashSet<string> MilestonesReached { get; } = new HashSet<string>();

        /// <summary>Goes up whenever anything changes.</summary>
        public int Version { get; private set; }

        internal void AddRestoredRival(NetworkOperator rival) => _rivals.Add(rival);

        internal void SetPotential(string regionId, double broadband, double iot)
        {
            _broadbandPotential[regionId] = broadband;
            _iotPotential[regionId] = iot;
        }

        // ----- Player actions --------------------------------------------------------------------

        /// <summary>Starts selling in a region (the caller pays the licence).</summary>
        public void OpenRegion(string regionId, DateTime nowUtc)
        {
            var offer = Player.Offer(regionId) ?? throw new ArgumentException("No such region.", nameof(regionId));
            if (offer.Open) return;
            offer.Open = true;
            offer.OpenedUtc = nowUtc;
            if (offer.PriceUsd <= 0) offer.PriceUsd = offer.Region.ReferencePriceUsd;
            Version++;
        }

        /// <summary>Stops selling in a region: its customers are lost.</summary>
        public double CloseRegion(string regionId)
        {
            var offer = Player.Offer(regionId);
            if (offer == null || !offer.Open) return 0;
            double lost = offer.Subscribers + offer.IotDevices;
            offer.Open = false;
            offer.Subscribers = 0;
            offer.IotDevices = 0;
            offer.SubscribersQuarterAgo = 0;
            Version++;
            return lost;
        }

        public void SetPrice(string regionId, double priceUsd)
        {
            var offer = Player.Offer(regionId);
            if (offer == null) return;
            double reference = offer.Region.ReferencePriceUsd;
            offer.PriceUsd = Math.Round(Clamp(priceUsd, reference * MinPriceShare, reference * MaxPriceShare));
            Version++;
        }

        /// <summary>Moves every broadband price by a share (0.05 = 5% up).</summary>
        public void ChangeAllPrices(double share)
        {
            foreach (var offer in Player.Offers) SetPrice(offer.RegionId, offer.PriceUsd * (1 + share));
        }

        public void SetIotPrice(double priceUsd)
        {
            Player.IotPriceUsd = Math.Round(Clamp(priceUsd, MinIotPriceUsd, MaxIotPriceUsd), 2);
            Version++;
        }

        /// <summary>The next price up or down from a price: steps of about 5%, in whole dollars.</summary>
        public static double PriceStep(double priceUsd, int direction)
        {
            double now = Math.Round(priceUsd);
            double next = Math.Round(priceUsd * (1 + 0.05 * direction));
            if (next == now) next = now + direction;
            return Math.Max(1, next);
        }

        // ----- Working it out --------------------------------------------------------------------

        /// <summary>
        /// Works out coverage, capacity, quality and demand for every network in every region, without moving any
        /// customers. The market does this each month; the game can call it to show what a launch changes.
        /// </summary>
        public void Recompute(PlayerNetworkSetup player, double playerReputation, Func<string, double> rivalReputation = null)
        {
            ApplySetup(player);
            _repOf.Clear();
            _repOf[PlayerId] = playerReputation;
            foreach (var r in _rivals) _repOf[r.Id] = rivalReputation?.Invoke(r.Id) ?? 60;

            foreach (var op in All) ComputeService(op);
            foreach (var region in NetworkRegions.All) ComputeDemand(region);
        }

        private void ApplySetup(PlayerNetworkSetup player)
        {
            Player.Shells.Clear();
            if (player.Shells != null) Player.Shells.AddRange(player.Shells.Where(s => s.Count > 0));
            Player.CapacityMultiplier = player.CapacityMultiplier <= 0 ? 1 : player.CapacityMultiplier;
            Player.QualityBonus = player.QualityBonus;
        }

        private void ComputeService(NetworkOperator op)
        {
            var regions = NetworkRegions.All;
            var capacity = regions.ToDictionary(r => r.Id, r => 0.0);
            foreach (var shell in op.Shells)
            {
                if (shell.IsGeostationary)
                {
                    // A geostationary satellite splits its capacity between the regions it sees where the company sells.
                    var served = regions.Where(r => op.Offer(r.Id).Open && Coverage.GeostationaryServes(shell, r)).ToList();
                    double weight = served.Sum(r => BroadbandPotential(r.Id) * r.UnitsPerSubscriber);
                    if (weight <= 0) continue;
                    double units = Coverage.CapacityUnits(shell) * op.CapacityMultiplier;
                    foreach (var r in served) capacity[r.Id] += units * BroadbandPotential(r.Id) * r.UnitsPerSubscriber / weight;
                }
                else
                {
                    foreach (var pair in Coverage.CapacityByRegion(shell, regions, op.CapacityMultiplier)) capacity[pair.Key] += pair.Value;
                }
            }
            foreach (var region in regions)
            {
                var offer = op.Offer(region.Id);
                var broadband = Coverage.InRegion(op.Shells, region, NetworkProduct.Broadband);
                var iot = Coverage.InRegion(op.Shells, region, NetworkProduct.IoT);
                offer.Availability = broadband.Availability;
                offer.LatencyFactor = broadband.LatencyFactor;
                offer.IotAvailability = iot.Availability;
                offer.CapacityUnits = capacity[region.Id];
                double used = offer.UsedUnits;
                offer.Congestion = offer.CapacityUnits <= 0 ? 0 : used <= offer.CapacityUnits ? 1 : Math.Pow(offer.CapacityUnits / used, 0.7);
                offer.Quality = Math.Min(1.1, BroadbandUptake(offer.Availability) * offer.LatencyFactor * offer.Congestion * (1 + op.QualityBonus));
                offer.IotQuality = op.SellsIot ? Math.Min(1.1, IotUptake(offer.IotAvailability) * offer.Congestion * (1 + op.QualityBonus)) : 0;
            }
        }

        /// <summary>How much broadband customers care about coverage: nobody signs up below 50% of the time, most do above 95%.</summary>
        public static double BroadbandUptake(double availability)
        {
            double x = Clamp((availability - 0.5) / 0.45, 0, 1);
            return x * x;
        }

        /// <summary>IoT devices only need a satellite now and then.</summary>
        public static double IotUptake(double availability) => Clamp(availability / IotFullAvailability, 0, 1);

        private void ComputeDemand(NetworkRegion region)
        {
            double sum = 0, iotSum = 0;
            var weights = new List<(NetworkOffer offer, double w, double wi)>();
            foreach (var op in All)
            {
                var offer = op.Offer(region.Id);
                if (!offer.Open)
                {
                    offer.Demand = 0;
                    offer.IotDemand = 0;
                    continue;
                }
                double brand = (Rep(op.Id) - 50) / 50;
                double uptake = BroadbandUptake(offer.Availability) * (offer.CapacityUnits > 0 ? 1 : 0);
                double w = uptake <= 0 ? 0 : uptake * Math.Exp(QualityWeight * offer.Quality -
                    PriceWeight * Math.Log(Math.Max(1, offer.PriceUsd) / region.ReferencePriceUsd) + BrandWeight * brand);
                double iotUptake = op.SellsIot ? IotUptake(offer.IotAvailability) * (offer.CapacityUnits > 0 ? 1 : 0) : 0;
                double wi = iotUptake <= 0 ? 0 : iotUptake * Math.Exp(IotQualityWeight * offer.IotQuality -
                    IotPriceWeight * Math.Log(Math.Max(0.01, op.IotLocalPrice(region)) / region.IotReferencePriceUsd) + IotBrandWeight * brand);
                weights.Add((offer, w, wi));
                sum += w;
                iotSum += wi;
            }
            double potential = BroadbandPotential(region.Id), iotPotential = IotPotential(region.Id);
            foreach (var (offer, w, wi) in weights)
            {
                offer.Demand = potential * w / (Math.Exp(OutsideBroadband) + sum);
                offer.IotDemand = iotPotential * wi / (Math.Exp(OutsideIot) + iotSum);
            }
        }

        private double Rep(string id) => _repOf.TryGetValue(id, out var r) ? r : 50;

        // ----- One month -------------------------------------------------------------------------

        /// <summary>
        /// Runs a month: rivals launch, open regions and set prices; coverage and demand are worked out; customers sign
        /// up or leave. Returns what the player's network earned and cost; <paramref name="rivalMoney"/> gets each rival's
        /// subscription income and running costs (in millions) for its books.
        /// </summary>
        public NetworkMonth Step(DateTime monthUtc, PlayerNetworkSetup player, double playerReputation, Func<string, double> rivalReputation,
            Dictionary<string, (double revenue, double costs)> rivalMoney = null)
        {
            foreach (var r in NetworkRegions.All)
            {
                if (FreezeGrowth) continue;
                _broadbandPotential[r.Id] = RawBroadbandPotential(r.Id) * Math.Pow(1 + r.GrowthPerYear, 1 / 12.0);
                _iotPotential[r.Id] = RawIotPotential(r.Id) * Math.Pow(1.10, 1 / 12.0);
            }
            bool quarter = monthUtc.Month % 3 == 1;
            foreach (var rival in _rivals) RivalMonth(rival, monthUtc, quarter);

            Recompute(player, playerReputation, rivalReputation);

            var month = new NetworkMonth { MonthUtc = monthUtc };
            foreach (var op in All)
            {
                double adds = 0, iotAdds = 0, lost = 0;
                foreach (var offer in op.Offers)
                {
                    if (!offer.Open) continue;
                    double gate = Clamp((1.15 - offer.Utilisation) / 0.15, 0, 1);
                    double before = offer.Subscribers;
                    offer.Subscribers = Move(offer.Subscribers, offer.Demand, BroadbandSignUpRate * gate, BroadbandChurnRate);
                    if (offer.Subscribers > before) adds += offer.Subscribers - before;
                    else lost += before - offer.Subscribers;
                    double iotBefore = offer.IotDevices;
                    offer.IotDevices = Move(offer.IotDevices, offer.IotDemand, IotSignUpRate * gate, IotChurnRate);
                    if (offer.IotDevices > iotBefore) iotAdds += offer.IotDevices - iotBefore;
                    if (quarter) offer.SubscribersQuarterAgo = offer.Subscribers;
                }

                double broadband = op.Offers.Sum(o => o.Subscribers * o.PriceUsd) / 1e6;
                double iotIncome = op.Offers.Sum(o => o.IotDevices * op.IotLocalPrice(o.Region)) / 1e6;
                double gateways = op.Offers.Where(o => o.Open).Sum(o => o.Region.GatewayMonthlyMillions);
                if (op.IsPlayer)
                {
                    month.BroadbandRevenueMillions = broadband;
                    month.IotRevenueMillions = iotIncome;
                    month.NewSubscribers = adds;
                    month.NewDevices = iotAdds;
                    month.LostSubscribers = lost;
                    double support = op.Offers.Sum(o => o.Subscribers * SupportUsdPerSubscriber + o.IotDevices * SupportUsdPerDevice) / 1e6;
                    month.SupportMillions = support * (player.SupportCostMultiplier <= 0 ? 1 : player.SupportCostMultiplier);
                    month.TerminalsMillions = (adds * TerminalUsd * (player.TerminalCostMultiplier <= 0 ? 1 : player.TerminalCostMultiplier) +
                                               iotAdds * IotTerminalUsd) / 1e6;
                    month.GatewaysMillions = gateways * (player.GatewayCostMultiplier <= 0 ? 1 : player.GatewayCostMultiplier);
                    month.WholesaleRevenueMillions = WholesaleMillions(player);
                }
                else if (rivalMoney != null)
                {
                    double revenue = broadband + iotIncome;
                    rivalMoney[op.Id] = (revenue, revenue * RivalCostShare + gateways);
                }
            }

            month.ReputationChange = ReputationChange(month);
            LastMonth = month;
            Version++;
            return month;
        }

        private static double Move(double current, double target, double upRate, double downRate)
        {
            double next = target > current ? current + (target - current) * upRate : current + (target - current) * downRate;
            return next < 0.5 ? 0 : next;
        }

        /// <summary>Spare capacity the customers don't use, sold in bulk.</summary>
        private double WholesaleMillions(PlayerNetworkSetup player)
        {
            double raw = Player.Shells.Sum(Coverage.CapacityUnits) * Player.CapacityMultiplier;
            if (raw <= 0) return 0;
            double used = Player.Offers.Sum(o => Math.Min(o.UsedUnits, o.CapacityUnits));
            double multiplier = player.WholesaleMultiplier <= 0 ? 1 : player.WholesaleMultiplier;
            return Math.Max(0, raw - used) * WholesaleUsdPerUnit * multiplier / 1e6;
        }

        /// <summary>
        /// A busy network with happy customers builds the company's name; a congested or patchy one costs it.
        /// Customer milestones add a little more.
        /// </summary>
        private double ReputationChange(NetworkMonth month)
        {
            double subscribers = Player.Subscribers, devices = Player.IotDevices;
            double customers = subscribers + devices / 20;
            if (customers < 1) return 0;
            double quality = subscribers >= 1
                ? Player.Offers.Sum(o => o.Subscribers * o.Quality) / subscribers
                : Player.Offers.Sum(o => o.IotDevices * o.IotQuality) / Math.Max(1, devices);
            double size = Math.Min(1, Math.Sqrt(customers / 50_000));
            double change = Clamp(0.6 * size * (quality - 0.35) / 0.65, -0.6, 0.6);
            foreach (var (count, label) in Milestones)
            {
                if (subscribers + devices / 20 >= count && MilestonesReached.Add(label))
                {
                    change += 2;
                    month.Milestone = label;
                }
            }
            return change;
        }

        // ----- Rivals ----------------------------------------------------------------------------

        private void RivalMonth(NetworkOperator rival, DateTime monthUtc, bool quarter)
        {
            foreach (var offer in rival.Offers)
            {
                if (!offer.Open && offer.OpensUtc != null && offer.OpensUtc <= monthUtc)
                {
                    offer.Open = true;
                    offer.OpenedUtc = monthUtc;
                    offer.OpensUtc = null;
                }
            }
            if (rival.GrowthPerMonth > 0 && rival.Satellites < rival.TargetSatellites && rival.GrowthShell < rival.Shells.Count)
            {
                var shell = rival.Shells[rival.GrowthShell];
                int add = Math.Min(rival.GrowthPerMonth, rival.TargetSatellites - rival.Satellites);
                rival.Shells[rival.GrowthShell] = shell.WithCount(shell.Count + add);
            }
            if (!quarter) return;
            foreach (var offer in rival.Offers)
            {
                if (!offer.Open) continue;
                double before = offer.SubscribersQuarterAgo;
                double growth = before > 0 ? offer.Subscribers / before - 1 : 0;
                double price = offer.PriceUsd;
                if (offer.Utilisation > 0.95) price *= 1.03;
                else if (growth < -0.01) price *= 0.97;
                else if (growth > 0.05) price *= 1.01;
                double start = offer.StartPriceUsd > 0 ? offer.StartPriceUsd : offer.PriceUsd;
                offer.PriceUsd = Math.Round(Clamp(price, start * 0.6, start * 1.5));
            }
        }

        /// <summary>
        /// The player bought a rival: its satellites (returned, to become the player's) and its customers move over.
        /// Regions it sold in open for the player, at the rival's prices where the player didn't sell yet.
        /// </summary>
        public IReadOnlyList<Shell> TakeOver(string rivalId, DateTime nowUtc)
        {
            var rival = RivalNetwork(rivalId);
            if (rival == null) return new Shell[0];
            foreach (var offer in rival.Offers)
            {
                if (!offer.Open && offer.Subscribers <= 0 && offer.IotDevices <= 0) continue;
                var mine = Player.Offer(offer.RegionId);
                if (!mine.Open)
                {
                    mine.Open = true;
                    mine.OpenedUtc = nowUtc;
                    mine.PriceUsd = offer.PriceUsd;
                }
                mine.Subscribers += offer.Subscribers;
                mine.IotDevices += offer.IotDevices;
            }
            _rivals.Remove(rival);
            Version++;
            return rival.Shells.ToList();
        }

        /// <summary>
        /// A rival's new satellites reach orbit and join its network: added to a shell in the same orbit (each satellite's mass
        /// averaged, so the capacity adds up), or as a new shell.
        /// </summary>
        public void AddRivalSatellites(string rivalId, Shell shell)
        {
            var rival = RivalNetwork(rivalId);
            if (rival == null || shell.Count <= 0) return;
            for (int i = 0; i < rival.Shells.Count; i++)
            {
                var s = rival.Shells[i];
                if (s.IsGeostationary || shell.IsGeostationary) continue;
                if (Math.Abs(s.AltitudeKm - shell.AltitudeKm) > 1 || Math.Abs(s.InclinationDeg - shell.InclinationDeg) > 0.1) continue;
                int count = s.Count + shell.Count;
                double mass = (s.MassKg * s.Count + shell.MassKg * shell.Count) / count;
                rival.Shells[i] = new Shell(s.AltitudeKm, s.InclinationDeg, count, mass, s.LongitudeDeg, s.CapacityFactor, s.ElevationReliefDeg, s.LatencyBonus);
                Version++;
                return;
            }
            rival.Shells.Add(shell);
            Version++;
        }

        /// <summary>
        /// Satellites of rival networks knocked out (a solar storm): about this share of each shell, more in medium orbit and
        /// less in geostationary orbit. Returns how many were lost.
        /// </summary>
        public int LoseRivalSatellites(double share)
        {
            int lost = 0;
            foreach (var rival in _rivals)
            {
                for (int i = 0; i < rival.Shells.Count; i++)
                {
                    var s = rival.Shells[i];
                    double p = share * (s.IsGeostationary ? 0.5 : s.AltitudeKm > 2_000 ? 1.6 : 1);
                    int n = (int)Math.Round(s.Count * p);
                    if (n <= 0) continue;
                    lost += n;
                    rival.Shells[i] = new Shell(s.AltitudeKm, s.InclinationDeg, Math.Max(0, s.Count - n), s.MassKg, s.LongitudeDeg,
                        s.CapacityFactor, s.ElevationReliefDeg, s.LatencyBonus);
                }
                rival.Shells.RemoveAll(s => s.Count <= 0);
            }
            if (lost > 0) Version++;
            return lost;
        }

        /// <summary>Subscription income and running costs a rival's network brings in each month right now (millions).</summary>
        public (double revenue, double costs) RivalRunRate(string rivalId)
        {
            var rival = RivalNetwork(rivalId);
            if (rival == null) return (0, 0);
            double revenue = rival.MonthlyRevenueMillions;
            double gateways = rival.Offers.Where(o => o.Open).Sum(o => o.Region.GatewayMonthlyMillions);
            return (revenue, revenue * RivalCostShare + gateways);
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>The networks rival companies run on day one (customer numbers and prices are game estimates).</summary>
    public static class RivalNetworkCatalog
    {
        /// <summary>SpaceX's satellites pass traffic by laser: the quickest connection there is.</summary>
        public const double SpaceXLatencyBonus = 0.08;

        public static NetworkOperator Create(string rivalId, string name, DateTime startUtc)
        {
            switch (rivalId)
            {
                case "spacex": return SpaceX(name, startUtc);
                case "skyweave": return Skyweave(name);
                default: return null;
            }
        }

        private static NetworkOperator SpaceX(string name, DateTime startUtc)
        {
            var op = new NetworkOperator("spacex", name, isPlayer: false) { SellsIot = false, GrowthPerMonth = 120, TargetSatellites = 12_000 };
            op.Shells.Add(new Shell(550, 53, 4_400, 800, latencyBonus: SpaceXLatencyBonus));
            op.Shells.Add(new Shell(540, 43, 1_800, 800, latencyBonus: SpaceXLatencyBonus));
            op.Shells.Add(new Shell(570, 70, 700, 800, latencyBonus: SpaceXLatencyBonus));
            op.Shells.Add(new Shell(560, 97.6, 1_500, 800, latencyBonus: SpaceXLatencyBonus));
            op.GrowthShell = 0;
            Present(op, "north-america", 120, 3_500);
            Present(op, "latin-america", 55, 1_400);
            Present(op, "europe", 75, 1_600);
            Present(op, "africa", 45, 700);
            Present(op, "middle-east", 80, 250);
            Present(op, "southeast-asia", 45, 600);
            Present(op, "east-asia", 70, 350);
            Present(op, "oceania", 95, 700);
            Present(op, "far-north", 120, 150);
            Present(op, NetworkRegions.Oceans, 400, 110);
            // Licensed in South Asia a year in; never in Russia and Central Asia.
            var southAsia = op.Offer("south-asia");
            southAsia.PriceUsd = southAsia.StartPriceUsd = 30;
            southAsia.OpensUtc = startUtc.AddYears(1);
            return op;
        }

        private static NetworkOperator Skyweave(string name)
        {
            var op = new NetworkOperator("skyweave", name, isPlayer: false) { IotPriceUsd = 2.4 };
            foreach (double lon in new[] { -100.0, -30.0, 25.0, 65.0, 110.0, 150.0 })
            {
                op.Shells.Add(new Shell(Coverage.GeostationaryAltitudeKm, 0, 1, 2_500, lon));
            }
            Present(op, "north-america", 100, 150, 400);
            Present(op, "latin-america", 60, 100, 200);
            Present(op, "europe", 85, 50, 250);
            Present(op, "africa", 50, 30, 150);
            Present(op, "middle-east", 90, 40, 80);
            Present(op, "south-asia", 40, 20, 100);
            Present(op, "southeast-asia", 50, 40, 100);
            Present(op, "east-asia", 80, 20, 60);
            Present(op, "oceania", 100, 30, 60);
            Present(op, NetworkRegions.Oceans, 550, 10, 100);
            return op;
        }

        private static void Present(NetworkOperator op, string regionId, double priceUsd, double subscribersThousands, double iotThousands = 0)
        {
            var offer = op.Offer(regionId);
            offer.Open = true;
            offer.PriceUsd = offer.StartPriceUsd = priceUsd;
            offer.Subscribers = offer.SubscribersQuarterAgo = subscribersThousands * 1000;
            offer.IotDevices = iotThousands * 1000;
        }
    }
}
