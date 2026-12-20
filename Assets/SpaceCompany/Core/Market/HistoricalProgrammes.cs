using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    /// <summary>
    /// The agency programmes of a game that starts in 1961: weather and navigation satellites, the race to the Moon, the first
    /// stations, and the road to today. Money is in today's dollars; budgets are rough game estimates.
    /// </summary>
    public static partial class ProgrammeCatalog
    {
        /// <summary>Months from January 1961 to January 2027, where the modern schedule takes over.</summary>
        public const int SpaceRaceToModernMonths = (Eras.ModernYear - 1961) * 12;

        private static readonly (string id, int months, string after)[] Historical =
        {
            ("h-weather", 4, null),
            ("h-navigation", 12, null),
            ("h-lunar", 16, null),
            ("h-relay", 40, null),
            ("h-planetary", 64, null),
            ("h-workshop", 100, "h-lunar"),
            ("h-telescope", 200, null),
            ("h-navstar", 210, null),
            ("h-station", 276, "h-workshop"),
            ("h-iss", 444, "h-station"),
            ("h-cargo", 540, null),
            ("h-crew", 588, "h-cargo"),
        };

        /// <summary>A space-race game: the historical programmes, then the modern ones from 2027.</summary>
        public static IReadOnlyList<(string id, int months, string after)> SpaceRaceSchedule =>
            _spaceRaceSchedule ??= Historical.Concat(Schedule.Select(s => (s.id, s.months + SpaceRaceToModernMonths, s.after))).ToList();

        private static List<(string id, int months, string after)> _spaceRaceSchedule;

        /// <summary>The schedule for a game of this era, counted from its first month.</summary>
        public static IReadOnlyList<(string id, int months, string after)> ScheduleFor(GameEra era) =>
            era == GameEra.SpaceRace ? SpaceRaceSchedule : Schedule;

        private static Programme CreateHistorical(string id, DateTime announcedUtc)
        {
            switch (id)
            {
                case "h-weather":
                    return new Programme(id, "Weather satellite system", "US Weather Bureau and NASA", "United States",
                        "Forecasters want to see the clouds from above, every day. Build the first weather satellites and put them in " +
                        "polar orbit, two a year.", announcedUtc, new[]
                        {
                            new ProgrammeLot("satellites", "Weather satellites", LotKind.Development,
                                "Cameras that watch the cloud cover, on a small spinning satellite.", 3, 18, 1, Tech.SmallBus, Tech.Imaging),
                            Launches("launches", "Polar launches", "Launch the weather satellites to polar orbit, twice a year.", 3, 32, 2, 2,
                                150, "Polar orbit", 750, 90, "Weather satellite"),
                        });
                case "h-navigation":
                    return new Programme(id, "Navy navigation satellites", "US Navy", "United States",
                        "Submarines and ships need to know exactly where they are, anywhere on Earth. A handful of small satellites in " +
                        "polar orbit, broadcasting their position, will do it.", announcedUtc, new[]
                        {
                            new ProgrammeLot("satellites", "Navigation satellites", LotKind.Development,
                                "Small satellites with a stable radio beacon and a memory for their own orbit.", 4, 14, 2, Tech.SmallBus,
                                Tech.GroundStations),
                            Launches("launches", "Navigation launches", "Launch the navigation satellites to polar orbit, three a year.", 4, 30, 2, 3,
                                60, "Polar orbit", 1_100, 90, "Navigation satellite"),
                        });
                case "h-lunar":
                    return new Programme(id, "Crewed lunar landing", "NASA", "United States",
                        "Land astronauts on the Moon and bring them home before the decade is out. The agency wants a crew capsule, a " +
                        "lunar module, robotic scouts to map the landing sites, and test launches.", announcedUtc, new[]
                        {
                            new ProgrammeLot("capsule", "Crew capsule", LotKind.Development,
                                "The command ship that carries three astronauts to lunar orbit and back through re-entry.", 6, 260, 1,
                                Tech.CrewCapsule),
                            new ProgrammeLot("lander", "Lunar module", LotKind.Development,
                                "The spidery craft that lands two astronauts and docks back with the capsule.", 6, 220, 1, Tech.CrewCapsule,
                                Tech.AutonomousDocking),
                            new ProgrammeLot("scouts", "Robotic scouts", LotKind.Development,
                                "Probes that photograph the Moon up close and test its surface before anyone lands.", 4, 55, 2,
                                Tech.DeepSpaceNavigation),
                            Launches("launches", "Test and scout launches", "Launch test capsules and scouts, twice a year.", 5, 95, 2, 2,
                                2_500, "Low Earth orbit", 300, 28.5, "Lunar programme hardware"),
                        });
                case "h-relay":
                    return new Programme(id, "Global satellite communications", "International telecommunications consortium", "United States",
                        "Nations have agreed to share one satellite network for telephone calls and television between continents. " +
                        "Build the relay satellites and launch them.", announcedUtc, new[]
                        {
                            new ProgrammeLot("satellites", "Relay satellites", LotKind.Development,
                                "Communications satellites with enough power for hundreds of calls at once.", 4, 40, 2, Tech.Comms,
                                Tech.MediumBus),
                            Launches("launches", "Relay launches", "Launch the relay satellites to medium orbit, twice a year.", 4, 95, 2, 2,
                                300, "Medium orbit", 10_000, 45, "Relay satellite"),
                        });
                case "h-planetary":
                    return new Programme(id, "Planetary probes", "NASA", "United States",
                        "Fly past Mars and Venus and send back the first close-up pictures of other worlds.", announcedUtc, new[]
                        {
                            new ProgrammeLot("probes", "Planetary probes", LotKind.Development,
                                "Hardy probes that survive months in deep space and radio home from millions of kilometres.", 3, 70, 2,
                                Tech.DeepSpaceNavigation, Tech.RadHard),
                            Launches("launches", "Deep-space launches", "Launch a probe towards Mars or Venus each year.", 3, 70, 2, 1,
                                600, "Earth escape staging orbit", 400, 28.5, "Planetary probe"),
                        });
                case "h-workshop":
                    return new Programme(id, "Orbital workshop", "NASA", "United States",
                        "Use what the Moon programme built to put up a first space station, where crews stay for weeks and run experiments.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("module", "Workshop module", LotKind.Development,
                                "A big pressurised workshop with room to live and work.", 4, 200, 1, Tech.StationModules),
                            new ProgrammeLot("crew", "Crew ferry", LotKind.Development,
                                "Fly crews up to the workshop and bring them home.", 4, 150, 1, Tech.CrewCapsule, Tech.AutonomousDocking),
                            new ProgrammeLot("science", "Experiments", LotKind.Development,
                                "Telescopes, medical tests and materials experiments for the crews.", 3, 18, 2, Tech.ScienceRacks),
                            Launches("launches", "Workshop launches", "Launch the workshop and its supplies, one a year.", 3, 230, 1, 1,
                                12_000, "Space station orbit", 435, 50, "Workshop hardware"),
                        });
                case "h-telescope":
                    return new Programme(id, "Large space telescope", "NASA and ESA", "United States",
                        "A big telescope above the blur of the atmosphere: its mirror, the spacecraft around it and one careful launch.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("telescope", "Optical telescope", LotKind.Development,
                                "A precisely ground mirror and the cameras behind it.", 5, 150, 1, Tech.HighResOptics),
                            new ProgrammeLot("spacecraft", "Spacecraft", LotKind.Development,
                                "Power, pointing and communications for the telescope.", 4, 80, 1, Tech.LargeBus),
                            Launches("launch", "Telescope launch", "Launch the telescope to low orbit.", 1, 240, 1, 1,
                                11_000, "Low Earth orbit", 600, 28.5, "Space telescope"),
                        });
                case "h-navstar":
                    return new Programme(id, "Navigation constellation", "US Air Force", "United States",
                        "Two dozen satellites in medium orbit, so anyone with a receiver knows where they are to within metres.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("satellites", "Navigation satellites", LotKind.Development,
                                "Satellites carrying atomic clocks, hardened against radiation.", 5, 60, 2, Tech.MediumBus, Tech.RadHard),
                            Launches("launches", "Constellation launches", "Launch the satellites to medium orbit, two a year.", 5, 115, 2, 2,
                                800, "Medium orbit", 20_200, 55, "Navigation satellite"),
                        });
                case "h-station":
                    return new Programme(id, "Permanent space station", "NASA and partners", "United States",
                        "A station that is never empty: modules, supply ships and the launches to build it up piece by piece.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("modules", "Station modules", LotKind.Development,
                                "Pressurised modules for living, labs and docking.", 6, 220, 2, Tech.StationModules),
                            new ProgrammeLot("cargo", "Supply ships", LotKind.Development,
                                "Uncrewed ships that bring food, water and spares.", 5, 120, 2, Tech.CargoSpacecraft),
                            Launches("launches", "Station launches", "Launch station modules, one a year.", 5, 230, 2, 1,
                                15_000, "Space station orbit", 400, 51.6, "Station module"),
                        });
                case "h-iss":
                    return new Programme(id, "International Space Station assembly", "NASA, Roscosmos, ESA, JAXA and CSA", "United States",
                        "Fifteen countries join forces to build the biggest station yet: its modules, its power, crew rides and dozens " +
                        "of launches.", announcedUtc, new[]
                        {
                            new ProgrammeLot("modules", "Station modules", LotKind.Development,
                                "Labs, nodes and living quarters.", 6, 240, 2, Tech.StationModules),
                            new ProgrammeLot("power", "Power and life support", LotKind.Development,
                                "Huge solar arrays and the systems that keep the air clean.", 5, 130, 2, Tech.LifeSupport, Tech.HighEfficiencyPower),
                            new ProgrammeLot("crew", "Crew transport", LotKind.Development,
                                "Fly crews up and down.", 6, 220, 2, Tech.CrewCapsule, Tech.AutonomousDocking),
                            Launches("launches", "Assembly launches", "Launch station parts, twice a year.", 6, 230, 2, 2,
                                16_000, "Space station orbit", 400, 51.6, "Station module"),
                        });
                case "h-cargo":
                    return new Programme(id, "Commercial orbital transportation", "NASA", "United States",
                        "The agency wants companies, not itself, to carry cargo to the station: ships and launches at a fixed price.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("ships", "Cargo ships", LotKind.Development,
                                "Build and run supply ships that berth at the station.", 6, 140, 2, Tech.CargoSpacecraft),
                            Launches("launches", "Cargo launches", "Launch the cargo ships, twice a year.", 6, 85, 2, 2,
                                3_000, "Space station orbit", 420, 51.6, "Station cargo ship"),
                        });
                case "h-crew":
                    return new Programme(id, "Commercial crew", "NASA", "United States",
                        "After cargo, crews: companies build capsules that fly astronauts to the station on a fixed-price contract.",
                        announcedUtc, new[]
                        {
                            new ProgrammeLot("capsule", "Crew capsule", LotKind.Development,
                                "A capsule that flies four astronauts to the station and back.", 8, 260, 2, Tech.CrewCapsule,
                                Tech.AutonomousDocking),
                        });
                default:
                    return null;
            }
        }
    }
}
