using System;
using System.Collections.Generic;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Business
{
    /// <summary>
    /// A real launch company the player can take over instead of founding their own. Names, rockets,
    /// headquarters and launch sites are real; logos are generic stand-ins, and the money figures are rough
    /// game estimates from public reporting (late 2026), not real financial data.
    /// </summary>
    public sealed class CompanyPreset
    {
        private readonly Func<List<RocketBlueprint>> _rockets;
        private readonly Func<FinancialStart> _finances;

        public CompanyPreset(string id, string name, string summary, string difficulty, LogoDesign logo,
            GeodeticPosition headquarters, string hqPlace, string hqCountry, string hqCountryIso, string[] homeSiteIds,
            Func<List<RocketBlueprint>> rockets, Func<FinancialStart> finances)
        {
            Id = id;
            Name = name;
            Summary = summary;
            Difficulty = difficulty;
            // Logos are generic stand-ins: a badge beside the name in plain lettering.
            Logo = string.IsNullOrEmpty(logo.Wordmark) ? logo.With(wordmark: name) : logo;
            Headquarters = headquarters;
            HqPlace = hqPlace;
            HqCountry = hqCountry;
            HqCountryIso = hqCountryIso;
            HomeSiteIds = homeSiteIds;
            _rockets = rockets;
            _finances = finances;
        }

        public string Id { get; }
        public string Name { get; }
        public string Summary { get; }
        public string Difficulty { get; }
        public LogoDesign Logo { get; }
        public GeodeticPosition Headquarters { get; }
        public string HqPlace { get; }
        public string HqCountry { get; }
        public string HqCountryIso { get; }

        /// <summary>Launch sites the company flies from today (ids in <see cref="World.LaunchSiteCatalog"/>).</summary>
        public IReadOnlyList<string> HomeSiteIds { get; }

        /// <summary>What the company already knows on day one.</summary>
        public IReadOnlyList<string> KnownTech { get; set; } = new string[0];

        /// <summary>Size of its research team.</summary>
        public ResearchTeam Team { get; set; } = ResearchTeam.Medium;

        /// <summary>Building levels at the start (game estimates of each company's scale).</summary>
        public int FactoryLevel { get; set; } = 1;
        public int MissionControlLevel { get; set; } = 1;
        public int LabLevel { get; set; } = 1;
        public int PadLevel { get; set; } = 1;

        /// <summary>Sets up the company's buildings: no satellite factory (real companies start as launch providers),
        /// and a pad at each home site.</summary>
        public void SetUpFacilities(Facilities facilities)
        {
            facilities.SetLevel(FacilityKind.RocketFactory, FactoryLevel);
            facilities.SetLevel(FacilityKind.MissionControl, MissionControlLevel);
            facilities.SetLevel(FacilityKind.ResearchLab, LabLevel);
            facilities.SetLevel(FacilityKind.SatelliteFactory, 0);
            foreach (var site in HomeSiteIds) facilities.AddPad(site, PadLevel);
            facilities.MarkStart();
        }

        /// <summary>Recovered boosters the company already has on day one: the design, a serial number and flights flown.</summary>
        public IReadOnlyList<(string rocket, int serial, int flights)> StartingBoosters { get; set; } = new (string, int, int)[0];

        /// <summary>Sets up the company as it is on day one: buildings, pads and its fleet of boosters.</summary>
        public void SetUpCompany(Company company)
        {
            SetUpFacilities(company.Facilities);
            foreach (var (rocket, serial, flights) in StartingBoosters) company.AddBooster(rocket, serial, flights);
        }

        /// <summary>Fresh copies of the company's rockets, ready for the Hangar.</summary>
        public List<RocketBlueprint> CreateRockets() => _rockets();

        /// <summary>Day-one books: cash, business lines, assets, debt and owners.</summary>
        public FinancialStart CreateFinances() => _finances();

        public CompanyProfile CreateProfile() =>
            new CompanyProfile(Name, Logo, Headquarters, HqPlace, HqCountry, HqCountryIso, Id);
    }

    public static class CompanyPresets
    {
        private static Rgb C(int index) => LogoPalette.Colors[index];

        public static IReadOnlyList<CompanyPreset> All { get; } = new List<CompanyPreset>
        {
            new CompanyPreset("spacex", "SpaceX",
                "The industry giant. Flies Falcon 9 from Florida and California, runs Starlink, and went public in June 2026.",
                "Sandbox: almost unlimited money",
                new LogoDesign(LogoShape.Square, LogoSymbol.Delta, C(11), C(10), false),
                new GeodeticPosition(25.997, -97.157, 0), "Starbase, Texas", "United States", "USA",
                new[] { "cape-canaveral", "vandenberg" },
                () => new List<RocketBlueprint> { Recovered(Falcon9()) },
                () =>
                {
                    var f = new FinancialStart
                    {
                        CashMillions = 60_000, MarketPremiumMillions = 1_780_000, IsPublic = true,
                        HistoryQuarters = 4, HistoryGrowthPerQuarter = 1.08,
                    };
                    f.Recurring.Add(new RecurringItem("Starlink, launches and other business", LedgerCategory.ExistingBusinessRevenue, 2_000));
                    f.Recurring.Add(new RecurringItem("Running costs (including AI)", LedgerCategory.ExistingBusinessCosts, 1_400));
                    f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 250));
                    f.Assets.Add(new StartingAsset("Starlink constellation", AssetKind.Satellite, 25_000, 5));
                    f.Assets.Add(new StartingAsset("AI data centres", AssetKind.Equipment, 30_000, 6));
                    f.Assets.Add(new StartingAsset("Starbase and factories", AssetKind.Facility, 12_000, 25));
                    f.Assets.Add(new StartingAsset("Launch pads and drone ships", AssetKind.LaunchInfrastructure, 6_000, 20));
                    f.Loans.Add(new StartingLoan("Bondholders", 12_000, 7, 40));
                    f.CapTable.Add(new Shareholder("You (founder and management)", 42, isPlayer: true));
                    f.CapTable.Add(new Shareholder("Public shareholders", 58));
                    return f;
                })
            {
                KnownTech = Known(Era1(TechBranch.Satellites), Tech.MethaneEngines, Tech.ThrottleRestart, Tech.AlLiTanks, Tech.LandingLegs, Tech.AutonomousLanding, Tech.RapidReuse, Tech.AutonomousDocking, Tech.CrewCapsule),
                // The Falcon 9 fleet: boosters and the flights each has flown (rough game estimates of the late-2026 fleet).
                StartingBoosters = new[]
                {
                    ("Falcon 9", 1067, 33), ("Falcon 9", 1071, 31), ("Falcon 9", 1077, 26), ("Falcon 9", 1078, 25), ("Falcon 9", 1080, 24),
                    ("Falcon 9", 1081, 21), ("Falcon 9", 1083, 17), ("Falcon 9", 1085, 14), ("Falcon 9", 1088, 12), ("Falcon 9", 1090, 9),
                    ("Falcon 9", 1093, 6), ("Falcon 9", 1095, 3),
                },
                Team = ResearchTeam.Large,
                FactoryLevel = 3, MissionControlLevel = 3, LabLevel = 2, PadLevel = 3,
            },

            new CompanyPreset("rocketlab", "Rocket Lab",
                "Leading small launcher. Flies Electron from New Zealand, builds spacecraft, and is developing the larger Neutron.",
                "Normal: strong balance sheet, losing a little money",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Rocket, C(11), C(10), true),
                new GeodeticPosition(33.83, -118.14, 0), "Long Beach, California", "United States", "USA",
                new[] { "mahia" },
                () => new List<RocketBlueprint> { Electron() },
                () =>
                {
                    var f = new FinancialStart
                    {
                        CashMillions = 4_700, MarketPremiumMillions = 29_000, IsPublic = true,
                        HistoryQuarters = 4, HistoryGrowthPerQuarter = 1.12,
                    };
                    f.Recurring.Add(new RecurringItem("Launches and spacecraft sales", LedgerCategory.ExistingBusinessRevenue, 90));
                    f.Recurring.Add(new RecurringItem("Production and overheads", LedgerCategory.ExistingBusinessCosts, 75));
                    f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 30));
                    f.Assets.Add(new StartingAsset("Neutron development", AssetKind.Equipment, 900, 15));
                    f.Assets.Add(new StartingAsset("Factories and test sites", AssetKind.Facility, 600, 20));
                    f.Assets.Add(new StartingAsset("Launch Complexes 1, 2 and 3", AssetKind.LaunchInfrastructure, 350, 20));
                    f.Assets.Add(new StartingAsset("Spacecraft production lines", AssetKind.Equipment, 300, 10));
                    f.CapTable.Add(new Shareholder("You (founder and management)", 10, isPlayer: true));
                    f.CapTable.Add(new Shareholder("Public shareholders", 90));
                    return f;
                })
            {
                KnownTech = Known(Era1(TechBranch.HumanFlight, TechBranch.Satellites), Tech.CompositeTanks, Tech.AlLiTanks, Tech.ThrottleRestart),
                Team = ResearchTeam.Medium,
                FactoryLevel = 2, MissionControlLevel = 2,
            },

            new CompanyPreset("blueorigin", "Blue Origin",
                "Deep-pocketed heavy-lift newcomer. Flies New Glenn from Florida and builds BE-4 engines; raised its first outside money in December 2026.",
                "Easy: lots of cash, few flights so far",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Globe, C(1), C(10), true),
                new GeodeticPosition(47.41, -122.25, 0), "Kent, Washington", "United States", "USA",
                new[] { "cape-canaveral" },
                () => new List<RocketBlueprint> { Recovered(NewGlenn()) },
                () =>
                {
                    var f = new FinancialStart
                    {
                        CashMillions = 12_000, MarketPremiumMillions = 117_000, IsPublic = false,
                        HistoryQuarters = 4, HistoryGrowthPerQuarter = 1.05,
                    };
                    f.Recurring.Add(new RecurringItem("Engines, New Shepard and NASA work", LedgerCategory.ExistingBusinessRevenue, 80));
                    f.Recurring.Add(new RecurringItem("Running costs", LedgerCategory.ExistingBusinessCosts, 190));
                    f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 140));
                    f.Recurring.Add(new RecurringItem("Founder funding", LedgerCategory.OwnerSupport, 100));
                    f.Assets.Add(new StartingAsset("Factories in Kent, Florida and Alabama", AssetKind.Facility, 3_000, 25));
                    f.Assets.Add(new StartingAsset("Launch Complex 36 and West Texas site", AssetKind.LaunchInfrastructure, 2_500, 20));
                    f.Assets.Add(new StartingAsset("New Glenn fleet and tooling", AssetKind.Equipment, 1_500, 10));
                    f.CapTable.Add(new Shareholder("You (founder)", 93, isPlayer: true));
                    f.CapTable.Add(new Shareholder("Series A investors", 7));
                    return f;
                })
            {
                KnownTech = Known(Era1(TechBranch.Satellites), Tech.MethaneEngines, Tech.HydrogenEngines, Tech.ThrottleRestart, Tech.AlLiTanks, Tech.LandingLegs, Tech.AutonomousLanding),
                // New Glenn's first booster to land, in November 2025.
                StartingBoosters = new[] { ("New Glenn", 2, 1) },
                Team = ResearchTeam.Large,
                FactoryLevel = 3, MissionControlLevel = 2, LabLevel = 2, PadLevel = 3,
            },

            new CompanyPreset("firefly", "Firefly Aerospace",
                "Small-launch and lunar company. Flies Alpha from Vandenberg; revenue is climbing fast but it still burns cash.",
                "Hard: burning cash while revenue grows fast; raise money or fly a lot",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Star, C(11), C(6), false),
                new GeodeticPosition(30.50, -97.82, 0), "Cedar Park, Texas", "United States", "USA",
                new[] { "vandenberg" },
                () => new List<RocketBlueprint> { Alpha() },
                () =>
                {
                    var f = new FinancialStart
                    {
                        CashMillions = 535, MarketPremiumMillions = 2_200, IsPublic = true,
                        HistoryQuarters = 4, HistoryGrowthPerQuarter = 1.25,
                    };
                    f.Recurring.Add(new RecurringItem("Launch, lunar and defence work", LedgerCategory.ExistingBusinessRevenue, 37));
                    f.Recurring.Add(new RecurringItem("Production and overheads", LedgerCategory.ExistingBusinessCosts, 50));
                    f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 17));
                    f.Assets.Add(new StartingAsset("Factory and test site in Briggs, Texas", AssetKind.Facility, 250, 20));
                    f.Assets.Add(new StartingAsset("Launch pads", AssetKind.LaunchInfrastructure, 120, 20));
                    f.Assets.Add(new StartingAsset("Lunar lander production", AssetKind.Equipment, 100, 10));
                    f.CapTable.Add(new Shareholder("You (founder and management)", 6, isPlayer: true));
                    f.CapTable.Add(new Shareholder("Major investors", 50));
                    f.CapTable.Add(new Shareholder("Public shareholders", 44));
                    return f;
                })
            {
                KnownTech = Known(Era1(TechBranch.HumanFlight, TechBranch.Satellites), Tech.AlLiTanks, Tech.CompositeTanks),
                Team = ResearchTeam.Small,
            },

            new CompanyPreset("isar", "Isar Aerospace",
                "Europe's private launch hopeful. Spectrum reached orbit on its second flight in September 2026, flying from Andøya in Norway. " +
                "Raised a €270M Series D in June 2026.",
                "Hard: one young rocket and two years of cash; investors are keen",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Chevrons, C(0), C(10), true),
                new GeodeticPosition(48.06, 11.67, 0), "Ottobrunn, near Munich", "Germany", "DEU",
                new[] { "andoya" },
                () => new List<RocketBlueprint> { Spectrum() },
                () =>
                {
                    var f = new FinancialStart
                    {
                        CashMillions = 420, MarketPremiumMillions = 1_600, IsPublic = false,
                        HistoryQuarters = 4, HistoryGrowthPerQuarter = 1.03,
                    };
                    f.Recurring.Add(new RecurringItem("Launch contracts and studies", LedgerCategory.ExistingBusinessRevenue, 1.5));
                    f.Recurring.Add(new RecurringItem("Staff, test sites and production", LedgerCategory.ExistingBusinessCosts, 9));
                    f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 5));
                    f.Assets.Add(new StartingAsset("Ottobrunn factory and test stands", AssetKind.Facility, 120, 20));
                    f.Assets.Add(new StartingAsset("Andøya launch pad", AssetKind.LaunchInfrastructure, 40, 20));
                    f.Loans.Add(new StartingLoan("Convertible notes", 165, 8, 20));
                    f.CapTable.Add(new Shareholder("You (founders)", 25, isPlayer: true));
                    f.CapTable.Add(new Shareholder("Venture investors", 75));
                    return f;
                })
            {
                KnownTech = Known(Era1(TechBranch.HumanFlight, TechBranch.Satellites)),
                Team = ResearchTeam.Small,
            },
        };

        // Real companies start as launch providers: no satellite know-how of their own for now.

        /// <summary>Every era 1 node except those in the given branches.</summary>
        /// <summary>Every era 1 node outside the skipped branches. Skipping Satellites also skips Payloads: no satellite know-how at all.</summary>
        private static List<string> Era1(params TechBranch[] skip)
        {
            var ids = new List<string>();
            bool noSatellites = Array.IndexOf(skip, TechBranch.Satellites) >= 0;
            foreach (var node in TechTree.All)
            {
                if (node.Era != 1 || Array.IndexOf(skip, node.Branch) >= 0) continue;
                if (noSatellites && node.Branch == TechBranch.Payloads) continue;
                ids.Add(node.Id);
            }
            return ids;
        }

        private static string[] Known(List<string> baseline, params string[] more)
        {
            var ids = new List<string>(baseline);
            foreach (var id in more)
            {
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids.ToArray();
        }

        public static CompanyPreset Get(string id)
        {
            foreach (var p in All)
            {
                if (p.Id == id) return p;
            }
            return null;
        }

        /// <summary>
        /// Flights a real company's rocket has behind it when the game starts, so a proven rocket is as reliable as it is in
        /// life (rough game estimates of each record by late 2026). 0 for anything else.
        /// </summary>
        /// <summary>Booster landings a real company has behind it when the game starts (rough game estimates). 0 for anything else.</summary>
        public static int HeritageLandings(string presetId)
        {
            switch (presetId)
            {
                case "spacex": return 450;
                case "blueorigin": return 30;
                default: return 0;
            }
        }

        /// <summary>The design with its first stage landing after each flight, as a reusable rocket flies.</summary>
        private static RocketBlueprint Recovered(RocketBlueprint rocket)
        {
            rocket.RecoverFirstStage = true;
            return rocket;
        }

        public static int HeritageFlights(string presetId, string rocketName)
        {
            if (presetId == null || rocketName == null) return 0;
            switch (presetId + "|" + rocketName)
            {
                case "spacex|Falcon 9": return 500;
                case "rocketlab|Electron": return 75;
                case "blueorigin|New Glenn": return 4;
                case "firefly|Alpha": return 7;
                case "isar|Spectrum": return 2;
                default: return 0;
            }
        }

        // Propellant loads are tuned so each rocket's expendable payload to a 300 km orbit lands near its
        // published figure: Falcon 9 ~20 t, Electron ~250 kg, New Glenn ~50 t, Alpha ~1.1 t, Spectrum ~1 t.

        public static RocketBlueprint Falcon9() => new RocketBlueprint("Falcon 9", new[]
        {
            new StageBlueprint("merlin-1d", 9, 396),
            new StageBlueprint("merlin-vac", 1, 93),
        });

        public static RocketBlueprint Electron() => new RocketBlueprint("Electron", new[]
        {
            new StageBlueprint("rutherford", 9, 10.5),
            new StageBlueprint("rutherford-vac", 1, 2.6),
        });

        public static RocketBlueprint NewGlenn() => new RocketBlueprint("New Glenn", new[]
        {
            new StageBlueprint("be-4", 7, 850),
            new StageBlueprint("be-3u", 2, 95),
        });

        public static RocketBlueprint Alpha() => new RocketBlueprint("Alpha", new[]
        {
            new StageBlueprint("reaver", 4, 40),
            new StageBlueprint("lightning", 1, 7.5),
        });

        public static RocketBlueprint Spectrum() => new RocketBlueprint("Spectrum", new[]
        {
            new StageBlueprint("aquila", 9, 39),
            new StageBlueprint("aquila-vac", 1, 7.5),
        });
    }
}
