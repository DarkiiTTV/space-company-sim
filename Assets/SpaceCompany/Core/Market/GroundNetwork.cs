using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>The satellites that rent ground time, grouped by the orbits that decide which stations see them.</summary>
    public enum GroundSegment
    {
        /// <summary>Sun-synchronous and polar orbits (most imaging and weather satellites): seen every orbit from the far north and south.</summary>
        PolarLeo,
        /// <summary>Inclined low orbits around 50° (internet-of-things and broadband constellations): best seen from mid latitudes.</summary>
        MidLeo,
        /// <summary>Low-inclination orbits: seen only from the tropics.</summary>
        LowLeo,
        /// <summary>Geostationary and medium orbits: seen from anywhere below about 70°.</summary>
        HighOrbit,
    }

    /// <summary>A place where a ground station can be built.</summary>
    public sealed class GroundSiteInfo
    {
        public GroundSiteInfo(string id, string name, string country, double latitudeDeg, double longitudeDeg, double costMillions,
            double upkeepMillions, int buildMonths)
        {
            Id = id;
            Name = name;
            Country = country;
            Position = new GeodeticPosition(latitudeDeg, longitudeDeg, 0);
            CostMillions = costMillions;
            UpkeepMillions = upkeepMillions;
            BuildMonths = buildMonths;
        }

        public string Id { get; }
        public string Name { get; }
        public string Country { get; }
        public GeodeticPosition Position { get; }

        /// <summary>Land, buildings, power and a fibre link, with the first antenna.</summary>
        public double CostMillions { get; }

        /// <summary>Staff, power and the fibre link, a month, before antennas.</summary>
        public double UpkeepMillions { get; }

        public int BuildMonths { get; }

        public double AbsLatitude => Math.Abs(Position.LatitudeDeg);
    }

    /// <summary>
    /// Ground station sites, at real places where antennas are built because of what they can see: the Arctic and Antarctic sites
    /// catch every pass of a polar satellite; tropical ones see the low-inclination and geostationary belts.
    /// </summary>
    public static class GroundSites
    {
        public static readonly IReadOnlyList<GroundSiteInfo> All = new[]
        {
            new GroundSiteInfo("svalbard", "Svalbard", "Norway", 78.23, 15.39, 14, 0.12, 8),
            new GroundSiteInfo("tromso", "Troms\u00f8", "Norway", 69.65, 18.96, 9, 0.07, 6),
            new GroundSiteInfo("kiruna", "Kiruna", "Sweden", 67.86, 20.96, 9, 0.07, 6),
            new GroundSiteInfo("inuvik", "Inuvik", "Canada", 68.36, -133.72, 11, 0.09, 7),
            new GroundSiteInfo("fairbanks", "Fairbanks", "United States", 64.84, -147.72, 10, 0.08, 6),
            new GroundSiteInfo("betzdorf", "Betzdorf", "Luxembourg", 49.69, 6.35, 7, 0.06, 5),
            new GroundSiteInfo("goonhilly", "Goonhilly", "United Kingdom", 50.05, -5.18, 7, 0.06, 5),
            new GroundSiteInfo("azores", "Santa Maria, Azores", "Portugal", 36.99, -25.14, 8, 0.06, 6),
            new GroundSiteInfo("virginia", "Virginia coast", "United States", 37.94, -75.46, 7, 0.06, 5),
            new GroundSiteInfo("hawaii", "Hawaii", "United States", 19.82, -155.47, 9, 0.07, 6),
            new GroundSiteInfo("kourou-gs", "Kourou", "French Guiana", 5.25, -52.8, 7, 0.06, 5),
            new GroundSiteInfo("dubai", "Dubai", "United Arab Emirates", 25.2, 55.3, 7, 0.06, 5),
            new GroundSiteInfo("bengaluru", "Bengaluru", "India", 13.03, 77.51, 6, 0.05, 5),
            new GroundSiteInfo("singapore", "Singapore", "Singapore", 1.35, 103.82, 8, 0.07, 5),
            new GroundSiteInfo("okinawa", "Okinawa", "Japan", 26.5, 127.9, 8, 0.07, 6),
            new GroundSiteInfo("mauritius", "Mauritius", "Mauritius", -20.2, 57.5, 8, 0.06, 6),
            new GroundSiteInfo("hartebeesthoek", "Hartebeesthoek", "South Africa", -25.89, 27.69, 6, 0.05, 5),
            new GroundSiteInfo("perth", "Perth", "Australia", -31.8, 115.9, 7, 0.06, 5),
            new GroundSiteInfo("awarua", "Awarua", "New Zealand", -46.53, 168.38, 8, 0.07, 6),
            new GroundSiteInfo("puntaarenas", "Punta Arenas", "Chile", -53.15, -70.9, 9, 0.08, 6),
            new GroundSiteInfo("troll", "Troll, Antarctica", "Norway", -72.01, 2.53, 22, 0.18, 10),
        };

        public static GroundSiteInfo Get(string id) => All.FirstOrDefault(s => s.Id == id);

        public static GroundSiteInfo Nearest(GeodeticPosition position) =>
            All.OrderBy(s => GreatCircle.DistanceM(position, s.Position)).First();

        public static readonly GroundSegment[] Segments = { GroundSegment.PolarLeo, GroundSegment.MidLeo, GroundSegment.LowLeo, GroundSegment.HighOrbit };

        public static string SegmentName(GroundSegment segment)
        {
            switch (segment)
            {
                case GroundSegment.PolarLeo: return "Polar and sun-synchronous orbits";
                case GroundSegment.MidLeo: return "Inclined low orbits (around 50\u00b0)";
                case GroundSegment.LowLeo: return "Low-inclination orbits";
                default: return "Geostationary and medium orbits";
            }
        }

        /// <summary>
        /// How well a site serves a group of satellites, 0 to 1: roughly the passes a day it sees of each, against the best place
        /// on Earth for them. A polar satellite passes over Svalbard on every orbit but over the equator only a few times a day.
        /// </summary>
        public static double Fit(GroundSiteInfo site, GroundSegment segment) => Fit(site.AbsLatitude, segment);

        public static double Fit(double absLatitudeDeg, GroundSegment segment)
        {
            double lat = absLatitudeDeg;
            switch (segment)
            {
                case GroundSegment.PolarLeo:
                    return 0.2 + 0.8 * Math.Pow(Clamp01((lat - 25) / 53), 1.5);
                case GroundSegment.MidLeo:
                    if (lat <= 10) return 0.5;
                    if (lat <= 35) return 0.5 + 0.5 * (lat - 10) / 25;
                    if (lat <= 58) return 1;
                    return Clamp01((73 - lat) / 15);
                case GroundSegment.LowLeo:
                    if (lat <= 30) return 1;
                    return Clamp01((48 - lat) / 18);
                default:
                    if (lat <= 60) return 0.9;
                    if (lat <= 76) return 0.9 - 0.7 * (lat - 60) / 16;
                    return 0.05;
            }
        }

        private static double Clamp01(double x) => Math.Max(0, Math.Min(1, x));
    }

    /// <summary>One of the company's ground stations.</summary>
    public sealed class GroundStation
    {
        internal GroundStation(GroundSiteInfo site) => Site = site;

        public GroundSiteInfo Site { get; }
        public string Name => Site.Name;

        /// <summary>When the station (and its first antenna) starts working.</summary>
        public DateTime ReadyUtc { get; internal set; }

        /// <summary>Antennas built, the first one included (they work once the station is ready).</summary>
        public int Antennas { get; internal set; }

        /// <summary>Antennas on order, all working from <see cref="PendingReadyUtc"/>.</summary>
        public int PendingAntennas { get; internal set; }

        public DateTime PendingReadyUtc { get; internal set; }

        public bool IsReady(DateTime nowUtc) => nowUtc >= ReadyUtc;

        /// <summary>Antennas working now.</summary>
        public int WorkingAntennas(DateTime nowUtc) => IsReady(nowUtc) ? Antennas : 0;
    }

    /// <summary>One group of satellites in a month: how many passes they want, what the company offers and sells them.</summary>
    public sealed class GroundSegmentMonth
    {
        public GroundSegment Segment { get; internal set; }

        /// <summary>Satellites in this group that rent ground time.</summary>
        public double Satellites { get; internal set; }

        /// <summary>Passes a day they want.</summary>
        public double DemandPerDay { get; internal set; }

        /// <summary>Passes a day the company's antennas can offer them.</summary>
        public double OfferedPerDay { get; internal set; }

        /// <summary>Passes a day they buy from the company.</summary>
        public double SoldPerDay { get; internal set; }

        public double Share => DemandPerDay > 0 ? SoldPerDay / DemandPerDay : 0;
    }

    /// <summary>The ground network's month: passes sold, money in, money out.</summary>
    public sealed class GroundMonth
    {
        public List<GroundSegmentMonth> Segments { get; } = new List<GroundSegmentMonth>();
        public int Antennas { get; internal set; }
        public double OfferedPerDay => Segments.Sum(s => s.OfferedPerDay);
        public double SoldPerDay => Segments.Sum(s => s.SoldPerDay);

        /// <summary>Share of the passes the antennas could fly that customers bought.</summary>
        public double Utilisation => OfferedPerDay > 0 ? SoldPerDay / OfferedPerDay : 0;

        public double RevenueMillions { get; internal set; }
        public double UpkeepMillions { get; internal set; }
        public double ProfitMillions => RevenueMillions - UpkeepMillions;
    }

    /// <summary>
    /// The company's own ground stations, renting antenna time to every other company's satellites. Satellite operators that
    /// don't run enough stations of their own buy passes: a few minutes of contact to download pictures and send commands. How
    /// many passes a station can sell depends on where it is (polar satellites, most of the market, pass over the far north and
    /// south on every orbit), how many antennas it has, and the price against other networks. The market grows as more
    /// satellites go up, faster than other networks add antennas.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>What a pass usually sells for, in thousands of dollars (about ten minutes of X-band contact with data delivery).</summary>
        public const double ReferencePassPriceThousands = 0.4;

        /// <summary>Prices the player may set, as multiples of the going price.</summary>
        public const double MinPassPriceShare = 0.4, MaxPassPriceShare = 2.5;

        /// <summary>Passes one antenna can fly in a day at the best-placed site, before research and company strengths.</summary>
        public const double PassesPerAntennaDay = 14;

        public const double AntennaCostMillions = 2, AntennaUpkeepMillions = 0.02;
        public const int AntennaBuildMonths = 2, MaxAntennasPerStation = 12;

        /// <summary>Other networks' capacity against demand in 2027, and how fast they add antennas against demand growth.</summary>
        public const double RivalGroundCapacity = 1.1, RivalGroundGrowthPerYear = 0.04;

        /// <summary>Satellites renting ground time grow this much a year.</summary>
        public const double GroundDemandGrowthPerYear = 0.07;

        /// <summary>How strongly buyers react to the price of a pass.</summary>
        public const double PassPriceElasticity = 1.6;

        public const double AssetLifeGroundStation = 20, AssetLifeAntenna = 15;

        /// <summary>Satellites renting ground time in 2027 outside the game's companies, by group, and the passes a day each wants.</summary>
        private static readonly (GroundSegment segment, double satellites, double passes)[] WorldGroundDemand =
        {
            (GroundSegment.PolarLeo, 1_500, 5), (GroundSegment.MidLeo, 700, 3), (GroundSegment.LowLeo, 200, 3), (GroundSegment.HighOrbit, 150, 2),
        };

        private readonly List<GroundStation> _groundStations = new List<GroundStation>();

        public IReadOnlyList<GroundStation> GroundStations => _groundStations;

        /// <summary>What the company charges for a pass, in thousands of dollars.</summary>
        public double PassPriceThousands { get; private set; } = ReferencePassPriceThousands;

        /// <summary>The last month's figures (null before the first month with a station).</summary>
        public GroundMonth LastGroundMonth { get; private set; }

        public int GroundVersion { get; private set; }

        /// <summary>Raised when a station or antenna starts working.</summary>
        public event Action<GroundStation> GroundStationReady;

        /// <summary>Running a ground network takes the know-how.</summary>
        public bool CanBuildGroundStations => _player.Research.Knows(Tech.GroundStations);

        /// <summary>Passes an antenna fits in a day at the best-placed site.</summary>
        public double PassesPerAntenna =>
            PassesPerAntennaDay * _player.FocusInfo.AntennaPassMultiplier * _player.Research.Effect(Tech.NetworkSoftware, 1.15);

        public GroundStation StationAt(string siteId) => _groundStations.FirstOrDefault(s => s.Site.Id == siteId);

        /// <summary>What a new station at a site costs now (with its first antenna).</summary>
        public double GroundStationCostMillions(GroundSiteInfo site) => site.CostMillions * _player.WorldCostFactor;

        public double AntennaCost => AntennaCostMillions * _player.WorldCostFactor;

        public string GroundStationProblem(GroundSiteInfo site)
        {
            if (site == null) return "Pick a site.";
            if (!CanBuildGroundStations) return "Research Ground stations first.";
            if (StationAt(site.Id) != null) return $"You already have a station at {site.Name}.";
            if (!_player.CanAfford(GroundStationCostMillions(site))) return "Not enough cash. Borrow or raise money in Finances.";
            return null;
        }

        public GroundStation BuildGroundStation(GroundSiteInfo site)
        {
            string problem = GroundStationProblem(site);
            if (problem != null) throw new InvalidOperationException(problem);
            double cost = GroundStationCostMillions(site);
            var station = new GroundStation(site) { ReadyUtc = NowUtc.AddMonths(site.BuildMonths), Antennas = 1 };
            _groundStations.Add(station);
            _player.Finances.BuyAsset($"Ground station: {site.Name}", AssetKind.Equipment, cost, AssetLifeGroundStation);
            GroundVersion++;
            Changed(board: false);
            return station;
        }

        public string AntennaProblem(GroundStation station)
        {
            if (station == null) return "Pick a station.";
            if (station.Antennas + station.PendingAntennas >= MaxAntennasPerStation) return $"{station.Name} has room for {MaxAntennasPerStation} antennas.";
            if (!_player.CanAfford(AntennaCost)) return "Not enough cash.";
            return null;
        }

        /// <summary>Orders another antenna for a station; it works in a couple of months.</summary>
        public void AddAntenna(GroundStation station)
        {
            string problem = AntennaProblem(station);
            if (problem != null) throw new InvalidOperationException(problem);
            var ready = NowUtc.AddMonths(AntennaBuildMonths);
            if (station.ReadyUtc > ready) ready = station.ReadyUtc;
            station.PendingReadyUtc = station.PendingAntennas > 0 && station.PendingReadyUtc > ready ? station.PendingReadyUtc : ready;
            station.PendingAntennas++;
            _player.Finances.BuyAsset($"Antenna at {station.Name}", AssetKind.Equipment, AntennaCost, AssetLifeAntenna);
            GroundVersion++;
            Changed(board: false);
        }

        /// <summary>Sets the price of a pass, kept within reason of the going price.</summary>
        public void SetPassPrice(double thousands)
        {
            double clamped = Math.Max(ReferencePassPriceThousands * MinPassPriceShare, Math.Min(ReferencePassPriceThousands * MaxPassPriceShare, thousands));
            if (Math.Abs(clamped - PassPriceThousands) < 1e-9) return;
            PassPriceThousands = clamped;
            GroundVersion++;
            Changed(board: false);
        }

        /// <summary>Satellites renting ground time in a group: the rest of the world's, plus half of the game's operators' fleets.</summary>
        public double GroundSatellites(GroundSegment segment, DateTime nowUtc)
        {
            double world = WorldGroundDemand.First(d => d.segment == segment).satellites * GroundDemandFactor(nowUtc.Year);
            return world + RivalGroundSatellites(segment);
        }

        /// <summary>The game's operators' satellites in a group; they run some stations of their own, so half rent.</summary>
        private double RivalGroundSatellites(GroundSegment segment)
        {
            double count = 0;
            foreach (var r in _rivals)
            {
                // Big launch companies with their own constellations run their own gateways.
                if (r.Launches) continue;
                foreach (var f in r.Fleet)
                {
                    var s = f.Kind == PayloadKind.EarthImaging ? GroundSegment.PolarLeo
                        : f.MassKg < 800 ? GroundSegment.MidLeo : GroundSegment.HighOrbit;
                    if (s == segment) count += f.Count;
                }
            }
            return 0.5 * count;
        }

        /// <summary>The world's satellites renting ground time against 2027.</summary>
        public static double GroundDemandFactor(int year)
        {
            if (year >= Eras.ModernYear) return Math.Pow(1 + GroundDemandGrowthPerYear, year - Eras.ModernYear);
            double t = Math.Max(0, (year - 1957) / 70.0);
            return Math.Max(0.01, t * t);
        }

        /// <summary>Other networks' antennas against demand: they don't keep up with the growth.</summary>
        private static double RivalGroundCapacityShare(int year) =>
            Math.Max(0.6, RivalGroundCapacity * Math.Pow((1 + RivalGroundGrowthPerYear) / (1 + GroundDemandGrowthPerYear), Math.Max(0, year - Eras.ModernYear)));

        /// <summary>How well-placed a site is for the whole market now: its fit to each group of satellites, weighted by their passes.</summary>
        public double SiteQuality(GroundSiteInfo site, DateTime nowUtc)
        {
            double total = 0, weighted = 0;
            foreach (var segment in GroundSites.Segments)
            {
                double demand = GroundSatellites(segment, nowUtc) * PassesWanted(segment);
                total += demand;
                weighted += demand * GroundSites.Fit(site, segment);
            }
            return total > 0 ? weighted / total : 0;
        }

        private static double PassesWanted(GroundSegment segment) => WorldGroundDemand.First(d => d.segment == segment).passes;

        /// <summary>Buyers' pull towards the company: its price and its name.</summary>
        private double GroundAttraction =>
            Math.Pow(ReferencePassPriceThousands / PassPriceThousands, PassPriceElasticity) * (0.5 + PlayerReputation / 100);

        /// <summary>Works out a month of the ground network as things stand, without booking it.</summary>
        public GroundMonth EstimateGroundMonth(DateTime nowUtc)
        {
            var month = new GroundMonth { Antennas = _groundStations.Sum(s => s.WorkingAntennas(nowUtc)) };
            var demand = GroundSites.Segments.ToDictionary(s => s, s => GroundSatellites(s, nowUtc) * PassesWanted(s));
            double totalDemand = demand.Values.Sum();
            double rivals = RivalGroundCapacityShare(nowUtc.Year);
            double attraction = GroundAttraction;
            double revenue = 0;
            foreach (var segment in GroundSites.Segments)
            {
                double share = totalDemand > 0 ? demand[segment] / totalDemand : 0;
                // Each antenna's day is split across the groups by how much they want and how well it sees them.
                double offered = _groundStations.Sum(s => s.WorkingAntennas(nowUtc) * PassesPerAntenna * share * GroundSites.Fit(s.Site, segment));
                double others = demand[segment] * rivals;
                double wanted = offered > 0 ? demand[segment] * offered * attraction / (offered * attraction + others) : 0;
                double sold = Math.Min(offered, wanted);
                month.Segments.Add(new GroundSegmentMonth
                {
                    Segment = segment, Satellites = GroundSatellites(segment, nowUtc), DemandPerDay = demand[segment], OfferedPerDay = offered, SoldPerDay = sold,
                });
                revenue += sold * PassPriceThousands * 30.4 / 1000;
            }
            month.RevenueMillions = revenue;
            month.UpkeepMillions = _groundStations.Sum(s => s.Site.UpkeepMillions + (s.Antennas + s.PendingAntennas) * AntennaUpkeepMillions);
            return month;
        }

        /// <summary>A new ground station company starts with two stations: one near home, one in the far north (or south).</summary>
        private void OpenGroundNetwork(DateTime startUtc)
        {
            if (_player.Focus != Business.CompanyFocus.GroundNetwork) return;
            var hq = _player.Profile?.Headquarters ?? GroundSites.Get("betzdorf").Position;
            var home = GroundSites.Nearest(hq);
            var polar = home.AbsLatitude >= 60 ? GroundSites.Get(hq.LatitudeDeg >= 0 ? "puntaarenas" : "svalbard") : GroundSites.Get(hq.LatitudeDeg >= 0 ? "svalbard" : "troll");
            foreach (var site in new[] { home, polar })
            {
                var station = new GroundStation(site) { ReadyUtc = startUtc, Antennas = 2 };
                _groundStations.Add(station);
                _player.Finances.AddExistingAsset(new CompanyAsset($"Ground station: {site.Name}", AssetKind.Equipment, startUtc,
                    site.CostMillions + AntennaCostMillions, AssetLifeGroundStation));
            }
            GroundVersion++;
        }

        /// <summary>The month for the ground network: new antennas start working, passes are sold, the stations are paid for.</summary>
        private void StepGround(DateTime monthUtc)
        {
            if (_groundStations.Count == 0) return;
            foreach (var s in _groundStations)
            {
                bool wasReady = s.IsReady(monthUtc.AddMonths(-1));
                if (s.PendingAntennas > 0 && s.PendingReadyUtc <= monthUtc)
                {
                    s.Antennas += s.PendingAntennas;
                    s.PendingAntennas = 0;
                    GroundStationReady?.Invoke(s);
                }
                else if (!wasReady && s.IsReady(monthUtc))
                {
                    GroundStationReady?.Invoke(s);
                }
            }
            var month = EstimateGroundMonth(monthUtc);
            if (month.RevenueMillions > 1e-6)
                _player.Earn(month.RevenueMillions, LedgerCategory.GroundServices, $"Antenna time: {month.SoldPerDay:N0} passes a day");
            if (month.UpkeepMillions > 1e-6)
                _player.Spend(month.UpkeepMillions, LedgerCategory.StaffAndFacilities, "Ground station staff, power and fibre");
            // Customers who get their data on time talk about it.
            if (month.SoldPerDay > 0) PlayerReputation = Math.Min(99, PlayerReputation + Math.Min(0.5, month.SoldPerDay / 400));
            LastGroundMonth = month;
            GroundVersion++;
        }

        /// <summary>Puts the ground network back as it was saved.</summary>
        internal void RestoreGround(double passPrice, IEnumerable<(string site, DateTime ready, int antennas, int pending, DateTime pendingReady)> stations)
        {
            _groundStations.Clear();
            foreach (var (siteId, ready, antennas, pending, pendingReady) in stations)
            {
                var site = GroundSites.Get(siteId);
                if (site == null) continue;
                _groundStations.Add(new GroundStation(site)
                {
                    ReadyUtc = ready, Antennas = Math.Max(1, antennas), PendingAntennas = Math.Max(0, pending), PendingReadyUtc = pendingReady,
                });
            }
            if (passPrice > 0)
                PassPriceThousands = Math.Max(ReferencePassPriceThousands * MinPassPriceShare, Math.Min(ReferencePassPriceThousands * MaxPassPriceShare, passPrice));
            GroundVersion++;
        }
    }
}
