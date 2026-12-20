using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>What a rocket can lift to an orbit, and from where.</summary>
    public readonly struct LaunchOption
    {
        public LaunchOption(RocketBlueprint rocket, LaunchSite site, double capacityKg)
        {
            Rocket = rocket;
            Site = site;
            CapacityKg = capacityKg;
        }

        public RocketBlueprint Rocket { get; }
        public LaunchSite Site { get; }
        public double CapacityKg { get; }
        public bool Exists => Rocket != null;
    }

    public static class LaunchCapability
    {
        /// <summary>The rocket and site that can lift the most to a circular orbit (none if nothing reaches it).</summary>
        public static LaunchOption Best(IEnumerable<RocketBlueprint> rockets, IEnumerable<LaunchSite> sites, double altitudeKm,
            double inclinationDeg, double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps)
        {
            var best = new LaunchOption(null, null, 0);
            var siteList = sites.ToList();
            foreach (var rocket in rockets)
            {
                if (rocket == null || !rocket.IsValid) continue;
                var design = rocket.ToDesign();
                foreach (var site in siteList)
                {
                    var ascent = LaunchBudget.ToCircularOrbit(site.Position.LatitudeDeg, altitudeKm * 1000, inclinationDeg, ascentLossesMps);
                    if (!ascent.Reachable) continue;
                    double kg = PayloadCalculator.MaxPayloadKg(design, ascent.DeltaVMps);
                    if (kg > best.CapacityKg) best = new LaunchOption(rocket, site, kg);
                }
            }
            return best;
        }
    }

    /// <summary>A rocket a rival sells, its price per launch and where it flies from.</summary>
    public sealed class RivalVehicle
    {
        public RivalVehicle(RocketBlueprint blueprint, double priceMillions, params string[] siteIds)
        {
            Blueprint = blueprint;
            PriceMillions = priceMillions;
            Sites = LaunchSiteCatalog.All.Where(s => siteIds.Contains(s.Id)).ToList();
        }

        public RocketBlueprint Blueprint { get; }
        public string Name => Blueprint.Name;
        public double PriceMillions { get; }
        public IReadOnlyList<LaunchSite> Sites { get; }

        /// <summary>Flights it had made before the game started (game estimates).</summary>
        public int HeritageFlights { get; set; }
    }

    /// <summary>A group of identical satellites a company has in orbit.</summary>
    public sealed class RivalSatellites
    {
        public RivalSatellites(string namePrefix, PayloadKind kind, double massKg, int count)
        {
            NamePrefix = namePrefix;
            Kind = kind;
            MassKg = massKg;
            Count = count;
        }

        public string NamePrefix { get; }
        public PayloadKind Kind { get; }
        public double MassKg { get; }
        public int Count { get; }
    }

    /// <summary>
    /// Satellites a company buys for its own fleet or network: it orders them from satellite makers, then books a launch for
    /// them once they're built, and pays for both from its own cash.
    /// </summary>
    public sealed class RivalOrderPlan
    {
        public PayloadKind Kind { get; set; }
        /// <summary>Name of the programme, e.g. "Brightwater Gen-2"; each order adds a batch number.</summary>
        public string Program { get; set; }
        /// <summary>What the satellites are, e.g. "Earth imaging satellites".</summary>
        public string PayloadType { get; set; }
        public double MinKg { get; set; }
        public double MaxKg { get; set; }
        public int MinCount { get; set; } = 1;
        public int MaxCount { get; set; } = 1;
        public string OrbitName { get; set; }
        public double AltitudeKm { get; set; }
        /// <summary>0 for a sun-synchronous orbit (worked out from the altitude).</summary>
        public double InclinationDeg { get; set; }
        /// <summary>Orders a year on average, while it has the cash and nothing on order.</summary>
        public double OrdersPerYear { get; set; }
        /// <summary>It stops ordering once it has this many of these satellites.</summary>
        public int MaxSatellites { get; set; }
        /// <summary>The satellites join the company's connectivity network.</summary>
        public bool ForNetwork { get; set; }
        /// <summary>Income each new satellite brings in a month (imagery sold), in millions.</summary>
        public double MonthlyRevenuePerSatellite { get; set; }
    }

    /// <summary>Another company competing for the same contracts: it launches, builds satellites, or sells satellite services.</summary>
    public sealed class RivalCompany
    {
        /// <summary>Launches and satellite builds it has won and not finished.</summary>
        internal readonly List<ClientContract> Backlog = new List<ClientContract>();

        /// <summary>Services it is providing.</summary>
        internal readonly List<ClientContract> Services = new List<ClientContract>();

        public RivalCompany(string id, string name, string country, LogoDesign logo, string presetId, IEnumerable<RivalVehicle> vehicles)
        {
            Id = id;
            Name = name;
            Country = country;
            Logo = logo;
            PresetId = presetId;
            Vehicles = vehicles.ToList();
        }

        public string Id { get; }
        public string Name { get; }
        public string Country { get; }
        public LogoDesign Logo { get; }
        /// <summary>The real-company start it matches, or null for a fictional company.</summary>
        public string PresetId { get; }
        public IReadOnlyList<RivalVehicle> Vehicles { get; }

        /// <summary>What kind of company it is, in a few words.</summary>
        public string Kind { get; set; } = "Launch provider";

        /// <summary>A sentence about the company.</summary>
        public string About { get; set; } = "";

        // ----- What a buyer takes over ----------------------------------------------------------------

        /// <summary>Launch pads it owns: site id and level.</summary>
        public List<(string siteId, int level)> Pads { get; } = new List<(string, int)>();

        /// <summary>Its headquarters buildings and their modules (an empty list is the main building alone).</summary>
        public Dictionary<FacilityKind, List<string>> Buildings { get; } = new Dictionary<FacilityKind, List<string>>();

        /// <summary>What its engineers know (technology ids).</summary>
        public List<string> KnownTech { get; } = new List<string>();

        /// <summary>Its own satellites in orbit.</summary>
        public List<RivalSatellites> Fleet { get; } = new List<RivalSatellites>();

        /// <summary>Makes the engines on its rockets (a real company's id), or null.</summary>
        public string EngineMaker { get; set; }

        /// <summary>The engine maker it buys its engines from (a company id), or null if it makes its own.</summary>
        public string EngineSupplier { get; set; }

        /// <summary>Satellites it orders for itself from other companies, or null if it doesn't.</summary>
        public RivalOrderPlan OrderPlan { get; set; }

        /// <summary>Orders it has placed with other companies (satellites and launches for itself).</summary>
        public int OrdersPlaced { get; internal set; }

        /// <summary>Money it has paid other companies: satellites, launches and engines.</summary>
        public double SpentWithSuppliersMillions { get; internal set; }

        /// <summary>Money other companies (including the player) have paid it.</summary>
        public double SalesToCompaniesMillions { get; internal set; }

        // ----- Books ------------------------------------------------------------------------------------

        /// <summary>Day-one books (rough game estimates). The market opens them when the game starts.</summary>
        internal Func<FinancialStart> StartingBooks { get; set; }

        /// <summary>Its books: revenue, costs, R&D, cash and debt, and so its market value and P/E.</summary>
        public CompanyFinances Books { get; private set; }

        /// <summary>What it's worth: its market capitalisation if it's listed, its private valuation if not.</summary>
        public double MarketCapMillions => Books?.Valuation ?? 0;

        public bool IsListed => Books?.IsPublic ?? false;

        /// <summary>Its R&D budget each month on day one; the company moves its spending around this.</summary>
        internal double BaseResearchMonthly
        {
            get
            {
                if (_baseResearch == null)
                {
                    var start = StartingBooks?.Invoke();
                    _baseResearch = start?.Recurring.Where(r => r.Category == LedgerCategory.Research).Sum(r => r.MonthlyMillions) ?? 0;
                }
                return _baseResearch.Value;
            }
        }

        private double? _baseResearch;

        /// <summary>Opens the company's books on the day the game starts (or a save made before companies had books is loaded).</summary>
        internal void OpenBooks(DateTime startUtc, int seed)
        {
            var start = StartingBooks?.Invoke() ?? new FinancialStart { CashMillions = 50 };
            start.EntriesKept = RivalEntriesKept;
            AttachBooks(start.Create(startUtc, seed));
        }

        /// <summary>Ledger entries kept for a rival: its reports matter, not each transaction.</summary>
        internal const int RivalEntriesKept = 60;

        internal void AttachBooks(CompanyFinances books)
        {
            if (Books != null) Books.QuarterClosed -= PlanResearch;
            Books = books;
            if (books == null) return;
            books.KeepEntries(RivalEntriesKept);
            books.QuarterClosed += PlanResearch;
        }

        /// <summary>The company's R&D budget item.</summary>
        internal RecurringItem ResearchItem =>
            Books?.Recurring.FirstOrDefault(r => r.Name == CompanyFinances.ResearchProgrammesName && r.Category == LedgerCategory.Research);

        /// <summary>
        /// Each quarter the company decides what to spend on R&D: it pushes harder when it's making money or has cash to
        /// spare, holds or trims when money is tight, and cuts hard when it's running out. Now and then it launches a big
        /// new programme, or a cost-cutting drive. It sells new shares if it would otherwise run out of cash.
        /// </summary>
        private void PlanResearch(QuarterReport closed)
        {
            var books = Books;
            var item = ResearchItem;
            if (books == null || closed == null) return;
            var random = new Random(StableSeed(Id) * 31 + closed.Quarter.Year * 4 + closed.Quarter.Quarter);

            double monthlyNet = (closed.OperatingCashFlow + closed.Total(LedgerCategory.OwnerSupport)) / 3;
            double burn = Math.Max(0, -monthlyNet);
            double runway = burn > 1e-6 ? books.Cash / burn : double.PositiveInfinity;

            if (item != null)
            {
                double factor;
                double roll = random.NextDouble();
                if (runway < 9) factor = 0.6;
                else if (runway < 18) factor = roll < 0.5 ? 0.85 : 1.0;
                else if (closed.NetIncome > 0 || runway > 36)
                    factor = roll < 0.12 ? 1.4 : roll < 0.55 ? 1.12 : roll < 0.9 ? 1.0 : 0.75;
                else factor = roll < 0.5 ? 1.0 : roll < 0.8 ? 0.9 : 1.1;

                double revenueMonthly = closed.Revenue / 3;
                double floor = BaseResearchMonthly * 0.25;
                double ceiling = Math.Max(BaseResearchMonthly * 4, revenueMonthly * 0.5);
                double next = Math.Max(floor, Math.Min(ceiling, item.MonthlyMillions * factor));
                books.SetRecurringAmount(item, Math.Round(next, 2));
            }

            // Running low: sell new shares to cover two years of losses.
            if (burn > 1e-6 && books.Cash < 6 * burn)
            {
                books.Earn(LedgerCategory.EquityRaised, Math.Round(24 * burn, 1), "New shares sold to investors");
            }
        }

        /// <summary>A hash of the id that is the same on every run (string hashes change between runs).</summary>
        internal static int StableSeed(string id)
        {
            unchecked
            {
                int h = (int)2166136261;
                foreach (char c in id ?? "") h = (h ^ c) * 16777619;
                return h & 0x7fffffff;
            }
        }

        /// <summary>Contract launches it can fly in a year.</summary>
        public int ContractLaunchesPerYear { get; set; } = 6;
        /// <summary>Launches for its own business (its constellation, its own missions).</summary>
        public double OwnLaunchesPerYear { get; set; }
        public double Reliability { get; set; } = 0.92;
        /// <summary>0 to 100. Clients pay more to fly with companies they trust.</summary>
        public double Reputation { get; set; } = 50;
        /// <summary>How it prices against its list price: below 1 undercuts.</summary>
        public double PriceFactor { get; set; } = 1;
        /// <summary>Sells spare room on its big rocket to small satellites going to sun-synchronous orbit.</summary>
        public bool OffersRideshare { get; set; }

        /// <summary>Heaviest satellite it builds for clients; 0 if it doesn't build satellites.</summary>
        public double SatelliteMaxKg { get; set; }
        /// <summary>Client satellites it can have in production at once.</summary>
        public int BuildsAtOnce { get; set; }

        /// <summary>Satellite services it sells (connectivity, imagery), and how many clients it can serve at once.</summary>
        public PayloadKind[] ServiceKinds { get; set; } = new PayloadKind[0];
        public int ServiceCapacity { get; set; }

        public bool Launches => Vehicles.Count > 0;
        public bool BuildsSatellites => SatelliteMaxKg > 0;
        public bool SellsServices => ServiceKinds.Length > 0;

        /// <summary>What it offers, in a few words.</summary>
        public string Offers
        {
            get
            {
                var parts = new List<string>();
                if (Launches) parts.Add(string.Join(", ", Vehicles.Select(v => v.Name)));
                if (BuildsSatellites) parts.Add($"satellites up to {(SatelliteMaxKg >= 1000 ? $"{SatelliteMaxKg / 1000:0.#} t" : $"{SatelliteMaxKg:N0} kg")}");
                if (SellsServices) parts.Add(string.Join(" and ", ServiceKinds.Select(k => k == PayloadKind.EarthImaging ? "imagery" : "connectivity")) + " service");
                return string.Join("; ", parts);
            }
        }

        internal int LaunchBacklog => Backlog.Count(c => c.Type == ContractType.Launch);
        internal int BuildBacklog => Backlog.Count(c => c.Type == ContractType.SatelliteBuild);

        public int LaunchesThisYear { get; internal set; }
        public int LaunchesTotal { get; internal set; }
        public int Failures { get; internal set; }
        public int ContractsWon { get; internal set; }
        public double ContractRevenueMillions { get; internal set; }
        /// <summary>Contracts won and still to fly, deliver or serve.</summary>
        public int BacklogCount => Backlog.Count + Services.Count;

        /// <summary>Its cheapest rocket that can do the job, with the site it would use.</summary>
        internal (RivalVehicle vehicle, LaunchSite site) CheapestFor(ClientContract contract) =>
            CheapestFor(contract.PayloadKg, contract.AltitudeKm, contract.InclinationDeg);

        /// <summary>Its cheapest rocket that can lift this mass to a circular orbit, with the site it would use.</summary>
        internal (RivalVehicle vehicle, LaunchSite site) CheapestFor(double payloadKg, double altitudeKm, double inclinationDeg)
        {
            foreach (var vehicle in Vehicles.OrderBy(v => v.PriceMillions))
            {
                var option = LaunchCapability.Best(new[] { vehicle.Blueprint }, vehicle.Sites, altitudeKm, inclinationDeg);
                if (option.Exists && option.CapacityKg >= payloadKg) return (vehicle, option.Site);
            }
            return (null, null);
        }
    }

    /// <summary>The launch companies in the game world. Prices and rates are rough game estimates.</summary>
    public static class RivalCatalog
    {
        /// <summary>Reputation a company starts with; real companies start with their track record.</summary>
        public static double StartingReputation(string presetId)
        {
            switch (presetId)
            {
                case "spacex": return 95;
                case "rocketlab": return 80;
                case "blueorigin": return 55;
                case "firefly": return 50;
                case "isar": return 35;
                default: return 25;
            }
        }

        /// <summary>Every rival except the company the player runs; in a space-race game, the companies of the 1960s.</summary>
        public static List<RivalCompany> Create(string playerPresetId, GameEra era)
        {
            return era == GameEra.SpaceRace ? HistoricalRivals.Create() : Create(playerPresetId);
        }

        /// <summary>Every rival except the company the player runs.</summary>
        public static List<RivalCompany> Create(string playerPresetId)
        {
            var list = new List<RivalCompany>();

            void AddPreset(string id, double price, int perYear, double own, double reliability, double priceFactor, bool rideshare = false)
            {
                if (id == playerPresetId) return;
                var preset = CompanyPresets.Get(id);
                var rockets = preset.CreateRockets();
                // Rivals' prices are fixed; their rockets count as flown expendable, at full lift, when matched to payloads.
                foreach (var r in rockets) r.RecoverFirstStage = false;
                var vehicles = rockets.Select(r => new RivalVehicle(r, price, preset.HomeSiteIds.ToArray())
                {
                    HeritageFlights = CompanyPresets.HeritageFlights(id, r.Name),
                });
                var rival = new RivalCompany(id, preset.Name, preset.HqCountry, preset.Logo, id, vehicles)
                {
                    ContractLaunchesPerYear = perYear,
                    OwnLaunchesPerYear = own,
                    Reliability = reliability,
                    Reputation = StartingReputation(id),
                    PriceFactor = priceFactor,
                    OffersRideshare = rideshare,
                    Kind = "Launch provider",
                    About = preset.Summary,
                    EngineMaker = id,
                    StartingBooks = preset.CreateFinances,
                };
                foreach (var site in preset.HomeSiteIds) rival.Pads.Add((site, preset.PadLevel));
                rival.Buildings[FacilityKind.RocketFactory] = ModuleCatalog.StarterSet(FacilityKind.RocketFactory, preset.FactoryLevel).ToList();
                rival.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, preset.MissionControlLevel).ToList();
                rival.Buildings[FacilityKind.ResearchLab] = ModuleCatalog.StarterSet(FacilityKind.ResearchLab, preset.LabLevel).ToList();
                rival.KnownTech.AddRange(preset.KnownTech);
                list.Add(rival);
            }

            AddPreset("spacex", 70, 30, 140, 0.99, 1.0, rideshare: true);
            var spacex = list.FirstOrDefault(r => r.Id == "spacex");
            if (spacex != null)
            {
                // Sells connectivity from its own constellation.
                spacex.ServiceKinds = new[] { PayloadKind.Communications };
                spacex.ServiceCapacity = 8;
                spacex.Kind = "Launch provider and operator";
                spacex.Fleet.Add(new RivalSatellites("Starlink shell", PayloadKind.Communications, 18_000, 10));
            }
            AddPreset("rocketlab", 8.5, 18, 2, 0.95, 0.97);
            AddPreset("blueorigin", 95, 8, 3, 0.9, 0.92);
            AddPreset("firefly", 15, 6, 1, 0.86, 0.95);
            AddPreset("isar", 12, 4, 0.5, 0.8, 0.9);

            var hired = LaunchMarket.Vehicles();
            var palette = LogoPalette.Colors;

            // Fictional launch companies. They fly the rockets other companies hire.
            var kestrel = new RivalCompany("kestrel", "Kestrel Launch Services", "United Kingdom",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Comet, palette[3], palette[10], true, "Kestrel Launch Services"), null,
                new[] { new RivalVehicle(Renamed(hired[0], "Kestrel"), 8.5, "saxavord") { HeritageFlights = 14 } })
            {
                ContractLaunchesPerYear = 8, Reliability = 0.9, Reputation = 45, PriceFactor = 0.95,
                EngineSupplier = EngineCatalog.CorvaneId,
                About = "Small-launch start-up flying a light rocket from Shetland, with a young factory and a long order list. It buys its engines from Corvane.",
                StartingBooks = () => Books(cash: 140, premium: 300, listed: false, growth: 1.06,
                    revenue: ("Government and rideshare work", 1.5), costs: ("Staff, production and test sites", 4), research: 1.5,
                    contractRevenue: 0.6, contractCosts: 0.4, assets: new[] { Asset("Factory and test stand", AssetKind.Facility, 60, 20), Asset("Shetland launch pad", AssetKind.LaunchInfrastructure, 25, 20) }),
            };
            kestrel.Pads.Add(("saxavord", 1));
            kestrel.Buildings[FacilityKind.RocketFactory] = new List<string> { ModuleCatalog.TankLine };
            kestrel.Buildings[FacilityKind.MissionControl] = new List<string>();
            kestrel.KnownTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.Staging, Tech.Telemetry, Tech.SteelTanks });
            list.Add(kestrel);

            var meridian = new RivalCompany("meridian", "Meridian Orbital", "France",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Trajectory, palette[1], palette[5], false, "Meridian Orbital"), null,
                new[] { new RivalVehicle(Renamed(hired[1], "Meridian M2"), 62, "kourou") { HeritageFlights = 45 } })
            {
                ContractLaunchesPerYear = 10, OwnLaunchesPerYear = 1, Reliability = 0.95, Reputation = 70, PriceFactor = 1.0,
                EngineSupplier = EngineCatalog.CorvaneId,
                About = "Europe's established medium launcher, flying from Kourou with steady government work behind it. Its engines come from Corvane.",
                StartingBooks = () => Books(cash: 900, premium: 600, listed: true, growth: 1.02,
                    revenue: ("European government launches", 40), costs: ("Production and launch operations", 21.5), research: 3.5,
                    contractRevenue: 8, contractCosts: 5.6,
                    assets: new[] { Asset("Factories in France and Germany", AssetKind.Facility, 700, 25), Asset("Kourou launch complex", AssetKind.LaunchInfrastructure, 400, 20) },
                    debt: 300),
            };
            meridian.Pads.Add(("kourou", 2));
            meridian.Buildings[FacilityKind.RocketFactory] = ModuleCatalog.StarterSet(FacilityKind.RocketFactory, 2).ToList();
            meridian.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 2).ToList();
            meridian.Buildings[FacilityKind.ResearchLab] = new List<string>();
            meridian.KnownTech.AddRange(new[]
            {
                Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.ThrottleRestart, Tech.Staging, Tech.SteelTanks, Tech.AlLiTanks,
                Tech.Telemetry, Tech.AscentProfiles,
            });
            list.Add(meridian);

            var atlas = new RivalCompany("atlasridge", "Atlas Ridge Heavy Lift", "United States",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Starburst, palette[7], palette[10], true, "Atlas Ridge Heavy Lift"), null,
                new[] { new RivalVehicle(Renamed(hired[2], "Ridgeline Heavy"), 115, "cape-canaveral") { HeritageFlights = 30 } })
            {
                ContractLaunchesPerYear = 4, Reliability = 0.93, Reputation = 65, PriceFactor = 1.0,
                About = "Heavy-lift specialist flying big methane rockets from Florida, mostly for government missions.",
                StartingBooks = () => Books(cash: 1_200, premium: 1_500, listed: false, growth: 1.01,
                    revenue: ("Government missions", 135), costs: ("Production and launch operations", 75), research: 8,
                    assets: new[] { Asset("Factory and engine plant", AssetKind.Facility, 2_500, 25), Asset("Florida launch complex", AssetKind.LaunchInfrastructure, 1_500, 20) },
                    debt: 600),
            };
            atlas.Pads.Add(("cape-canaveral", 3));
            atlas.Buildings[FacilityKind.RocketFactory] = ModuleCatalog.StarterSet(FacilityKind.RocketFactory, 3).ToList();
            atlas.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 2).ToList();
            atlas.Buildings[FacilityKind.ResearchLab] = ModuleCatalog.StarterSet(FacilityKind.ResearchLab, 2).ToList();
            atlas.KnownTech.AddRange(new[]
            {
                Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.MethaneEngines, Tech.HydrogenEngines, Tech.ThrottleRestart,
                Tech.Staging, Tech.SteelTanks, Tech.AlLiTanks, Tech.Telemetry, Tech.AscentProfiles,
            });
            list.Add(atlas);

            // Satellite builders and service operators (all fictional).
            var kettleby = new RivalCompany("kettleby", "Kettleby Spacecraft", "United Kingdom",
                new LogoDesign(LogoShape.Square, LogoSymbol.Satellite, palette[5], palette[10], false, "Kettleby Spacecraft"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 1_500, BuildsAtOnce = 4, Reliability = 0.9, Reputation = 60, PriceFactor = 1.0,
                Kind = "Satellite manufacturer",
                About = "Builds small and medium satellites for science agencies, governments and start-ups.",
                StartingBooks = () => Books(cash: 120, premium: 250, listed: false, growth: 1.03,
                    revenue: ("Government and science missions", 14.5), costs: ("Staff and production", 10.5), research: 1.5,
                    contractRevenue: 3.3, contractCosts: 2.5, assets: new[] { Asset("Clean rooms and test halls", AssetKind.Facility, 150, 20) }),
            };
            kettleby.Buildings[FacilityKind.SatelliteFactory] = ModuleCatalog.StarterSet(FacilityKind.SatelliteFactory, 2).ToList();
            kettleby.Buildings[FacilityKind.MissionControl] = new List<string>();
            kettleby.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.MediumBus, Tech.GroundStations, Tech.Comms, Tech.Imaging });
            list.Add(kettleby);

            var novaform = new RivalCompany("novaform", "Novaform Systems", "United States",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Constellation, palette[8], palette[10], true, "Novaform Systems"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 6_000, BuildsAtOnce = 5, Reliability = 0.93, Reputation = 75, PriceFactor = 1.08,
                Kind = "Satellite manufacturer",
                About = "Big-satellite maker: geostationary communications satellites and spy-grade imaging satellites.",
                StartingBooks = () => Books(cash: 600, premium: 1_200, listed: true, growth: 1.02,
                    revenue: ("Government and commercial spacecraft", 85), costs: ("Staff and production", 50.5), research: 7,
                    contractRevenue: 5.5, contractCosts: 4.1,
                    assets: new[] { Asset("Factories and test centres", AssetKind.Facility, 1_500, 25), Asset("Production lines", AssetKind.Equipment, 400, 10) },
                    debt: 500),
            };
            novaform.Buildings[FacilityKind.SatelliteFactory] = ModuleCatalog.StarterSet(FacilityKind.SatelliteFactory, 3).ToList();
            novaform.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 2).ToList();
            novaform.Buildings[FacilityKind.ResearchLab] = ModuleCatalog.StarterSet(FacilityKind.ResearchLab, 2).ToList();
            novaform.KnownTech.AddRange(new[]
            {
                Tech.CubeSats, Tech.SmallBus, Tech.MediumBus, Tech.LargeBus, Tech.GroundStations, Tech.Comms, Tech.Imaging,
            });
            list.Add(novaform);

            var lindqvist = new RivalCompany("lindqvist", "Lindqvist Orbital", "Sweden",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Orbit, palette[2], palette[10], false, "Lindqvist Orbital"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 300, BuildsAtOnce = 3, Reliability = 0.85, Reputation = 45, PriceFactor = 0.9,
                Kind = "Satellite manufacturer",
                About = "Young small-satellite maker growing fast on cheap, quick-to-build imaging satellites.",
                StartingBooks = () => Books(cash: 45, premium: 220, listed: false, growth: 1.12,
                    revenue: ("Small satellites and parts", 3), costs: ("Staff and production", 3.4), research: 1.2,
                    contractRevenue: 0.8, contractCosts: 0.6, assets: new[] { Asset("Workshop and clean room", AssetKind.Facility, 20, 15) }),
            };
            lindqvist.Buildings[FacilityKind.SatelliteFactory] = new List<string> { ModuleCatalog.CleanRoom };
            lindqvist.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Imaging });
            list.Add(lindqvist);

            var skyweave = new RivalCompany("skyweave", "Skyweave Networks", "United States",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Globe, palette[4], palette[10], true, "Skyweave Networks"), null,
                new RivalVehicle[0])
            {
                ServiceKinds = new[] { PayloadKind.Communications }, ServiceCapacity = 10, Reliability = 0.95, Reputation = 70, PriceFactor = 1.0,
                Kind = "Satellite operator",
                About = "Sells connectivity to airlines, ships and governments from its own communications satellites.",
                StartingBooks = () => Books(cash: 400, premium: 900, listed: true, growth: 1.03,
                    revenue: ("Connectivity subscriptions", 64), costs: ("Network operations", 24), research: 3,
                    contractRevenue: 1, contractCosts: 0.3,
                    assets: new[] { Asset("Skyweave satellites", AssetKind.Satellite, 2_400, 10), Asset("Ground network", AssetKind.Equipment, 300, 15) },
                    debt: 1_000),
            };
            skyweave.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 2).ToList();
            skyweave.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.MediumBus, Tech.GroundStations, Tech.Comms });
            skyweave.Fleet.Add(new RivalSatellites("Skyweave", PayloadKind.Communications, 2_500, 6));
            // It is building a low-orbit network for internet-of-things devices, batch by batch.
            skyweave.OrderPlan = new RivalOrderPlan
            {
                Kind = PayloadKind.Communications, Program = "Skyweave Low", PayloadType = "Internet-of-things satellites",
                MinKg = 80, MaxKg = 120, MinCount = 8, MaxCount = 16, OrbitName = "Low Earth orbit", AltitudeKm = 550, InclinationDeg = 53,
                OrdersPerYear = 1.4, MaxSatellites = 160, ForNetwork = true,
            };
            list.Add(skyweave);

            var brightwater = new RivalCompany("brightwater", "Brightwater Earth Data", "Canada",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Star, palette[6], palette[10], false, "Brightwater Earth Data"), null,
                new RivalVehicle[0])
            {
                ServiceKinds = new[] { PayloadKind.EarthImaging }, ServiceCapacity = 8, Reliability = 0.95, Reputation = 60, PriceFactor = 0.95,
                Kind = "Earth observation",
                About = "Runs a fleet of small imaging satellites and sells pictures and crop, ice and shipping data.",
                StartingBooks = () => Books(cash: 180, premium: 500, listed: true, growth: 1.06,
                    revenue: ("Imagery and analytics", 16), costs: ("Operations and sales", 9), research: 2.5,
                    contractRevenue: 0.8, contractCosts: 0.25, assets: new[] { Asset("Brightwater satellites", AssetKind.Satellite, 300, 6) }),
            };
            brightwater.Buildings[FacilityKind.MissionControl] = new List<string> { ModuleCatalog.Consoles };
            brightwater.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Imaging });
            brightwater.Fleet.Add(new RivalSatellites("Brightwater", PayloadKind.EarthImaging, 150, 14));
            // It adds new imaging satellites a few at a time, bought from satellite makers and launched by whoever bids lowest.
            brightwater.OrderPlan = new RivalOrderPlan
            {
                Kind = PayloadKind.EarthImaging, Program = "Brightwater Gen-2", PayloadType = "Earth imaging satellites",
                MinKg = 150, MaxKg = 260, MinCount = 2, MaxCount = 4, OrbitName = "Sun-synchronous", AltitudeKm = 550,
                OrdersPerYear = 1.6, MaxSatellites = 40, MonthlyRevenuePerSatellite = 0.3,
            };
            list.Add(brightwater);

            // Companies that don't bid for contracts but can be bought for what they know and own.
            var corvane = new RivalCompany("corvane", "Corvane Propulsion", "United States",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Chevrons, palette[0], palette[10], true, "Corvane Propulsion"), null,
                new RivalVehicle[0])
            {
                Reputation = 55, Kind = "Engine maker", EngineMaker = EngineCatalog.CorvaneId,
                About = "Designs, builds and tests rocket engines for other companies, strong in hydrogen and methane. Any company can " +
                        "buy its Kite, Osprey and Lantern engines; Kestrel and Meridian fly them.",
                StartingBooks = () => Books(cash: 220, premium: 500, listed: false, growth: 1.05,
                    revenue: ("Engine sales and test services", 22), costs: ("Staff, production and test stands", 14), research: 4,
                    assets: new[] { Asset("Test stands and engine shop", AssetKind.Facility, 250, 20) }),
            };
            corvane.Buildings[FacilityKind.RocketFactory] = new List<string> { ModuleCatalog.EngineShop };
            corvane.Buildings[FacilityKind.ResearchLab] = new List<string> { ModuleCatalog.TestStand, ModuleCatalog.Computing };
            corvane.KnownTech.AddRange(new[]
            {
                Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.HydrogenEngines, Tech.MethaneEngines, Tech.ThrottleRestart, Tech.SteelTanks,
            });
            list.Add(corvane);

            var aurelis = new RivalCompany("aurelis", "Aurelis Ground Networks", "Norway",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Globe, palette[9], palette[10], false, "Aurelis Ground Networks"), null,
                new RivalVehicle[0])
            {
                Reputation = 60, Kind = "Ground station network",
                About = "Runs ground stations from the Arctic to Antarctica and rents antenna time to satellite operators.",
                StartingBooks = () => Books(cash: 160, premium: 300, listed: true, growth: 1.03,
                    revenue: ("Antenna time and data services", 16), costs: ("Station operations", 8), research: 1,
                    assets: new[] { Asset("Ground stations", AssetKind.Equipment, 400, 15) }, debt: 150),
            };
            aurelis.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 2).ToList();
            aurelis.KnownTech.AddRange(new[] { Tech.GroundStations, Tech.CubeSats, Tech.Telemetry });
            list.Add(aurelis);

            // Know-how for the big programmes (stations, the Gateway, the Moon base): it decides who can bid on which lots.
            void AddProgrammeTech(string id, params string[] tech)
            {
                var rival = list.FirstOrDefault(r => r.Id == id);
                if (rival == null) return;
                foreach (var t in tech)
                {
                    if (!rival.KnownTech.Contains(t)) rival.KnownTech.Add(t);
                }
            }
            AddProgrammeTech("spacex", Tech.AutonomousDocking, Tech.CargoSpacecraft, Tech.CrewCapsule, Tech.LifeSupport, Tech.DeepSpaceNavigation,
                Tech.LunarLander);
            AddProgrammeTech("blueorigin", Tech.AutonomousDocking, Tech.LifeSupport, Tech.StationModules, Tech.DeepSpaceNavigation, Tech.LunarLander,
                Tech.InSituResources);
            AddProgrammeTech("rocketlab", Tech.DeepSpaceNavigation, Tech.LunarRelay);
            AddProgrammeTech("firefly", Tech.DeepSpaceNavigation, Tech.LunarLander);
            AddProgrammeTech("meridian", Tech.AutonomousDocking, Tech.CargoSpacecraft);
            AddProgrammeTech("atlasridge", Tech.AutonomousDocking, Tech.CargoSpacecraft);
            AddProgrammeTech("kettleby", Tech.ScienceRacks, Tech.LifeSupport, Tech.HighEfficiencyPower, Tech.HighResOptics, Tech.Radar);
            AddProgrammeTech("novaform", Tech.ScienceRacks, Tech.LifeSupport, Tech.HighEfficiencyPower, Tech.StationModules, Tech.ElectricPropulsion,
                Tech.IonEngines, Tech.DeepSpaceNavigation, Tech.LaserLinks, Tech.LunarRelay, Tech.SurfaceHabitats, Tech.HighResOptics);
            AddProgrammeTech("lindqvist", Tech.ScienceRacks, Tech.Radar);
            return list;
        }

        /// <summary>
        /// What rivals learn as the years go by, in months after the game starts, so that later programmes find bidders.
        /// (Rivals don't research like the player; this is their roadmap.)
        /// </summary>
        public static IReadOnlyList<(string rival, int months, string[] tech)> LaterTechFor(GameEra era) =>
            era == GameEra.SpaceRace ? HistoricalRivals.LaterTech : LaterTech;

        public static readonly IReadOnlyList<(string rival, int months, string[] tech)> LaterTech = new (string, int, string[])[]
        {
            ("novaform", 18, new[] { Tech.SpaceTelescopes }),
            ("kettleby", 20, new[] { Tech.OrbitalServicing }),
            ("kettleby", 24, new[] { Tech.LargeBus, Tech.SpaceTelescopes }),
            ("spacex", 30, new[] { Tech.OrbitalRefuelling }),
            ("blueorigin", 30, new[] { Tech.ClosedLoopLifeSupport }),
            ("novaform", 36, new[] { Tech.OrbitalServicing, Tech.SolarElectricTugs, Tech.PowerBeaming }),
            ("rocketlab", 36, new[] { Tech.HighResOptics, Tech.IonEngines }),
            ("blueorigin", 36, new[] { Tech.CrewCapsule }),
            ("atlasridge", 40, new[] { Tech.OrbitalRefuelling, Tech.LargeBus }),
            ("corvane", 40, new[] { Tech.InSituResources }),
            ("novaform", 48, new[] { Tech.ClosedLoopLifeSupport, Tech.AutonomousDocking }),
            ("blueorigin", 54, new[] { Tech.InSpaceManufacturing, Tech.InflatableHabitats }),
            ("spacex", 54, new[] { Tech.MarsLanding }),
            ("firefly", 60, new[] { Tech.MarsLanding }),
            ("rocketlab", 60, new[] { Tech.SolarElectricTugs }),
            ("kettleby", 66, new[] { Tech.PowerBeaming }),
            ("novaform", 72, new[] { Tech.DeepSpaceOptical, Tech.MarsLanding, Tech.InSpaceManufacturing }),
            ("rocketlab", 72, new[] { Tech.DeepSpaceOptical }),
            ("corvane", 84, new[] { Tech.DeepSpaceNavigation, Tech.OrbitalRefuelling, Tech.NuclearThermal }),
            ("blueorigin", 84, new[] { Tech.SurfaceHabitats }),
            ("spacex", 90, new[] { Tech.MarsPropellantPlant, Tech.ClosedLoopLifeSupport }),
            ("corvane", 90, new[] { Tech.MarsPropellantPlant }),
            ("novaform", 90, new[] { Tech.InflatableHabitats }),
            ("blueorigin", 120, new[] { Tech.ArtificialGravity }),
            ("novaform", 120, new[] { Tech.ArtificialGravity }),
        };

        internal static StartingAsset Asset(string name, AssetKind kind, double value, double years) => new StartingAsset(name, kind, value, years);

        /// <summary>Rough day-one books for a fictional company (game estimates).</summary>
        internal static FinancialStart Books(double cash, double premium, bool listed, double growth, (string name, double monthly) revenue,
            (string name, double monthly) costs, double research, double contractRevenue = 0, double contractCosts = 0,
            StartingAsset[] assets = null, double debt = 0)
        {
            var f = new FinancialStart
            {
                CashMillions = cash, MarketPremiumMillions = premium, IsPublic = listed,
                HistoryQuarters = 4, HistoryGrowthPerQuarter = growth,
            };
            f.Recurring.Add(new RecurringItem(revenue.name, LedgerCategory.ExistingBusinessRevenue, revenue.monthly));
            f.Recurring.Add(new RecurringItem(costs.name, LedgerCategory.ExistingBusinessCosts, costs.monthly));
            f.Recurring.Add(new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, research));
            if (contractRevenue > 0) f.HistoryOnly.Add(new RecurringItem("Contracts", LedgerCategory.ContractRevenue, contractRevenue));
            if (contractCosts > 0) f.HistoryOnly.Add(new RecurringItem("Contract work", LedgerCategory.LaunchCosts, contractCosts));
            if (assets != null) f.Assets.AddRange(assets);
            if (debt > 0) f.Loans.Add(new StartingLoan("Bondholders", debt, 6, 28));
            f.CapTable.Add(new Shareholder(listed ? "Public shareholders" : "Founders and investors", 100));
            return f;
        }

        internal static RocketBlueprint Renamed(RocketBlueprint hired, string name)
        {
            var copy = hired.Clone();
            copy.Name = name;
            copy.HirePriceMillions = null;
            return copy;
        }
    }
}
