using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Buildings
{
    using Math = System.Math;

    public enum FacilityKind
    {
        LaunchPad,
        RocketFactory,
        SatelliteFactory,
        ResearchLab,
        MissionControl,
    }

    public enum FacilityStatus
    {
        NotBuilt,
        UnderConstruction,
        Good,
        /// <summary>Below 60%: modules work at half strength (a worn pad takes twice as long between launches).</summary>
        Worn,
        /// <summary>Below 30%: does nothing until repaired.</summary>
        OutOfService,
    }

    /// <summary>
    /// What each building costs, how long it takes to build, its upkeep and what it does. Launch pads grow in levels;
    /// the buildings at headquarters are a main building that modules are added to, one at a time.
    /// </summary>
    public static class FacilityCatalog
    {
        /// <summary>Launch pads go up to this level.</summary>
        public const int MaxLevel = 3;

        public const double WornBelow = 60;
        public const double OutOfServiceBelow = 30;

        /// <summary>Condition lost each month with a maintenance crew, and without one.</summary>
        public const double MonthlyWear = 1.5;
        public const double MonthlyWearUnmaintained = 5;

        /// <summary>Condition a pad loses with each launch, and with a launch that fails.</summary>
        public const double PadWearPerLaunch = 3;
        public const double PadWearPerFailure = 8;

        /// <summary>A repair from 0% costs this share of what the building cost to build.</summary>
        public const double RepairShare = 0.35;

        /// <summary>Modules of a worn building work at this strength.</summary>
        public const double WornStrength = 0.5;

        public const double AssetLifeYears = 25;

        public static readonly FacilityKind[] HeadquartersKinds =
            { FacilityKind.RocketFactory, FacilityKind.SatelliteFactory, FacilityKind.ResearchLab, FacilityKind.MissionControl };

        // Launch pads, per level 0..3.
        private static readonly double[] PadCosts = { 0, 8, 48, 175 };
        private static readonly int[] PadMonths = { 0, 4, 8, 14 };
        private static readonly double[] PadUpkeep = { 0, 0.12, 0.35, 0.9 };

        // Main buildings at headquarters, in enum order (the pad entry is unused).
        private static readonly double[] MainCosts = { 0, 20, 16, 7, 8 };
        private static readonly int[] MainMonths = { 0, 6, 5, 3, 3 };
        private static readonly double[] MainUpkeep = { 0, 0.25, 0.2, 0.1, 0.1 };

        public static string Name(FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.LaunchPad: return "Launch pad";
                case FacilityKind.RocketFactory: return "Rocket factory";
                case FacilityKind.SatelliteFactory: return "Satellite factory";
                case FacilityKind.ResearchLab: return "Research lab";
                default: return "Mission control";
            }
        }

        /// <summary>The main building that modules are added to.</summary>
        public static string MainBuildingName(FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.RocketFactory: return "Assembly hall";
                case FacilityKind.SatelliteFactory: return "Integration hall";
                case FacilityKind.ResearchLab: return "Laboratory building";
                case FacilityKind.MissionControl: return "Control room";
                default: return "Launch pad";
            }
        }

        public static string Purpose(FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.LaunchPad: return "Your own rockets need a pad at the site they fly from. Bigger pads take heavier rockets and are ready again sooner.";
                case FacilityKind.RocketFactory: return "Builds your own rockets. Add lines and bays to build them for less, and a quality lab so they fail less.";
                case FacilityKind.SatelliteFactory: return "Builds satellites, for yourself and for clients. Each clean room adds a production line.";
                case FacilityKind.ResearchLab: return "Where your research team works. Add computing for more science, project wings to run research side by side, and test labs to finish a field sooner.";
                default: return "Runs your missions, client work and network. More consoles handle more contracts at once; satellite services don't need a console.";
            }
        }

        private static int Clamp(int level) => Math.Max(0, Math.Min(MaxLevel, level));

        /// <summary>
        /// Price of a pad level (a new pad also pays for land and permits at its site), or of a main building at
        /// headquarters (level 1).
        /// </summary>
        public static double BuildCostMillions(FacilityKind kind, int level, LaunchSite site = null)
        {
            if (kind != FacilityKind.LaunchPad) return level >= 1 ? MainCosts[(int)kind] : 0;
            double cost = PadCosts[Clamp(level)];
            if (level == 1 && site != null) cost += 0.1 * site.LandCostMillions;
            return cost;
        }

        public static int BuildMonths(FacilityKind kind, int level) =>
            kind == FacilityKind.LaunchPad ? PadMonths[Clamp(level)] : level >= 1 ? MainMonths[(int)kind] : 0;

        public static double UpkeepMillions(FacilityKind kind, int level) =>
            kind == FacilityKind.LaunchPad ? PadUpkeep[Clamp(level)] : level >= 1 ? MainUpkeep[(int)kind] : 0;

        // ----- Launch pads, by working level -------------------------------------------------------------

        public static double PadMaxLiftoffTonnes(int level) =>
            level <= 0 ? 0 : level == 1 ? 120 : level == 2 ? 900 : double.PositiveInfinity;

        public static int PadTurnaroundDays(int level) => level <= 1 ? 21 : level == 2 ? 12 : 6;

        /// <summary>One line on what a pad does at a level.</summary>
        public static string PadEffect(int level)
        {
            if (level <= 0) return "No launches from here.";
            double t = PadMaxLiftoffTonnes(level);
            return (double.IsInfinity(t) ? "Rockets of any size" : $"Rockets up to {t:N0} t at liftoff") +
                   $", ready again {PadTurnaroundDays(level)} days after a launch.";
        }

        /// <summary>What a headquarters building does without its modules, built or not.</summary>
        public static string MainEffect(FacilityKind kind, bool built)
        {
            switch (kind)
            {
                case FacilityKind.LaunchPad: return PadEffect(built ? 1 : 0);
                case FacilityKind.RocketFactory: return built ? "Builds rockets at standard cost." : "Can't build rockets.";
                case FacilityKind.SatelliteFactory: return built
                    ? "1 production line: builds your satellites for less than makers charge, and client satellites."
                    : "No production: buy satellites from makers, and no client builds.";
                case FacilityKind.ResearchLab: return built ? "Science at 100%; one research project at a time." : "Science at 75% (the team works from offices); one project at a time.";
                default: return built ? "3 contracts at a time." : "1 contract at a time.";
            }
        }
    }

    /// <summary>A module that can be added to a building at headquarters, and what each copy of it does.</summary>
    public sealed class ModuleSpec
    {
        public ModuleSpec(string id, FacilityKind building, string name, string effect, double costMillions, int months,
            double upkeepMillions, int maxCount = 1)
        {
            Id = id;
            Building = building;
            Name = name;
            Effect = effect;
            CostMillions = costMillions;
            Months = months;
            UpkeepMillions = upkeepMillions;
            MaxCount = maxCount;
        }

        public string Id { get; }
        public FacilityKind Building { get; }
        public string Name { get; }

        /// <summary>What one copy does, in a sentence.</summary>
        public string Effect { get; }

        public double CostMillions { get; }
        public int Months { get; }
        public double UpkeepMillions { get; }
        public int MaxCount { get; }

        /// <summary>Another module the building needs first, and how many of it.</summary>
        public string RequiresModule { get; internal set; }
        public int RequiresCount { get; internal set; } = 1;

        /// <summary>Research the company needs first.</summary>
        public string RequiresTech { get; internal set; }

        // Effects of one copy at full strength. Multipliers stack by multiplying; counts add.
        public double TankCost { get; internal set; } = 1;
        public double EngineCost { get; internal set; } = 1;
        public double Production { get; internal set; } = 1;
        public double TankMass { get; internal set; } = 1;
        public double LaunchFailure { get; internal set; } = 1;
        public double SatelliteCost { get; internal set; } = 1;
        public int BuildSlots { get; internal set; }
        /// <summary>Repeat satellites of an order take this share of the first one's build time.</summary>
        public double SeriesBuild { get; internal set; } = 1;
        public double CommsIncome { get; internal set; } = 1;
        public double ExtraScience { get; internal set; }
        public int ResearchSlots { get; internal set; }
        public TechBranch? FasterBranch { get; internal set; }

        /// <summary>Whether this module speeds up research in a branch. The payload lab covers satellites and their payloads.</summary>
        public bool Speeds(TechBranch branch) =>
            FasterBranch == branch || (FasterBranch == TechBranch.Satellites && branch == TechBranch.Payloads);
        public int ContractSlots { get; internal set; }
        public double PadTurnaround { get; internal set; } = 1;
        public double DealChance { get; internal set; } = 1;
        public double BidScore { get; internal set; } = 1;
        public double NetworkQuality { get; internal set; }
        public double SupportCost { get; internal set; } = 1;
    }

    /// <summary>Every module, by building.</summary>
    public static class ModuleCatalog
    {
        /// <summary>A field's research takes this share of the time with its test lab.</summary>
        public const double FasterBranchTime = 0.75;

        private static readonly Dictionary<string, ModuleSpec> ById = new Dictionary<string, ModuleSpec>();

        public static IReadOnlyList<ModuleSpec> All { get; } = Build();

        public static ModuleSpec Get(string id) => id != null && ById.TryGetValue(id, out var m) ? m : null;

        public static IEnumerable<ModuleSpec> For(FacilityKind kind) => All.Where(m => m.Building == kind);

        public const string TankLine = "tank-line";
        public const string EngineShop = "engine-shop";
        public const string IntegrationBay = "integration-bay";
        public const string QualityLab = "quality-lab";
        public const string CompositesShop = "composites-shop";
        public const string CleanRoom = "clean-room";
        public const string ThermalVacuum = "tvac-chamber";
        public const string AntennaRange = "antenna-range";
        public const string ProductionLine = "production-line";
        public const string Computing = "computing";
        public const string ProjectWing = "project-wing";
        public const string TestStand = "test-stand";
        public const string MaterialsLab = "materials-lab";
        public const string SimulationCentre = "simulation-centre";
        public const string PayloadLab = "payload-lab";
        public const string Consoles = "consoles";
        public const string LaunchControl = "launch-control";
        public const string FlightDynamics = "flight-dynamics";
        public const string SalesOffice = "sales-office";
        public const string NetworkCentre = "network-centre";

        private static List<ModuleSpec> Build()
        {
            var list = new List<ModuleSpec>();
            ModuleSpec Add(string id, FacilityKind kind, string name, string effect, double cost, int months, double upkeep, int max = 1)
            {
                var m = new ModuleSpec(id, kind, name, effect, cost, months, upkeep, max);
                list.Add(m);
                ById[id] = m;
                return m;
            }

            const FacilityKind R = FacilityKind.RocketFactory, S = FacilityKind.SatelliteFactory,
                L = FacilityKind.ResearchLab, M = FacilityKind.MissionControl;

            Add(TankLine, R, "Tank welding line", "Tanks cost 15% less.", 30, 4, 0.18).TankCost = 0.85;
            Add(EngineShop, R, "Engine machine shop", "Engines cost 12% less.", 45, 5, 0.25).EngineCost = 0.88;
            Add(IntegrationBay, R, "Integration bay", "Rockets cost 6% less to put together.", 28, 4, 0.15, 3).Production = 0.94;
            Add(QualityLab, R, "Quality assurance lab", "Your rockets fail 25% less often.", 35, 5, 0.2).LaunchFailure = 0.75;
            var composites = Add(CompositesShop, R, "Composites shop", "Tanks weigh 5% less.", 50, 6, 0.3);
            composites.TankMass = 0.95;
            composites.RequiresTech = Tech.CompositeTanks;

            Add(CleanRoom, S, "Clean room", "One more production line: one more satellite built at a time, yours or a client's.", 14, 3, 0.08, 5).BuildSlots = 1;
            Add(ThermalVacuum, S, "Thermal-vacuum chamber", "Satellites cost 8% less (fewer rebuilds after testing).", 25, 4, 0.12).SatelliteCost = 0.92;
            var antenna = Add(AntennaRange, S, "Antenna test range", "New communications satellites earn 10% more.", 18, 3, 0.08);
            antenna.CommsIncome = 1.1;
            antenna.RequiresTech = Tech.Comms;
            var line = Add(ProductionLine, S, "Series production line",
                "Satellites cost 15% less, and repeat satellites of an order are built 40% faster.", 70, 8, 0.35);
            line.SatelliteCost = 0.85;
            line.SeriesBuild = 0.6;
            line.RequiresModule = CleanRoom;
            line.RequiresCount = 2;

            Add(Computing, L, "Computing cluster", "15% more science each month.", 10, 2, 0.06, 3).ExtraScience = 0.15;
            Add(ProjectWing, L, "Project wing", "Run one more research project at the same time.", 40, 6, 0.22, 2).ResearchSlots = 1;
            var stand = Add(TestStand, L, "Engine test stand", "Propulsion research finishes 25% sooner.", 24, 4, 0.12);
            stand.FasterBranch = TechBranch.Propulsion;
            Add(MaterialsLab, L, "Materials lab", "Structures and reuse research finishes 25% sooner.", 18, 3, 0.08).FasterBranch = TechBranch.Structures;
            Add(SimulationCentre, L, "Simulation centre", "Guidance and operations research finishes 25% sooner.", 18, 3, 0.08).FasterBranch = TechBranch.Guidance;
            Add(PayloadLab, L, "Payload lab", "Satellite and payload research finishes 25% sooner.", 18, 3, 0.08).FasterBranch = TechBranch.Satellites;

            Add(Consoles, M, "Console row", "Three more contracts at a time.", 10, 2, 0.05, 4).ContractSlots = 3;
            Add(LaunchControl, M, "Launch control suite", "Pads are ready again 25% sooner after a launch.", 30, 4, 0.15).PadTurnaround = 0.75;
            Add(FlightDynamics, M, "Flight dynamics team", "Your rockets fail 15% less often.", 22, 3, 0.18).LaunchFailure = 0.85;
            var sales = Add(SalesOffice, M, "Sales office", "Your bids score 5% better, and long-term deals are offered 50% more often.", 15, 2, 0.1);
            sales.BidScore = 1.05;
            sales.DealChance = 1.5;
            var noc = Add(NetworkCentre, M, "Network operations centre",
                "Your network's customers rate it 8% better, and customer support costs 30% less.", 20, 3, 0.12);
            noc.NetworkQuality = 0.08;
            noc.SupportCost = 0.7;
            noc.RequiresTech = Tech.Comms;
            return list;
        }

        /// <summary>
        /// Modules a building of a given size starts with: level 1 is the main building alone, 2 and 3 add the modules a
        /// company of that size would have (starting positions, and games saved before buildings had modules).
        /// </summary>
        public static IReadOnlyList<string> StarterSet(FacilityKind kind, int level)
        {
            var ids = new List<string>();
            if (level < 2) return ids;
            switch (kind)
            {
                case FacilityKind.RocketFactory:
                    ids.Add(TankLine);
                    ids.Add(IntegrationBay);
                    if (level >= 3) ids.AddRange(new[] { EngineShop, IntegrationBay, QualityLab });
                    break;
                case FacilityKind.SatelliteFactory:
                    ids.AddRange(new[] { CleanRoom, CleanRoom, ThermalVacuum });
                    if (level >= 3) ids.AddRange(new[] { CleanRoom, CleanRoom, ProductionLine });
                    break;
                case FacilityKind.ResearchLab:
                    ids.AddRange(new[] { Computing, ProjectWing });
                    if (level >= 3) ids.AddRange(new[] { Computing, TestStand, MaterialsLab });
                    break;
                case FacilityKind.MissionControl:
                    ids.AddRange(new[] { Consoles, LaunchControl });
                    if (level >= 3) ids.AddRange(new[] { Consoles, Consoles, FlightDynamics, SalesOffice });
                    break;
            }
            return ids;
        }
    }

    /// <summary>The combined effect of a rocket factory's modules on the rockets it builds.</summary>
    public readonly struct FactoryEffects
    {
        public FactoryEffects(double tankCost, double engineCost, double production, double tankMass)
        {
            TankCost = tankCost;
            EngineCost = engineCost;
            Production = production;
            TankMass = tankMass;
        }

        public static FactoryEffects None => new FactoryEffects(1, 1, 1, 1);

        public double TankCost { get; }
        public double EngineCost { get; }
        public double Production { get; }
        public double TankMass { get; }

        public static FactoryEffects Of(IEnumerable<string> moduleIds, double strength = 1)
        {
            double tankCost = 1, engineCost = 1, production = 1, tankMass = 1;
            foreach (var spec in moduleIds.Select(ModuleCatalog.Get).Where(m => m != null))
            {
                tankCost *= Scaled(spec.TankCost, strength);
                engineCost *= Scaled(spec.EngineCost, strength);
                production *= Scaled(spec.Production, strength);
                tankMass *= Scaled(spec.TankMass, strength);
            }
            return new FactoryEffects(tankCost, engineCost, production, tankMass);
        }

        /// <summary>A multiplier at partial strength: a 15% saving at half strength saves 7.5%.</summary>
        internal static double Scaled(double multiplier, double strength) => 1 - (1 - multiplier) * strength;
    }

    /// <summary>One building: a launch pad at a site, or one of the buildings at headquarters with its modules.</summary>
    public sealed class Facility
    {
        private readonly List<string> _modules = new List<string>();

        internal Facility(FacilityKind kind, string siteId, int level)
        {
            Kind = kind;
            SiteId = siteId;
            Level = level;
            Condition = 100;
            MaintenanceOn = true;
        }

        public FacilityKind Kind { get; }

        /// <summary>For a pad, the launch site it stands at.</summary>
        public string SiteId { get; }

        public LaunchSite Site => SiteId == null ? null : LaunchSiteCatalog.All.FirstOrDefault(s => s.Id == SiteId);

        /// <summary>True for headquarters buildings, which grow with modules instead of levels.</summary>
        public bool IsModular => Kind != FacilityKind.LaunchPad;

        /// <summary>A pad's level, 0 to 3. For a headquarters building, 1 once its main building stands.</summary>
        public int Level { get; internal set; }

        public bool IsBuilt => Level > 0;

        /// <summary>0 to 100%.</summary>
        public double Condition { get; internal set; }

        public bool MaintenanceOn { get; internal set; }

        /// <summary>The pad level being built (1 for a main building going up), or 0.</summary>
        public int UpgradingTo { get; internal set; }

        /// <summary>The module being added, or null.</summary>
        public ModuleSpec AddingModule { get; internal set; }

        public DateTime UpgradeDoneUtc { get; internal set; }
        public DateTime? LastLaunchUtc { get; internal set; }

        /// <summary>True while something is being built: a level, the main building or a module.</summary>
        public bool IsUpgrading => UpgradingTo > 0 || AddingModule != null;

        /// <summary>Module ids, one entry per copy, in the order they were added.</summary>
        public IReadOnlyList<string> Modules => _modules;

        public int Count(string moduleId) => _modules.Count(m => m == moduleId);

        internal void AddModule(string id) => _modules.Add(id);

        internal void SetModules(IEnumerable<string> ids)
        {
            _modules.Clear();
            _modules.AddRange(ids.Where(id => ModuleCatalog.Get(id)?.Building == Kind));
        }

        public string Name => Kind == FacilityKind.LaunchPad ? $"Launch pad, {Site?.Name ?? SiteId}" : FacilityCatalog.Name(Kind);

        public FacilityStatus Status =>
            Level == 0 ? (IsUpgrading ? FacilityStatus.UnderConstruction : FacilityStatus.NotBuilt)
            : Condition < FacilityCatalog.OutOfServiceBelow ? FacilityStatus.OutOfService
            : Condition < FacilityCatalog.WornBelow ? FacilityStatus.Worn
            : FacilityStatus.Good;

        /// <summary>The level it works at: 0 when not built or out of service. Worn pads keep their level but turn around slower.</summary>
        public int WorkingLevel => Status == FacilityStatus.Good || Status == FacilityStatus.Worn ? Level : 0;

        /// <summary>How hard its modules work: fully, at half strength when worn, not at all when out of service.</summary>
        public double ModuleStrength =>
            Status == FacilityStatus.Good ? 1 : Status == FacilityStatus.Worn ? FacilityCatalog.WornStrength : 0;

        public double UpkeepMillions
        {
            get
            {
                if (Level <= 0 || !MaintenanceOn) return 0;
                double upkeep = FacilityCatalog.UpkeepMillions(Kind, Level);
                foreach (var id in _modules) upkeep += ModuleCatalog.Get(id)?.UpkeepMillions ?? 0;
                return upkeep;
            }
        }

        /// <summary>What it cost to build: every pad level, or the main building and its modules.</summary>
        public double ValueMillions
        {
            get
            {
                if (!IsModular)
                {
                    double sum = 0;
                    for (int l = 1; l <= Math.Min(FacilityCatalog.MaxLevel, Level); l++) sum += FacilityCatalog.BuildCostMillions(Kind, l, Site);
                    return sum;
                }
                if (Level <= 0) return 0;
                return FacilityCatalog.BuildCostMillions(Kind, 1) + _modules.Sum(id => ModuleCatalog.Get(id)?.CostMillions ?? 0);
            }
        }

        /// <summary>Mission control's launch control suite shortens every pad's turnaround.</summary>
        internal double TurnaroundMultiplier { get; set; } = 1;

        /// <summary>Days a pad needs between launches right now.</summary>
        public int TurnaroundDays =>
            (int)Math.Ceiling(FacilityCatalog.PadTurnaroundDays(Level) * TurnaroundMultiplier * (Status == FacilityStatus.Worn ? 2 : 1));

        public DateTime? ReadyUtc => LastLaunchUtc?.AddDays(TurnaroundDays);
    }

    /// <summary>
    /// The company's buildings: launch pads at launch sites, and the factories, lab and mission control at headquarters.
    /// Pads are upgraded in levels; the headquarters buildings grow with modules. Building costs money and takes
    /// months; every building costs upkeep and wears out over time.
    /// </summary>
    public sealed class Facilities
    {
        private readonly CompanyFinances _finances;
        private readonly List<Facility> _all = new List<Facility>();
        private readonly RecurringItem _upkeep;
        private readonly Dictionary<FacilityKind, IReadOnlyList<string>> _startModules = new Dictionary<FacilityKind, IReadOnlyList<string>>();

        public Facilities(CompanyFinances finances)
        {
            _finances = finances ?? throw new ArgumentNullException(nameof(finances));
            foreach (var kind in FacilityCatalog.HeadquartersKinds) _all.Add(new Facility(kind, null, 0));
            _upkeep = new RecurringItem("Facility upkeep", LedgerCategory.StaffAndFacilities, 0);
            _finances.AddRecurring(_upkeep);
            _finances.MonthClosed += OnMonthClosed;
        }

        public IReadOnlyList<Facility> All => _all;
        public IEnumerable<Facility> Pads => _all.Where(f => f.Kind == FacilityKind.LaunchPad);
        public IEnumerable<Facility> Headquarters => _all.Where(f => f.Kind != FacilityKind.LaunchPad);

        /// <summary>Research the company knows, for modules that need it. Set by the company.</summary>
        public Func<string, bool> Knows { get; set; }

        /// <summary>Goes up whenever anything changes.</summary>
        public int Version { get; private set; }

        public double MonthlyUpkeepMillions => _all.Sum(f => f.UpkeepMillions);

        /// <summary>Share of the upkeep actually paid (a good operations chief runs the sites for less); 1 normally.</summary>
        public double UpkeepMultiplier
        {
            get => _upkeepMultiplier;
            set
            {
                if (Math.Abs(_upkeepMultiplier - value) < 1e-9) return;
                _upkeepMultiplier = value;
                Changed();
            }
        }

        private double _upkeepMultiplier = 1;

        /// <summary>Something finished: a pad level or main building (module null), or a module.</summary>
        public event Action<Facility, ModuleSpec> Completed;

        /// <summary>A building's condition crossed into worn or out of service.</summary>
        public event Action<Facility> Deteriorated;

        public Facility Get(FacilityKind kind) => _all.First(f => f.Kind == kind && f.SiteId == null);

        public Facility PadAt(string siteId) => _all.FirstOrDefault(f => f.Kind == FacilityKind.LaunchPad && f.SiteId == siteId);

        public int WorkingLevel(FacilityKind kind) => Get(kind).WorkingLevel;

        /// <summary>True when the building stands and isn't out of service.</summary>
        public bool Works(FacilityKind kind) => Get(kind).WorkingLevel > 0;

        // ----- What the buildings do ---------------------------------------------------------------------

        private IEnumerable<(ModuleSpec spec, double strength)> Working(FacilityKind kind)
        {
            var f = Get(kind);
            double strength = f.ModuleStrength;
            if (strength <= 0) yield break;
            foreach (var id in f.Modules)
            {
                var spec = ModuleCatalog.Get(id);
                if (spec != null) yield return (spec, strength);
            }
        }

        private double Product(FacilityKind kind, Func<ModuleSpec, double> pick)
        {
            double m = 1;
            foreach (var (spec, strength) in Working(kind)) m *= FactoryEffects.Scaled(pick(spec), strength);
            return m;
        }

        /// <summary>Whole copies only: a worn building's extra slots are halved, rounding down.</summary>
        private int Slots(FacilityKind kind, Func<ModuleSpec, int> pick)
        {
            int full = 0;
            foreach (var (spec, _) in Working(kind)) full += pick(spec);
            return (int)Math.Floor(full * Get(kind).ModuleStrength);
        }

        /// <summary>The rocket factory's savings on the rockets it builds, as it works now.</summary>
        public FactoryEffects Factory
        {
            get
            {
                var f = Get(FacilityKind.RocketFactory);
                return f.ModuleStrength <= 0 ? FactoryEffects.None : FactoryEffects.Of(f.Modules, f.ModuleStrength);
            }
        }

        /// <summary>The factory as the company started with it (real companies' rockets are priced for it).</summary>
        public FactoryEffects StartFactory =>
            _startModules.TryGetValue(FacilityKind.RocketFactory, out var ids) ? FactoryEffects.Of(ids) : FactoryEffects.None;

        /// <summary>Quality lab and flight dynamics: the chance of a launch failure is multiplied by this.</summary>
        public double LaunchFailureMultiplier =>
            Product(FacilityKind.RocketFactory, m => m.LaunchFailure) * Product(FacilityKind.MissionControl, m => m.LaunchFailure);

        public double SatelliteCostMultiplier => Product(FacilityKind.SatelliteFactory, m => m.SatelliteCost);

        /// <summary>Each working satellite factory module that makes satellites cheaper, and by what factor (worn buildings help less).</summary>
        public IEnumerable<(string Name, double Factor)> SatelliteCostModules() =>
            Working(FacilityKind.SatelliteFactory).Where(w => w.spec.SatelliteCost != 1)
                .Select(w => (w.spec.Name, FactoryEffects.Scaled(w.spec.SatelliteCost, w.strength)));

        /// <summary>
        /// Production lines in the satellite factory: satellites built at once, the company's own and clients' together; 0 without
        /// a working factory.
        /// </summary>
        public int SatelliteBuildSlots => Works(FacilityKind.SatelliteFactory) ? 1 + Slots(FacilityKind.SatelliteFactory, m => m.BuildSlots) : 0;

        /// <summary>Repeat satellites of an order take this share of the first one's build time (less with a series production line).</summary>
        public double SeriesBuildShare => 0.5 * Product(FacilityKind.SatelliteFactory, m => m.SeriesBuild);

        public double CommsIncomeMultiplier => Product(FacilityKind.SatelliteFactory, m => m.CommsIncome);

        /// <summary>Science from the team: 75% without a working lab, more with computing.</summary>
        public double ScienceMultiplier
        {
            get
            {
                if (!Works(FacilityKind.ResearchLab)) return 0.75;
                double extra = 0;
                foreach (var (spec, strength) in Working(FacilityKind.ResearchLab)) extra += spec.ExtraScience * strength;
                return 1 + extra;
            }
        }

        /// <summary>Research projects the team can run at once.</summary>
        public int ResearchSlots => 1 + Slots(FacilityKind.ResearchLab, m => m.ResearchSlots);

        /// <summary>Share of the usual time a field's research takes (test labs make it shorter).</summary>
        public double ResearchTimeMultiplier(TechBranch branch)
        {
            double m = 1;
            foreach (var (spec, strength) in Working(FacilityKind.ResearchLab))
            {
                if (spec.Speeds(branch)) m *= FactoryEffects.Scaled(ModuleCatalog.FasterBranchTime, strength);
            }
            return m;
        }

        /// <summary>Contracts (won or bid on) mission control can handle at once.</summary>
        public int ContractSlots => Works(FacilityKind.MissionControl) ? 3 + Slots(FacilityKind.MissionControl, m => m.ContractSlots) : 1;

        /// <summary>How much better customers rate the company's network (a network operations centre).</summary>
        public double NetworkQualityBonus
        {
            get
            {
                double bonus = 0;
                foreach (var (spec, strength) in Working(FacilityKind.MissionControl)) bonus += spec.NetworkQuality * strength;
                return bonus;
            }
        }

        /// <summary>Share of the network's customer support costs left after a network operations centre's savings.</summary>
        public double NetworkSupportMultiplier => Product(FacilityKind.MissionControl, m => m.SupportCost);

        public double PadTurnaroundMultiplier => Product(FacilityKind.MissionControl, m => m.PadTurnaround);

        public double DealChanceMultiplier => 1 / Product(FacilityKind.MissionControl, m => 1 / m.DealChance);

        public double BidScoreMultiplier => 1 / Product(FacilityKind.MissionControl, m => 1 / m.BidScore);

        /// <summary>One line on what a building does right now.</summary>
        public string Effect(Facility f)
        {
            if (!f.IsModular) return FacilityCatalog.PadEffect(f.WorkingLevel);
            if (f.WorkingLevel <= 0)
            {
                return f.IsBuilt ? "Out of service: does nothing until it's repaired." : FacilityCatalog.MainEffect(f.Kind, false);
            }
            switch (f.Kind)
            {
                case FacilityKind.RocketFactory:
                    var fx = Factory;
                    double cost = fx.Production;
                    double failure = LaunchFailureMultiplier;
                    var parts = new List<string>();
                    if (fx.TankCost < 1) parts.Add($"tanks {Saving(fx.TankCost)} cheaper");
                    if (fx.EngineCost < 1) parts.Add($"engines {Saving(fx.EngineCost)} cheaper");
                    if (cost < 1) parts.Add($"assembly {Saving(cost)} cheaper");
                    if (fx.TankMass < 1) parts.Add($"tanks {Saving(fx.TankMass)} lighter");
                    if (failure < 1) parts.Add($"{Saving(failure)} fewer failures");
                    return parts.Count == 0 ? "Builds rockets at standard cost." : Capital(string.Join(", ", parts)) + ".";
                case FacilityKind.SatelliteFactory:
                    double s = SatelliteCostMultiplier;
                    int slots = SatelliteBuildSlots;
                    string comms = CommsIncomeMultiplier > 1 ? $"; comms satellites earn {Saving(1 / CommsIncomeMultiplier)} more" : "";
                    return $"{slots} production line{(slots == 1 ? "" : "s")}" + (s < 1 ? $"; satellites {Saving(s)} cheaper" : "") +
                           (SeriesBuildShare < 0.5 ? $"; repeat satellites built {Saving(SeriesBuildShare / 0.5)} faster" : "") + $"{comms}.";
                case FacilityKind.ResearchLab:
                    int projects = ResearchSlots;
                    var faster = Enum.GetValues(typeof(TechBranch)).Cast<TechBranch>().Where(b => ResearchTimeMultiplier(b) < 1)
                        .Select(TechTree.BranchName).ToList();
                    return $"Science at {ScienceMultiplier * 100:0}%; {projects} project{(projects == 1 ? "" : "s")} at a time" +
                           (faster.Count > 0 ? "; faster " + string.Join(", ", faster).ToLowerInvariant() : "") + ".";
                default:
                    var extras = new List<string> { $"{ContractSlots} contracts at a time" };
                    if (PadTurnaroundMultiplier < 1) extras.Add($"pads ready {Saving(PadTurnaroundMultiplier)} sooner");
                    if (BidScoreMultiplier > 1) extras.Add("better bids");
                    return string.Join("; ", extras) + ".";
            }
        }

        private static string Saving(double multiplier) => $"{(1 - multiplier) * 100:0}%";

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        // ----- Starting position -----------------------------------------------------------------------

        /// <summary>
        /// Sets a building up without paying (starting positions). A pad gets the level; a headquarters building is
        /// built (level 1 or more) with the modules a company of that size would have, or torn down (0).
        /// </summary>
        public void SetLevel(FacilityKind kind, int level)
        {
            var f = Get(kind);
            level = Math.Max(0, Math.Min(FacilityCatalog.MaxLevel, level));
            f.Level = level > 0 ? 1 : 0;
            f.SetModules(level > 0 ? ModuleCatalog.StarterSet(kind, level) : Enumerable.Empty<string>());
            Changed();
        }

        /// <summary>Adds a pad without paying (starting positions).</summary>
        public Facility AddPad(string siteId, int level)
        {
            var pad = PadAt(siteId);
            if (pad == null)
            {
                pad = new Facility(FacilityKind.LaunchPad, siteId, 0);
                _all.Add(pad);
            }
            pad.Level = Math.Max(0, Math.Min(FacilityCatalog.MaxLevel, level));
            Changed();
            return pad;
        }

        /// <summary>
        /// Takes over a pad another company owned: a new pad at the site, or the player's own one raised to its level.
        /// True if the player gained anything.
        /// </summary>
        public bool TakeOverPad(string siteId, int level)
        {
            level = Math.Max(0, Math.Min(FacilityCatalog.MaxLevel, level));
            var pad = PadAt(siteId);
            if (pad != null && pad.Level >= level) return false;
            if (pad == null)
            {
                pad = new Facility(FacilityKind.LaunchPad, siteId, 0);
                _all.Add(pad);
            }
            pad.Level = level;
            if (pad.UpgradingTo <= level) pad.UpgradingTo = 0;
            Changed();
            return true;
        }

        /// <summary>
        /// Takes over another company's headquarters building: the main building if the player has none (a paid one still
        /// going up is finished at once), and its modules, up to each module's limit. Returns the modules added.
        /// </summary>
        public int TakeOver(FacilityKind kind, IEnumerable<string> modules)
        {
            if (kind == FacilityKind.LaunchPad) return 0;
            var f = Get(kind);
            if (!f.IsBuilt)
            {
                f.Level = 1;
                f.UpgradingTo = 0;
                f.Condition = 100;
            }
            int added = 0;
            foreach (var id in modules ?? Enumerable.Empty<string>())
            {
                var spec = ModuleCatalog.Get(id);
                if (spec == null || spec.Building != kind) continue;
                int building = f.AddingModule == spec ? 1 : 0;
                if (f.Count(id) + building >= spec.MaxCount) continue;
                f.AddModule(id);
                added++;
            }
            Changed();
            return added;
        }

        /// <summary>Remembers what the company started with.</summary>
        public void MarkStart()
        {
            foreach (var kind in FacilityCatalog.HeadquartersKinds) _startModules[kind] = Get(kind).Modules.ToList();
        }

        // ----- Building --------------------------------------------------------------------------------

        /// <summary>Next pad level, or the main building at headquarters.</summary>
        public double UpgradeCostMillions(Facility f) => FacilityCatalog.BuildCostMillions(f.Kind, f.Level + 1, f.Site);

        public int UpgradeMonths(Facility f) => FacilityCatalog.BuildMonths(f.Kind, f.Level + 1);

        public string UpgradeProblem(Facility f)
        {
            if (f.IsUpgrading) return Busy(f);
            if (f.IsModular && f.IsBuilt) return "Already built. Add modules to it.";
            if (f.Level >= FacilityCatalog.MaxLevel) return "Fully upgraded.";
            if (_finances.Cash < UpgradeCostMillions(f)) return "Not enough cash.";
            return null;
        }

        private static string Busy(Facility f) =>
            f.AddingModule != null ? $"Already adding the {f.AddingModule.Name.ToLowerInvariant()}." :
            f.IsModular ? "Already being built." : $"Already building level {f.UpgradingTo}.";

        /// <summary>
        /// Pays for the next pad level, or the main building at headquarters, and starts building it. A pad keeps
        /// working meanwhile.
        /// </summary>
        public void StartUpgrade(Facility f, DateTime nowUtc)
        {
            string problem = UpgradeProblem(f);
            if (problem != null) throw new InvalidOperationException(problem);
            int level = f.Level + 1;
            string what = f.IsModular ? $"{f.Name}: {FacilityCatalog.MainBuildingName(f.Kind).ToLowerInvariant()}" : $"{f.Name}, level {level}";
            _finances.BuyAsset(what, f.Kind == FacilityKind.LaunchPad ? AssetKind.LaunchInfrastructure : AssetKind.Facility,
                UpgradeCostMillions(f), FacilityCatalog.AssetLifeYears);
            f.UpgradingTo = level;
            f.UpgradeDoneUtc = nowUtc.AddMonths(FacilityCatalog.BuildMonths(f.Kind, level));
            Changed();
        }

        /// <summary>Why a module can't be added to a building now, or null if it can.</summary>
        public string ModuleProblem(Facility f, ModuleSpec spec)
        {
            if (spec == null || spec.Building != f.Kind) return "That module doesn't belong in this building.";
            if (!f.IsBuilt) return $"Build the {FacilityCatalog.MainBuildingName(f.Kind).ToLowerInvariant()} first.";
            if (f.IsUpgrading) return Busy(f);
            if (f.Count(spec.Id) >= spec.MaxCount) return spec.MaxCount == 1 ? "Already built." : $"At most {spec.MaxCount}.";
            if (spec.RequiresModule != null && f.Count(spec.RequiresModule) < spec.RequiresCount)
            {
                var needed = ModuleCatalog.Get(spec.RequiresModule);
                return spec.RequiresCount == 1 ? $"Needs a {needed.Name.ToLowerInvariant()} first." : $"Needs {spec.RequiresCount} {needed.Name.ToLowerInvariant()}s first.";
            }
            if (spec.RequiresTech != null && Knows != null && !Knows(spec.RequiresTech))
            {
                return $"Research {TechTree.Get(spec.RequiresTech).Name} first.";
            }
            if (_finances.Cash < spec.CostMillions) return "Not enough cash.";
            return null;
        }

        /// <summary>Pays for a module and starts adding it. The building keeps working meanwhile.</summary>
        public void StartModule(Facility f, ModuleSpec spec, DateTime nowUtc)
        {
            string problem = ModuleProblem(f, spec);
            if (problem != null) throw new InvalidOperationException(problem);
            _finances.BuyAsset($"{f.Name}: {spec.Name.ToLowerInvariant()}", AssetKind.Facility, spec.CostMillions, FacilityCatalog.AssetLifeYears);
            f.AddingModule = spec;
            f.UpgradeDoneUtc = nowUtc.AddMonths(spec.Months);
            Changed();
        }

        public double NewPadCostMillions(LaunchSite site) => FacilityCatalog.BuildCostMillions(FacilityKind.LaunchPad, 1, site);

        public string NewPadProblem(LaunchSite site)
        {
            if (site == null) return "Pick a launch site.";
            if (PadAt(site.Id) != null) return $"You already have a pad at {site.Name}.";
            if (_finances.Cash < NewPadCostMillions(site)) return "Not enough cash.";
            return null;
        }

        /// <summary>Leases land at a site and starts building a level 1 pad.</summary>
        public Facility StartPad(LaunchSite site, DateTime nowUtc)
        {
            string problem = NewPadProblem(site);
            if (problem != null) throw new InvalidOperationException(problem);
            var pad = new Facility(FacilityKind.LaunchPad, site.Id, 0);
            _all.Add(pad);
            StartUpgrade(pad, nowUtc);
            return pad;
        }

        public double RepairCostMillions(Facility f) =>
            f.Level <= 0 ? 0 : Math.Round((100 - f.Condition) / 100 * FacilityCatalog.RepairShare * f.ValueMillions, 2);

        public string RepairProblem(Facility f)
        {
            if (f.Level <= 0) return "Nothing to repair.";
            if (f.Condition >= 99.5) return "In good repair.";
            if (_finances.Cash < RepairCostMillions(f)) return "Not enough cash.";
            return null;
        }

        /// <summary>Brings a building back to 100%.</summary>
        public void Repair(Facility f)
        {
            string problem = RepairProblem(f);
            if (problem != null) throw new InvalidOperationException(problem);
            _finances.Spend(LedgerCategory.StaffAndFacilities, RepairCostMillions(f), $"Repairs: {f.Name}");
            f.Condition = 100;
            Changed();
        }

        /// <summary>Without a maintenance crew a building costs no upkeep but wears out more than three times as fast.</summary>
        public void SetMaintenance(Facility f, bool on)
        {
            if (f.MaintenanceOn == on) return;
            f.MaintenanceOn = on;
            Changed();
        }

        // ----- Launch pads -------------------------------------------------------------------------

        /// <summary>Why the company's own rocket can't fly from this site now, or null if it can.</summary>
        public string PadProblem(LaunchSite site, double liftoffKg, DateTime nowUtc)
        {
            var pad = PadAt(site.Id);
            if (pad == null || pad.Level == 0 && !pad.IsUpgrading) return $"You have no launch pad at {site.Name}. Build one in Facilities.";
            if (pad.Level == 0) return $"Your pad at {site.Name} is being built; it's ready on {pad.UpgradeDoneUtc:d MMM yyyy}.";
            if (pad.Status == FacilityStatus.OutOfService)
                return $"Your pad at {site.Name} is out of service ({pad.Condition:0}%). Repair it in Facilities.";
            double maxTonnes = FacilityCatalog.PadMaxLiftoffTonnes(pad.WorkingLevel);
            if (liftoffKg / 1000 > maxTonnes)
                return $"Your pad at {site.Name} takes rockets up to {maxTonnes:N0} t; this one weighs {liftoffKg / 1000:N0} t at liftoff. Upgrade the pad.";
            if (pad.ReadyUtc is DateTime ready && ready > nowUtc)
                return $"The pad at {site.Name} is being readied after the last launch; it's free again on {ready:d MMM yyyy}.";
            return null;
        }

        /// <summary>Heaviest rocket the company can fly from a site, ignoring turnaround; 0 without a working pad.</summary>
        public double PadCapacityTonnes(LaunchSite site)
        {
            var pad = PadAt(site.Id);
            return pad == null ? 0 : FacilityCatalog.PadMaxLiftoffTonnes(pad.WorkingLevel);
        }

        /// <summary>Sites where the company has a working pad.</summary>
        public IEnumerable<LaunchSite> PadSites() =>
            Pads.Where(p => p.WorkingLevel > 0).Select(p => p.Site).Where(s => s != null);

        /// <summary>A launch wears the pad and starts its turnaround; a failed one wears it more.</summary>
        public void UsePad(LaunchSite site, DateTime nowUtc, bool failed = false)
        {
            var pad = PadAt(site.Id);
            if (pad == null) return;
            var before = pad.Status;
            pad.LastLaunchUtc = nowUtc;
            pad.Condition = Math.Max(0, pad.Condition - (failed ? FacilityCatalog.PadWearPerFailure : FacilityCatalog.PadWearPerLaunch));
            if (pad.Status != before && pad.Status != FacilityStatus.Good) Deteriorated?.Invoke(pad);
            Changed();
        }

        // ----- Time ----------------------------------------------------------------------------------

        /// <summary>Finishes building work that's due.</summary>
        public void Advance(DateTime nowUtc)
        {
            while (true)
            {
                Facility next = null;
                foreach (var f in _all)
                {
                    if (f.IsUpgrading && f.UpgradeDoneUtc <= nowUtc && (next == null || f.UpgradeDoneUtc < next.UpgradeDoneUtc)) next = f;
                }
                if (next == null) return;
                var module = next.AddingModule;
                if (module != null)
                {
                    next.AddModule(module.Id);
                    next.AddingModule = null;
                }
                else
                {
                    next.Level = next.UpgradingTo;
                    next.UpgradingTo = 0;
                    next.Condition = 100;
                }
                Changed();
                Completed?.Invoke(next, module);
            }
        }

        private void OnMonthClosed(DateTime monthStart)
        {
            foreach (var f in _all)
            {
                if (f.Level <= 0) continue;
                var before = f.Status;
                f.Condition = Math.Max(0, f.Condition - (f.MaintenanceOn ? FacilityCatalog.MonthlyWear : FacilityCatalog.MonthlyWearUnmaintained));
                if (f.Status != before) Deteriorated?.Invoke(f);
            }
            Changed();
        }

        private void Changed()
        {
            Version++;
            double turnaround = PadTurnaroundMultiplier;
            foreach (var pad in Pads) pad.TurnaroundMultiplier = turnaround;
            _finances.SetRecurringAmount(_upkeep, MonthlyUpkeepMillions * UpkeepMultiplier);
        }

        // ----- Saving ----------------------------------------------------------------------------------

        /// <summary>
        /// Puts a building back as it was saved. A headquarters building saved with a level above 1 (before buildings had
        /// modules) gets the modules a building of that size starts with, unless its modules are given.
        /// </summary>
        public Facility Restore(FacilityKind kind, string siteId, int level, double condition, bool maintenanceOn, int upgradingTo,
            DateTime upgradeDoneUtc, DateTime? lastLaunchUtc, IEnumerable<string> modules = null, string addingModule = null)
        {
            var f = kind == FacilityKind.LaunchPad ? PadAt(siteId) : Get(kind);
            if (f == null)
            {
                f = new Facility(kind, siteId, 0);
                _all.Add(f);
            }
            if (f.IsModular)
            {
                // An old save's paid-for upgrade to level 2 or 3 is finished on the spot; building the main hall carries on.
                int size = level > 0 && upgradingTo > level ? upgradingTo : level;
                f.SetModules(modules ?? (size > 0 ? ModuleCatalog.StarterSet(kind, size) : Enumerable.Empty<string>()));
                f.Level = level > 0 ? 1 : 0;
                f.UpgradingTo = f.Level == 0 && upgradingTo > 0 ? 1 : 0;
                var adding = ModuleCatalog.Get(addingModule);
                f.AddingModule = f.IsBuilt && adding?.Building == kind ? adding : null;
            }
            else
            {
                f.Level = level;
                f.UpgradingTo = upgradingTo;
            }
            f.Condition = condition;
            f.MaintenanceOn = maintenanceOn;
            f.UpgradeDoneUtc = upgradeDoneUtc;
            f.LastLaunchUtc = lastLaunchUtc;
            Changed();
            return f;
        }

        /// <summary>What each headquarters building started with, for saving.</summary>
        public IReadOnlyDictionary<FacilityKind, IReadOnlyList<string>> StartModules => _startModules;

        public void RestoreStart(FacilityKind kind, IEnumerable<string> modules) => _startModules[kind] = modules.ToList();
    }
}
