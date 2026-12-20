using System;
using SpaceCompany.Core.Finance;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    public enum ContractType
    {
        /// <summary>Launch the client's satellite to an orbit.</summary>
        Launch,
        /// <summary>Build a satellite for the client and deliver it by a date.</summary>
        SatelliteBuild,
        /// <summary>Sell the client a service from your satellites (connectivity or imagery) for some months.</summary>
        Service,
    }

    public enum ClientKind
    {
        Company,
        Government,
        Defence,
        Science,
    }

    public enum ContractStatus
    {
        /// <summary>Taking bids.</summary>
        Open,
        /// <summary>Won by a launch company, waiting for its launch.</summary>
        Awarded,
        Completed,
        /// <summary>The launch failed or the deadline passed.</summary>
        Failed,
        /// <summary>Nobody bid.</summary>
        Expired,
    }

    /// <summary>
    /// A client's request: launch a payload to an orbit, build a satellite, or provide a satellite service.
    /// Companies bid while it is open; the client picks on price and reputation. Launches and builds pay an
    /// advance on signing and the rest on completion; services pay monthly.
    /// </summary>
    public sealed class ClientContract
    {
        /// <summary>Share of the price the client pays when the contract is signed.</summary>
        public const double AdvanceShare = 0.2;

        /// <summary>Share of the price the company pays if it misses the deadline.</summary>
        public const double LatePenaltyShare = 0.3;

        /// <summary>A service dropped early costs this many months of its fee.</summary>
        public const int ServicePenaltyMonths = 3;

        /// <summary>A satellite build for a client.</summary>
        public static ClientContract SatelliteBuild(int id, string clientName, string clientCountry, ClientKind clientKind,
            string payloadName, string payloadType, PayloadKind satelliteKind, double payloadKg, double budgetMillions,
            DateTime postedUtc, DateTime bidsCloseUtc, int buildMonths, int deliveryWindowMonths) =>
            new ClientContract(id, clientName, clientCountry, clientKind, payloadName, payloadType, payloadKg, "", 0, 0, budgetMillions,
                postedUtc, bidsCloseUtc, deliveryWindowMonths, ContractType.SatelliteBuild, satelliteKind, buildMonths);

        /// <summary>A monthly service from the company's satellites; the budget and price are per month.</summary>
        public static ClientContract Service(int id, string clientName, string clientCountry, ClientKind clientKind,
            string serviceName, PayloadKind serviceKind, int months, double monthlyBudgetMillions, DateTime postedUtc, DateTime bidsCloseUtc) =>
            new ClientContract(id, clientName, clientCountry, clientKind, serviceName,
                serviceKind == PayloadKind.EarthImaging ? "Imagery service" : "Connectivity service", 0, "", 0, 0, monthlyBudgetMillions,
                postedUtc, bidsCloseUtc, months, ContractType.Service, serviceKind, 0);

        /// <summary>Any kind of contract, with every field given (loading a saved game, or an order from a company in the market).</summary>
        internal static ClientContract Restore(int id, string clientName, string clientCountry, ClientKind clientKind, string payloadName,
            string payloadType, double payloadKg, string orbitName, double altitudeKm, double inclinationDeg,
            double budgetMillions, DateTime postedUtc, DateTime bidsCloseUtc, int launchWindowMonths, ContractType type,
            PayloadKind satelliteKind, int buildMonths) =>
            new ClientContract(id, clientName, clientCountry, clientKind, payloadName, payloadType, payloadKg, orbitName, altitudeKm,
                inclinationDeg, budgetMillions, postedUtc, bidsCloseUtc, launchWindowMonths, type, satelliteKind, buildMonths);

        private ClientContract(int id, string clientName, string clientCountry, ClientKind clientKind, string payloadName,
            string payloadType, double payloadKg, string orbitName, double altitudeKm, double inclinationDeg,
            double budgetMillions, DateTime postedUtc, DateTime bidsCloseUtc, int launchWindowMonths, ContractType type,
            PayloadKind satelliteKind, int buildMonths)
            : this(id, clientName, clientCountry, clientKind, payloadName, payloadType, payloadKg, orbitName, altitudeKm, inclinationDeg,
                budgetMillions, postedUtc, bidsCloseUtc, launchWindowMonths)
        {
            Type = type;
            SatelliteKind = satelliteKind;
            BuildMonths = buildMonths;
        }

        public ClientContract(int id, string clientName, string clientCountry, ClientKind clientKind, string payloadName,
            string payloadType, double payloadKg, string orbitName, double altitudeKm, double inclinationDeg,
            double budgetMillions, DateTime postedUtc, DateTime bidsCloseUtc, int launchWindowMonths)
        {
            Id = id;
            ClientName = clientName;
            ClientCountry = clientCountry;
            ClientKind = clientKind;
            PayloadName = payloadName;
            PayloadType = payloadType;
            PayloadKg = payloadKg;
            OrbitName = orbitName;
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
            BudgetMillions = budgetMillions;
            PostedUtc = postedUtc;
            BidsCloseUtc = bidsCloseUtc;
            LaunchWindowMonths = launchWindowMonths;
        }

        public ContractType Type { get; } = ContractType.Launch;

        /// <summary>For a build, the kind of satellite; for a service, the satellites it needs.</summary>
        public PayloadKind SatelliteKind { get; } = PayloadKind.Customer;

        /// <summary>For a build, the months it takes to build.</summary>
        public int BuildMonths { get; }

        public int Id { get; }
        public string ClientName { get; }
        public string ClientCountry { get; }
        public ClientKind ClientKind { get; }
        public string PayloadName { get; }
        /// <summary>What the payload is, e.g. "Earth imaging satellite".</summary>
        public string PayloadType { get; }
        public double PayloadKg { get; }
        /// <summary>Short name for the orbit, e.g. "Sun-synchronous".</summary>
        public string OrbitName { get; }
        public double AltitudeKm { get; }
        public double InclinationDeg { get; }

        /// <summary>The most the client will pay.</summary>
        public double BudgetMillions { get; internal set; }
        public DateTime PostedUtc { get; }
        public DateTime BidsCloseUtc { get; }
        /// <summary>Months from signing to the deadline (launch or delivery), or how long a service runs.</summary>
        public int LaunchWindowMonths { get; }

        /// <summary>How long a service runs.</summary>
        public int ServiceMonths => Type == ContractType.Service ? LaunchWindowMonths : 0;

        public ContractStatus Status { get; internal set; } = ContractStatus.Open;

        /// <summary>Id of the winning company (<see cref="ContractMarket.PlayerId"/> for the player).</summary>
        public string WinnerId { get; internal set; }
        public string WinnerName { get; internal set; }
        public double PriceMillions { get; internal set; }
        public DateTime AwardedUtc { get; internal set; }

        /// <summary>The deadline: launch by, deliver by, or (for a service) when it ends.</summary>
        public DateTime LaunchByUtc { get; internal set; }
        public DateTime DueUtc => LaunchByUtc;

        /// <summary>When it was flown, delivered or finished.</summary>
        public DateTime? LaunchedUtc { get; internal set; }

        /// <summary>When a rival plans to fly or deliver it.</summary>
        internal DateTime ScheduledLaunchUtc { get; set; }

        /// <summary>When the player's factory finishes building it.</summary>
        public DateTime BuildDoneUtc { get; internal set; }

        /// <summary>The next monthly payment of a running service.</summary>
        public DateTime NextPaymentUtc { get; internal set; }

        /// <summary>The player's bid, if any.</summary>
        public double? PlayerBidMillions { get; internal set; }

        /// <summary>How many companies bid (known once bids close).</summary>
        public int BidCount { get; internal set; }

        /// <summary>For one launch of a long-term deal: the deal's id, which launch this is, and how many there are. 0 otherwise.</summary>
        public int SeriesId { get; internal set; }
        public int SeriesIndex { get; internal set; }
        public int SeriesCount { get; internal set; }
        public bool IsSeries => SeriesId != 0;

        /// <summary>
        /// The company in the market that placed the order (a rival's id, or <see cref="ContractMarket.PlayerId"/> for an order the
        /// player took over with a company it bought), or null for a client outside the market (an agency or a fictional firm).
        /// A company client pays from its own books and gets the satellites.
        /// </summary>
        public string ClientId { get; internal set; }

        /// <summary>True if a company in the market placed the order.</summary>
        public bool FromCompany => ClientId != null;

        /// <summary>Satellites in the order: a build of several identical ones, or a launch carrying several. 1 otherwise.</summary>
        public int Count { get; internal set; } = 1;

        /// <summary>For a launch of a company's own satellites: what the company paid to have them built.</summary>
        public double CargoValueMillions { get; internal set; }

        /// <summary>For a build of several satellites, the mass of each; otherwise the payload mass.</summary>
        public double UnitKg => Type == ContractType.SatelliteBuild ? PayloadKg : PayloadKg / Math.Max(1, Count);

        public bool WonByPlayer => WinnerId == ContractMarket.PlayerId;
        public double AdvanceMillions => Type == ContractType.Service ? 0 : PriceMillions * AdvanceShare;
        public double PenaltyMillions => Type == ContractType.Service ? PriceMillions * ServicePenaltyMonths : PriceMillions * LatePenaltyShare;

        /// <summary>What the whole contract is worth: the price, or a service's fee times its months.</summary>
        public double TotalValueMillions => Type == ContractType.Service ? PriceMillions * ServiceMonths : PriceMillions;

        public string OrbitDescription => $"{OrbitName}, {AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";

        public string TypeLabel => Type == ContractType.Launch ? "Launch" : Type == ContractType.SatelliteBuild ? "Satellite build" : "Service";
    }
}
