using System;

namespace SpaceCompany.Core.Market
{
    /// <summary>Reputation in words, for the top bar and the Market.</summary>
    public static class ReputationInfo
    {
        public static string Label(double reputation) =>
            reputation >= 85 ? "Top tier" :
            reputation >= 70 ? "Trusted" :
            reputation >= ContractMarket.SeriesMinReputation ? "Respected" :
            reputation >= 35 ? "Building" : "Unproven";
    }

    /// <summary>
    /// A long-term deal a client offers the player directly, without bidding: a run of launches of the same kind of
    /// payload to the same orbit, one every few months, at an agreed price per launch. Only companies with a good
    /// reputation get these. Accepting turns it into one launch contract per flight, each with its own deadline.
    /// </summary>
    public sealed class SeriesOffer
    {
        public SeriesOffer(int id, string clientName, string clientCountry, ClientKind clientKind, string programName, string payloadType,
            double payloadKg, string orbitName, double altitudeKm, double inclinationDeg, int launches, int intervalMonths,
            double pricePerLaunchMillions, DateTime offeredUtc, DateTime expiresUtc)
        {
            Id = id;
            ClientName = clientName;
            ClientCountry = clientCountry;
            ClientKind = clientKind;
            ProgramName = programName;
            PayloadType = payloadType;
            PayloadKg = payloadKg;
            OrbitName = orbitName;
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
            Launches = launches;
            IntervalMonths = intervalMonths;
            PricePerLaunchMillions = pricePerLaunchMillions;
            OfferedUtc = offeredUtc;
            ExpiresUtc = expiresUtc;
        }

        public int Id { get; }
        public string ClientName { get; }
        public string ClientCountry { get; }
        public ClientKind ClientKind { get; }
        /// <summary>The client's programme, e.g. "Aurora Gen-2"; each launch carries a batch of it.</summary>
        public string ProgramName { get; }
        public string PayloadType { get; }
        /// <summary>Payload on each launch.</summary>
        public double PayloadKg { get; }
        public string OrbitName { get; }
        public double AltitudeKm { get; }
        public double InclinationDeg { get; }
        public int Launches { get; }
        /// <summary>Months between launch deadlines.</summary>
        public int IntervalMonths { get; }
        public double PricePerLaunchMillions { get; }
        public DateTime OfferedUtc { get; }
        /// <summary>The offer lapses if not accepted by then.</summary>
        public DateTime ExpiresUtc { get; }

        public double TotalValueMillions => PricePerLaunchMillions * Launches;
        public double AdvanceMillions => TotalValueMillions * ClientContract.AdvanceShare;
        public int DurationMonths => Launches * IntervalMonths;
        public string OrbitDescription => $"{OrbitName}, {AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";

        /// <summary>One launch of the deal as a contract (for checking whether the company's rockets can fly it).</summary>
        public ClientContract SampleLaunch() =>
            new ClientContract(0, ClientName, ClientCountry, ClientKind, ProgramName, PayloadType, PayloadKg, OrbitName, AltitudeKm,
                InclinationDeg, PricePerLaunchMillions, OfferedUtc, ExpiresUtc, IntervalMonths);
    }
}
