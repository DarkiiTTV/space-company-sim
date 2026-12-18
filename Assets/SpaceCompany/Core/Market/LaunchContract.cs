using System;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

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
    /// A client's request to launch one payload to one orbit. Launch companies bid while it is open; the
    /// client picks on price and reputation, pays an advance on signing and the rest after launch.
    /// </summary>
    public sealed class LaunchContract
    {
        /// <summary>Share of the price the client pays when the contract is signed.</summary>
        public const double AdvanceShare = 0.2;

        /// <summary>Share of the price the launch company pays if it misses the deadline.</summary>
        public const double LatePenaltyShare = 0.3;

        public LaunchContract(int id, string clientName, string clientCountry, ClientKind clientKind, string payloadName,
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
        public double BudgetMillions { get; }
        public DateTime PostedUtc { get; }
        public DateTime BidsCloseUtc { get; }
        /// <summary>Months from signing to the launch deadline.</summary>
        public int LaunchWindowMonths { get; }

        public ContractStatus Status { get; internal set; } = ContractStatus.Open;

        /// <summary>Id of the winning company (<see cref="ContractMarket.PlayerId"/> for the player).</summary>
        public string WinnerId { get; internal set; }
        public string WinnerName { get; internal set; }
        public double PriceMillions { get; internal set; }
        public DateTime AwardedUtc { get; internal set; }
        public DateTime LaunchByUtc { get; internal set; }
        public DateTime? LaunchedUtc { get; internal set; }

        /// <summary>When a rival plans to fly it.</summary>
        internal DateTime ScheduledLaunchUtc { get; set; }

        /// <summary>The player's bid, if any.</summary>
        public double? PlayerBidMillions { get; internal set; }

        /// <summary>How many companies bid (known once bids close).</summary>
        public int BidCount { get; internal set; }

        public bool WonByPlayer => WinnerId == ContractMarket.PlayerId;
        public double AdvanceMillions => PriceMillions * AdvanceShare;
        public double PenaltyMillions => PriceMillions * LatePenaltyShare;

        public string OrbitDescription => $"{OrbitName}, {AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";
    }
}
