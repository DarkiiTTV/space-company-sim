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

    /// <summary>A big multi-year programme (a space station, the Lunar Gateway, a Moon or Mars base), split into lots.</summary>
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
    public static partial class ProgrammeCatalog
    {
        /// <summary>Months bids stay open after a programme is announced.</summary>
        public const int BidMonths = 5;

        /// <summary>Months until the agency asks again when nobody could bid on a lot, and how many times it asks.</summary>
        public const int RetryMonths = 12, MaxRetries = 2;

        /// <summary>
        /// Programmes; the months after the game's first month before each can be announced; and the programme whose bidding
        /// must be over first (null for none), so a Mars base waits for the Moon base to be under way.
        /// </summary>
        public static readonly IReadOnlyList<(string id, int months, string after)> Schedule = new (string, int, string)[]
        {
            ("iss", 0, null),
            ("gateway", 12, null),
            ("commercial-station", 20, null),
            ("debris", 26, null),
            ("observatory", 30, null),
            ("station-2", 38, "commercial-station"),
            ("moon-base", 42, "gateway"),
            ("planetary-defence", 48, null),
            ("space-hotel", 54, "commercial-station"),
            ("mars-sample-return", 60, "gateway"),
            ("fuel-depot", 64, null),
            ("orbital-factory", 70, "commercial-station"),
            ("station-3", 74, "station-2"),
            ("solar-power", 78, null),
            ("mars-base", 96, "moon-base"),
            ("lunar-settlement", 100, "moon-base"),
            ("station-4", 110, "station-3"),
            ("rotating-station", 132, "mars-base"),
            ("station-5", 146, "station-4"),
        };

        /// <summary>The programme that must be under way before this one is announced, or null.</summary>
        public static string After(string id)
        {
            foreach (var (s, _, after) in SpaceRaceSchedule)
            {
                if (s == id) return after;
            }
            return null;
        }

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
                case "station-5":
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
                case "debris":
                    programme = new Programme(id, "Orbital debris clean-up", "ESA and JAXA", "Europe and Japan",
                        "Low orbit is getting crowded. Catch and de-orbit the worst dead satellites and rocket stages, and track " +
                        "the small pieces nobody can see from the ground.", announcedUtc, new[]
                        {
                            new ProgrammeLot("removal", "Debris removal craft", LotKind.Development,
                                "Servicing craft that grab a dead satellite or spent stage and drag it down to burn up.", 4, 90, 2, Tech.OrbitalServicing),
                            new ProgrammeLot("tracking", "Debris tracking satellites", LotKind.Development,
                                "Radar satellites that track fragments down to a few centimetres.", 3, 35, 2, Tech.Radar),
                            Launches("launches", "Clean-up launches", "Launch the removal craft to the crowded polar orbits, twice a year.", 3, 80, 2, 2,
                                1_500, "Sun-synchronous orbit", 800, 98.6, "Debris removal craft"),
                        });
                    break;
                case "observatory":
                    programme = new Programme(id, "Great observatory", "NASA, ESA and CSA", "United States",
                        "The next flagship space telescope: a mirror bigger than any before it, the spacecraft that carries it, and " +
                        "one launch that must not fail.", announcedUtc, new[]
                        {
                            new ProgrammeLot("telescope", "Telescope", LotKind.Development,
                                "The segmented mirror, its sunshield and instruments.", 5, 240, 1, Tech.SpaceTelescopes),
                            new ProgrammeLot("spacecraft", "Spacecraft bus", LotKind.Development,
                                "Power, pointing and communications for the telescope.", 4, 110, 1, Tech.LargeBus, Tech.HighEfficiencyPower),
                            Launches("launch", "Observatory launch", "Launch the observatory towards its station a million and a half kilometres out.", 1, 200, 1, 1,
                                9_000, "Observatory transfer orbit", 600, 28.5, "Space observatory"),
                        });
                    break;
                case "planetary-defence":
                    programme = new Programme(id, "Planetary defence mission", "NASA and ESA", "United States",
                        "Practise for the day an asteroid heads our way: an impactor to nudge a small asteroid off course, and an " +
                        "observer to watch it happen.", announcedUtc, new[]
                        {
                            new ProgrammeLot("impactor", "Kinetic impactor", LotKind.Development,
                                "A heavy spacecraft that hits the asteroid head-on, steered by ion engines.", 3, 140, 1,
                                Tech.DeepSpaceNavigation, Tech.IonEngines),
                            new ProgrammeLot("observer", "Observer spacecraft", LotKind.Development,
                                "Arrives later to measure how far the asteroid moved.", 3, 70, 1, Tech.DeepSpaceNavigation, Tech.HighResOptics),
                            Launches("launches", "Deep-space launches", "Launch the impactor and the observer, one a year.", 2, 90, 2, 1,
                                3_500, "Earth escape staging orbit", 400, 28.5, "Asteroid mission"),
                        });
                    break;
                case "space-hotel":
                    programme = new Programme(id, "Orbital hotel", "Orbital Leisure Consortium", "United States",
                        "Investors want a hotel in orbit: modules with windows, flights for paying guests, and steady supply runs.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("modules", "Hotel modules", LotKind.Development,
                                "Guest modules with big windows and life support that runs for years.", 4, 190, 1,
                                Tech.StationModules, Tech.ClosedLoopLifeSupport),
                            new ProgrammeLot("guest-flights", "Guest flights", LotKind.Development,
                                "Fly paying guests up and back in your capsule, a few times a year.", 4, 170, 2, Tech.CrewCapsule, Tech.AutonomousDocking),
                            Launches("supply-launches", "Hotel supply launches", "Launch food, water and linen to the hotel, twice a year.", 4, 90, 1, 2,
                                6_000, "Space station orbit", 400, 51.6, "Hotel supplies"),
                        });
                    break;
                case "mars-sample-return":
                    programme = new Programme(id, "Mars sample return", "NASA and ESA", "United States",
                        "Bring the rock samples a rover has been collecting back from Mars: a lander with a small rocket to lift them " +
                        "off, and an orbiter that catches them and flies home.", announcedUtc, new[]
                        {
                            new ProgrammeLot("lander", "Lander and ascent rocket", LotKind.Development,
                                "Land next to the samples and fire them into Mars orbit.", 4, 280, 1, Tech.MarsLanding),
                            new ProgrammeLot("orbiter", "Earth return orbiter", LotKind.Development,
                                "A solar-electric spacecraft that catches the sample canister and brings it back.", 4, 190, 1,
                                Tech.SolarElectricTugs, Tech.DeepSpaceNavigation),
                            Launches("launches", "Mars launches", "Launch the lander and the orbiter in Mars launch windows.", 2, 170, 2, 1,
                                12_000, "Mars departure staging orbit", 400, 28.5, "Mars spacecraft"),
                        });
                    break;
                case "fuel-depot":
                    programme = new Programme(id, "Orbital fuel depot", "NASA", "United States",
                        "A filling station in orbit so deep-space ships can launch light and fill up later: the depot, the craft that " +
                        "move propellant, and a steady flow of tanker launches.", announcedUtc, new[]
                        {
                            new ProgrammeLot("depot", "Propellant depot", LotKind.Development,
                                "Big insulated tanks that keep cryogenic propellant cold for months.", 4, 210, 1, Tech.OrbitalRefuelling, Tech.LargeBus),
                            new ProgrammeLot("transfer", "Transfer craft", LotKind.Development,
                                "Craft that dock with tankers and pump their propellant into the depot.", 4, 120, 2,
                                Tech.OrbitalRefuelling, Tech.AutonomousDocking),
                            Launches("tankers", "Tanker launches", "Launch full tankers to the depot, three times a year.", 4, 130, 2, 3,
                                15_000, "Depot orbit", 400, 28.5, "Propellant tanker"),
                        });
                    break;
                case "orbital-factory":
                    programme = new Programme(id, "Orbital factory", "European in-space industry partnership", "Germany",
                        "A free-flying factory making optical fibre, semiconductor crystals and medicines that only come out right in " +
                        "weightlessness, and capsules to bring the goods home.", announcedUtc, new[]
                        {
                            new ProgrammeLot("factory", "Factory modules", LotKind.Development,
                                "The production lines and the station that holds them.", 5, 170, 1, Tech.InSpaceManufacturing, Tech.StationModules),
                            new ProgrammeLot("capsules", "Return capsules", LotKind.Development,
                                "Small capsules that bring finished goods down through the atmosphere.", 4, 80, 2, Tech.CargoSpacecraft),
                            Launches("launches", "Factory launches", "Launch raw materials and new production lines, once a year.", 4, 120, 1, 1,
                                10_000, "Space station orbit", 400, 51.6, "Factory hardware"),
                        });
                    break;
                case "solar-power":
                    programme = new Programme(id, "Space solar power demonstrator", "JAXA and partners", "Japan",
                        "A first power station in orbit: a big solar array that beams electricity to a receiver on the ground.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("satellite", "Power satellite", LotKind.Development,
                                "Acres of solar cells and the microwave transmitter.", 4, 210, 1, Tech.PowerBeaming, Tech.LargeBus),
                            new ProgrammeLot("receiver", "Ground receiver", LotKind.Development,
                                "The antenna field on the ground that turns the beam back into electricity.", 3, 50, 1,
                                Tech.PowerBeaming, Tech.GroundStations),
                            Launches("launches", "Power satellite launches", "Launch the power satellite in sections, twice a year.", 2, 150, 1, 2,
                                12_000, "Assembly orbit", 500, 30, "Power satellite section"),
                        });
                    break;
                case "mars-base":
                    programme = new Programme(id, "Mars base", "NASA, ESA and Mars partners", "United States",
                        "The first outpost on Mars, built over six years: a nuclear transport stage, landers to bring cargo down, a " +
                        "habitat, a plant making propellant for the trip home, relays and a lot of heavy launches.", announcedUtc, new[]
                        {
                            new ProgrammeLot("transport", "Mars transport stage", LotKind.Development,
                                "A reusable nuclear stage that ferries cargo between Earth and Mars orbit, refuelled at a depot.", 6, 420, 1,
                                Tech.NuclearThermal, Tech.OrbitalRefuelling),
                            new ProgrammeLot("landers", "Mars cargo landers", LotKind.Development,
                                "Landers that bring twenty-tonne loads down through the thin Martian air.", 6, 360, 2, Tech.MarsLanding),
                            new ProgrammeLot("habitat", "Mars surface habitat", LotKind.Development,
                                "An inflatable home for the first crews, recycling all their air and water.", 6, 330, 1,
                                Tech.InflatableHabitats, Tech.ClosedLoopLifeSupport),
                            new ProgrammeLot("propellant", "Propellant plant", LotKind.Development,
                                "Make methane and oxygen from the air and ice, so ships can fly home.", 5, 240, 1, Tech.MarsPropellantPlant),
                            new ProgrammeLot("relay", "Mars relay network", LotKind.Development,
                                "Orbiters that link the base to Earth by laser.", 4, 110, 2, Tech.DeepSpaceOptical),
                            Launches("heavy-launches", "Mars heavy launches", "Launch base hardware to the depot orbit, three times a year.", 6, 200, 2, 3,
                                25_000, "Depot orbit", 400, 28.5, "Mars base hardware"),
                        });
                    break;
                case "lunar-settlement":
                    programme = new Programme(id, "Lunar settlement", "NASA, ESA, JAXA and Artemis partners", "United States",
                        "Grow the Moon base into a settlement for dozens of people: a ring of habitats, a mine for water ice and metals, " +
                        "and power beamed from orbit through the long lunar night.", announcedUtc, new[]
                        {
                            new ProgrammeLot("habitats", "Habitat ring", LotKind.Development,
                                "Inflatable habitats buried under lunar soil for shielding.", 5, 300, 1, Tech.SurfaceHabitats, Tech.InflatableHabitats),
                            new ProgrammeLot("mining", "Lunar mining", LotKind.Development,
                                "Dig ice and metal-rich soil and turn it into water, oxygen and building material.", 5, 220, 2, Tech.InSituResources),
                            new ProgrammeLot("power", "Lunar power satellites", LotKind.Development,
                                "Satellites that beam power to the settlement through the two-week night.", 4, 160, 1, Tech.PowerBeaming),
                            Launches("launches", "Settlement launches", "Launch settlement hardware to a staging orbit, twice a year.", 5, 190, 2, 2,
                                20_000, "Lunar staging orbit", 400, 28.5, "Settlement hardware"),
                        });
                    break;
                case "rotating-station":
                    programme = new Programme(id, "Rotating station", "International rotating station partnership", "United States",
                        "A wheel-shaped station that spins to give its crew gravity, for long stays and for training Mars crews.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("ring", "Rotating habitat ring", LotKind.Development,
                                "The spinning ring where crews live with gravity.", 6, 380, 1, Tech.ArtificialGravity),
                            new ProgrammeLot("hub", "Hub and docking", LotKind.Development,
                                "The still hub at the centre, where ships dock.", 5, 200, 1, Tech.AutonomousDocking, Tech.InflatableHabitats),
                            new ProgrammeLot("crew", "Crew rotation", LotKind.Development,
                                "Fly crews to the station and back.", 5, 230, 2, Tech.CrewCapsule, Tech.AutonomousDocking),
                            Launches("launches", "Station launches", "Launch ring segments and supplies, twice a year.", 5, 180, 2, 2,
                                25_000, "Space station orbit", 400, 51.6, "Station segment"),
                        });
                    break;
                default:
                    programme = CreateHistorical(id, announcedUtc);
                    if (programme == null) return null;
                    break;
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
