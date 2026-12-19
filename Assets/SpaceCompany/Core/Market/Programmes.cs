using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Research;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>What a winner of a programme lot does.</summary>
    public enum LotKind
    {
        /// <summary>Years of engineering work (build and run a cargo ship, a module, a lander), paid every month.</summary>
        Development,
        /// <summary>A run of launches for the programme, a few a year, each paid when it flies.</summary>
        Launches,
    }

    /// <summary>One company's share of a programme lot: its price and how far its work has got.</summary>
    public sealed class LotAward
    {
        internal LotAward(string companyId, string companyName, double priceMillions, DateTime startUtc, DateTime endUtc)
        {
            CompanyId = companyId;
            CompanyName = companyName;
            PriceMillions = priceMillions;
            StartUtc = startUtc;
            EndUtc = endUtc;
        }

        /// <summary><see cref="ContractMarket.PlayerId"/> for the player, otherwise a rival's id.</summary>
        public string CompanyId { get; internal set; }
        public string CompanyName { get; internal set; }

        /// <summary>For development work, the price a year; for launches, the price of each flight.</summary>
        public double PriceMillions { get; }

        public DateTime StartUtc { get; }

        /// <summary>When the work is due to end (later if it was paused).</summary>
        public DateTime EndUtc { get; internal set; }

        /// <summary>Development work: months paid so far, and months lost to a factory out of service.</summary>
        public int MonthsPaid { get; internal set; }
        public int MonthsPaused { get; internal set; }

        /// <summary>Launches: the long-term deal the flights belong to (see <see cref="ClientContract.SeriesId"/>).</summary>
        public int SeriesId { get; internal set; }

        /// <summary>Development work that has run its course.</summary>
        public bool Finished { get; internal set; }

        public bool IsPlayer => CompanyId == ContractMarket.PlayerId;
    }

    /// <summary>
    /// One piece of a programme that companies bid for: development work or a run of launches. Several companies can
    /// win the same lot (an agency likes two cargo ships, in case one is grounded); each winner gets the whole lot at its
    /// own price.
    /// </summary>
    public sealed class ProgrammeLot
    {
        public ProgrammeLot(string id, string name, LotKind kind, string description, int years, double guideMillions, int winners,
            params string[] requiredTech)
        {
            Id = id;
            Name = name;
            Kind = kind;
            Description = description;
            Years = Math.Max(1, years);
            GuideMillions = guideMillions;
            Winners = Math.Max(1, winners);
            RequiredTech = requiredTech ?? new string[0];
        }

        public string Id { get; }
        public string Name { get; }
        public LotKind Kind { get; }
        public string Description { get; }

        /// <summary>How long the work runs.</summary>
        public int Years { get; }

        /// <summary>What the agency budgets: a year of development work, or one flight. Nobody may bid more.</summary>
        public double GuideMillions { get; }

        /// <summary>How many companies the agency picks.</summary>
        public int Winners { get; }

        /// <summary>What a company must know to bid.</summary>
        public IReadOnlyList<string> RequiredTech { get; }

        // Launches only.
        public int FlightsPerYear { get; internal set; }
        public double PayloadKg { get; internal set; }
        public double AltitudeKm { get; internal set; }
        public double InclinationDeg { get; internal set; }
        public string OrbitName { get; internal set; } = "";
        public string PayloadType { get; internal set; } = "";

        public Programme Programme { get; internal set; }

        /// <summary>When bids close (pushed back a year when nobody could bid).</summary>
        public DateTime BidsCloseUtc { get; internal set; }

        /// <summary>Times the agency has asked for bids again because nobody could do the work.</summary>
        public int Retries { get; internal set; }

        /// <summary>Nobody could do the work, even after asking again: the agency dropped it.</summary>
        public bool Abandoned { get; internal set; }

        public double? PlayerBidMillions { get; internal set; }

        /// <summary>Companies that bid, once bids have closed.</summary>
        public int BidCount { get; internal set; }

        public List<LotAward> Awards { get; } = new List<LotAward>();

        public bool IsOpen => Awards.Count == 0 && !Abandoned;
        public LotAward PlayerAward => Awards.FirstOrDefault(a => a.IsPlayer);

        public int Flights => Kind == LotKind.Launches ? FlightsPerYear * Years : 0;

        /// <summary>Months between flights of a launch lot.</summary>
        public int FlightIntervalMonths => Kind == LotKind.Launches ? Math.Max(1, 12 / Math.Max(1, FlightsPerYear)) : 0;

        /// <summary>What the whole lot is worth to one winner at the agency's budget.</summary>
        public double TotalGuideMillions => GuideMillions * (Kind == LotKind.Launches ? Flights : Years);

        public string PriceUnit => Kind == LotKind.Launches ? "a flight" : "a year";

        public string OrbitDescription => Kind == LotKind.Launches ? $"{OrbitName}, {AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0" : "";

        /// <summary>A flight of this lot as a contract (for checking whether the player's rockets can fly it).</summary>
        public ClientContract SampleFlight() =>
            new ClientContract(0, Programme?.Agency ?? "", Programme?.Country ?? "", ClientKind.Government, Name, PayloadType, PayloadKg,
                OrbitName, AltitudeKm, InclinationDeg, GuideMillions, BidsCloseUtc, BidsCloseUtc, FlightIntervalMonths);
    }

    /// <summary>A big multi-year programme (a space station, the Lunar Gateway, a Moon base), split into lots.</summary>
    public sealed class Programme
    {
        public Programme(string id, string name, string agency, string country, string summary, DateTime announcedUtc,
            IEnumerable<ProgrammeLot> lots)
        {
            Id = id;
            Name = name;
            Agency = agency;
            Country = country;
            Summary = summary;
            AnnouncedUtc = announcedUtc;
            Lots = lots.ToList();
            foreach (var lot in Lots) lot.Programme = this;
        }

        public string Id { get; }
        public string Name { get; }

        /// <summary>Who pays: an agency and its partners.</summary>
        public string Agency { get; }
        public string Country { get; }
        public string Summary { get; }
        public DateTime AnnouncedUtc { get; }
        public IReadOnlyList<ProgrammeLot> Lots { get; }

        public bool HasOpenLots => Lots.Any(l => l.IsOpen);
        public ProgrammeLot Lot(string id) => Lots.FirstOrDefault(l => l.Id == id);
    }

    /// <summary>
    /// The big programmes and when agencies announce them, counted from the start of the game. Budgets are rough game
    /// estimates, not real contract values.
    /// </summary>
    public static class ProgrammeCatalog
    {
        /// <summary>Months bids stay open after a programme is announced.</summary>
        public const int BidMonths = 5;

        /// <summary>Months until the agency asks again when nobody could bid on a lot, and how many times it asks.</summary>
        public const int RetryMonths = 12, MaxRetries = 2;

        /// <summary>Programmes, and months after the game's first month that each is announced.</summary>
        public static readonly IReadOnlyList<(string id, int months)> Schedule = new[]
        {
            ("iss", 0), ("gateway", 12), ("commercial-station", 20), ("station-2", 38), ("moon-base", 42), ("station-3", 74),
            ("station-4", 110),
        };

        /// <summary>The programme with this id, announced at this time, or null for an unknown id.</summary>
        public static Programme Create(string id, DateTime announcedUtc)
        {
            DateTime close = announcedUtc.AddMonths(BidMonths);
            Programme programme;
            switch (id)
            {
                case "iss":
                    programme = new Programme(id, "International Space Station services", "NASA and station partners", "United States",
                        "Keep the station supplied and crewed until it retires in 2030: launches for the cargo ships, the ships " +
                        "themselves, rides for astronauts, and the experiments they run.", announcedUtc, StationLots(1, 0.95, 3_000, 420));
                    break;
                case "station-2":
                case "station-3":
                case "station-4":
                {
                    int round = id[id.Length - 1] - '0';
                    double growth = Math.Pow(1.04, round - 1);
                    programme = new Programme(id, $"Commercial station services, round {round - 1}", "NASA commercial station programme",
                        "United States", "Three more years of supplies, crews and science for the commercial station that replaced the ISS.",
                        announcedUtc, StationLots(round, growth, 3_500, 400));
                    break;
                }
                case "commercial-station":
                    programme = new Programme(id, "Commercial space station", "NASA commercial station programme", "United States",
                        "A privately built station to take over from the ISS: its modules, the systems that keep crews alive, and " +
                        "the heavy launches that put it together.", announcedUtc, new[]
                        {
                            new ProgrammeLot("modules", "Station modules", LotKind.Development,
                                "Design and build the pressurised modules crews live and work in.", 5, 240, 2, Tech.StationModules),
                            new ProgrammeLot("life-support", "Life support and power", LotKind.Development,
                                "Air, water and power systems for the new station.", 4, 110, 2, Tech.LifeSupport, Tech.HighEfficiencyPower),
                            Launches("module-launches", "Module launches", "Launch the station's modules, one a year.", 4, 150, 2, 1,
                                18_000, "Space station orbit", 400, 51.6, "Station module"),
                        });
                    break;
                case "gateway":
                    programme = new Programme(id, "Lunar Gateway", "NASA, ESA, JAXA and CSA", "United States",
                        "A small station orbiting the Moon, the stepping stone for landings: its power and propulsion, a habitat, " +
                        "supply runs and the launches to get it all there.", announcedUtc, new[]
                        {
                            new ProgrammeLot("ppe", "Power and propulsion element", LotKind.Development,
                                "The gateway's solar-electric tug: big solar arrays and ion engines.", 4, 200, 1, Tech.IonEngines, Tech.LargeBus),
                            new ProgrammeLot("habitat", "Habitation module", LotKind.Development,
                                "Where visiting crews live: a pressurised module built for deep space.", 4, 260, 1,
                                Tech.StationModules, Tech.DeepSpaceNavigation),
                            new ProgrammeLot("logistics", "Gateway logistics", LotKind.Development,
                                "Supply ships that carry cargo all the way to lunar orbit.", 5, 170, 2, Tech.CargoSpacecraft, Tech.DeepSpaceNavigation),
                            Launches("launches", "Gateway launches", "Launch gateway modules and supplies to a staging orbit, one a year.", 4, 160, 2, 1,
                                12_000, "Lunar staging orbit", 400, 28.5, "Gateway hardware"),
                        });
                    break;
                case "moon-base":
                    programme = new Programme(id, "Artemis Moon base", "NASA and Artemis partners", "United States",
                        "A permanent base near the lunar south pole: landers to bring cargo down, a habitat, a relay network, a " +
                        "plant making oxygen from the soil, and heavy launches.", announcedUtc, new[]
                        {
                            new ProgrammeLot("landers", "Cargo landers", LotKind.Development,
                                "Landers that put tonnes of cargo on the surface, several times a year.", 5, 320, 2, Tech.LunarLander),
                            new ProgrammeLot("habitat", "Surface habitat", LotKind.Development,
                                "The base's first home for crews staying weeks at a time.", 5, 300, 1, Tech.SurfaceHabitats),
                            new ProgrammeLot("relay", "Lunar relay satellites", LotKind.Development,
                                "Satellites around the Moon that link the far side and the pole with Earth.", 4, 90, 2, Tech.LunarRelay),
                            new ProgrammeLot("isru", "Oxygen plant", LotKind.Development,
                                "A pilot plant that makes oxygen from lunar soil.", 4, 180, 1, Tech.InSituResources),
                            Launches("heavy-launches", "Heavy launches", "Launch landers and base hardware to a staging orbit, twice a year.", 5, 180, 2, 2,
                                20_000, "Lunar staging orbit", 400, 28.5, "Moon base hardware"),
                        });
                    break;
                default:
                    return null;
            }
            foreach (var lot in programme.Lots) lot.BidsCloseUtc = close;
            return programme;
        }

        /// <summary>Supplies, crews and science for a station in low orbit.</summary>
        private static ProgrammeLot[] StationLots(int round, double growth, double cargoKg, double altitudeKm) => new[]
        {
            Launches("cargo-launches", "Cargo launches", $"Launch the station's cargo ships: {cargoKg / 1000:0.#} t to the station's orbit, twice a year.",
                3, Math.Round(88 * growth), 2, 2, cargoKg, "Space station orbit", altitudeKm, 51.6, "Station cargo ship"),
            new ProgrammeLot("cargo-ships", "Cargo ships", LotKind.Development,
                "Build and run uncrewed supply ships that dock with the station.", 3, Math.Round(140 * growth), 2, Tech.CargoSpacecraft),
            new ProgrammeLot("crew", "Crew transport", LotKind.Development,
                "Fly astronauts to the station and back in your own capsule.", 3, Math.Round(260 * growth), 2, Tech.CrewCapsule, Tech.AutonomousDocking),
            new ProgrammeLot("science", "Science racks and experiments", LotKind.Development,
                "Build experiment racks and small instruments for the station's labs.", 3, Math.Round(22 * growth), 3, Tech.ScienceRacks),
        };

        private static ProgrammeLot Launches(string id, string name, string description, int years, double perFlight, int winners,
            int perYear, double kg, string orbit, double altitudeKm, double inclinationDeg, string payloadType) =>
            new ProgrammeLot(id, name, LotKind.Launches, description, years, perFlight, winners)
            {
                FlightsPerYear = perYear,
                PayloadKg = kg,
                OrbitName = orbit,
                AltitudeKm = altitudeKm,
                InclinationDeg = inclinationDeg,
                PayloadType = payloadType,
            };
    }
}
