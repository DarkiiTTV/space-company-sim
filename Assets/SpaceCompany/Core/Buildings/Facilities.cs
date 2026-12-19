using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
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
        /// <summary>Below 60%: works one level lower (a worn pad takes twice as long between launches).</summary>
        Worn,
        /// <summary>Below 30%: does nothing until repaired.</summary>
        OutOfService,
    }

    /// <summary>What each building costs, how long it takes to build, its upkeep and what it does at each level.</summary>
    public static class FacilityCatalog
    {
        public const int MaxLevel = 3;
        public const double WornBelow = 60;
        public const double OutOfServiceBelow = 30;

        /// <summary>Condition lost each month with a maintenance crew, and without one.</summary>
        public const double MonthlyWear = 1.5;
        public const double MonthlyWearUnmaintained = 5;

        /// <summary>Condition a pad loses with each launch.</summary>
        public const double PadWearPerLaunch = 3;

        /// <summary>A repair from 0% costs this share of what the building cost to build.</summary>
        public const double RepairShare = 0.35;

        public const double AssetLifeYears = 25;

        public static readonly FacilityKind[] HeadquartersKinds =
            { FacilityKind.RocketFactory, FacilityKind.SatelliteFactory, FacilityKind.ResearchLab, FacilityKind.MissionControl };

        // Per kind (in enum order), per level 0..3.
        private static readonly double[][] Costs =
        {
            new double[] { 0, 8, 48, 175 },
            new double[] { 0, 20, 65, 190 },
            new double[] { 0, 16, 52, 145 },
            new double[] { 0, 7, 30, 90 },
            new double[] { 0, 8, 26, 78 },
        };

        private static readonly int[][] Months =
        {
            new[] { 0, 4, 8, 14 },
            new[] { 0, 6, 9, 14 },
            new[] { 0, 5, 8, 12 },
            new[] { 0, 3, 6, 10 },
            new[] { 0, 3, 6, 9 },
        };

        private static readonly double[][] Upkeep =
        {
            new[] { 0, 0.12, 0.35, 0.9 },
            new[] { 0, 0.25, 0.6, 1.4 },
            new[] { 0, 0.2, 0.5, 1.1 },
            new[] { 0, 0.1, 0.3, 0.7 },
            new[] { 0, 0.1, 0.3, 0.7 },
        };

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

        public static string Purpose(FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.LaunchPad: return "Your own rockets need a pad at the site they fly from. Bigger pads take heavier rockets and are ready again sooner.";
                case FacilityKind.RocketFactory: return "Builds your own rockets. Bigger factories build them for less.";
                case FacilityKind.SatelliteFactory: return "Builds satellites in house, for yourself and for clients. Bigger factories build cheaper and work on more at once.";
                case FacilityKind.ResearchLab: return "Where your research team works. A bigger lab turns out more science each month.";
                default: return "Runs your missions and client work. A bigger control room handles more contracts at once.";
            }
        }

        private static int Clamp(int level) => Math.Max(0, Math.Min(MaxLevel, level));

        /// <summary>Price of building a level. A new pad also pays for land and permits at its site.</summary>
        public static double BuildCostMillions(FacilityKind kind, int level, LaunchSite site = null)
        {
            double cost = Costs[(int)kind][Clamp(level)];
            if (kind == FacilityKind.LaunchPad && level == 1 && site != null) cost += 0.1 * site.LandCostMillions;
            return cost;
        }

        public static int BuildMonths(FacilityKind kind, int level) => Months[(int)kind][Clamp(level)];

        public static double UpkeepMillions(FacilityKind kind, int level) => Upkeep[(int)kind][Clamp(level)];

        /// <summary>What all its levels cost to build.</summary>
        public static double ValueMillions(FacilityKind kind, int level, LaunchSite site = null)
        {
            double sum = 0;
            for (int l = 1; l <= Clamp(level); l++) sum += BuildCostMillions(kind, l, site);
            return sum;
        }

        // ----- Effects, by working level --------------------------------------------------------------

        public static double PadMaxLiftoffTonnes(int level) =>
            level <= 0 ? 0 : level == 1 ? 120 : level == 2 ? 900 : double.PositiveInfinity;

        public static int PadTurnaroundDays(int level) => level <= 1 ? 21 : level == 2 ? 12 : 6;

        public static double RocketCostMultiplier(int level) => level >= 3 ? 0.8 : level == 2 ? 0.9 : 1;

        public static double SatelliteCostMultiplier(int level) => level >= 3 ? 0.78 : level == 2 ? 0.88 : 1;

        /// <summary>Client satellites the factory can build at the same time.</summary>
        public static int SatelliteBuildSlots(int level) => level <= 0 ? 0 : level == 1 ? 1 : level == 2 ? 3 : 6;

        public static double ScienceMultiplier(int level) => level <= 0 ? 0.75 : level == 1 ? 1 : level == 2 ? 1.4 : 1.8;

        /// <summary>Contracts (won or bid on) mission control can handle at once.</summary>
        public static int ContractSlots(int level) => level <= 0 ? 1 : level == 1 ? 2 : level == 2 ? 5 : 10;

        /// <summary>One line on what the building does at a level.</summary>
        public static string Effect(FacilityKind kind, int level)
        {
            if (level <= 0)
            {
                switch (kind)
                {
                    case FacilityKind.LaunchPad: return "No launches from here.";
                    case FacilityKind.RocketFactory: return "Can't build rockets.";
                    case FacilityKind.SatelliteFactory: return "Satellites bought in at list price; no client builds.";
                    case FacilityKind.ResearchLab: return "Science at 75% (the team works from offices).";
                    default: return "1 contract at a time.";
                }
            }
            switch (kind)
            {
                case FacilityKind.LaunchPad:
                    double t = PadMaxLiftoffTonnes(level);
                    return (double.IsInfinity(t) ? "Rockets of any size" : $"Rockets up to {t:N0} t at liftoff") +
                           $", ready again {PadTurnaroundDays(level)} days after a launch.";
                case FacilityKind.RocketFactory:
                    double r = RocketCostMultiplier(level);
                    return r < 1 ? $"Rockets cost {(1 - r) * 100:0}% less to build." : "Builds rockets at standard cost.";
                case FacilityKind.SatelliteFactory:
                    double s = SatelliteCostMultiplier(level);
                    int slots = SatelliteBuildSlots(level);
                    return (s < 1 ? $"Satellites cost {(1 - s) * 100:0}% less" : "Builds satellites at list price") +
                           $"; {slots} client build{(slots == 1 ? "" : "s")} at a time.";
                case FacilityKind.ResearchLab:
                    return $"Science at {ScienceMultiplier(level) * 100:0}%.";
                default:
                    return $"{ContractSlots(level)} contracts at a time.";
            }
        }
    }

    /// <summary>One building: a launch pad at a site, or one of the buildings at headquarters.</summary>
    public sealed class Facility
    {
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

        public int Level { get; internal set; }

        /// <summary>0 to 100%.</summary>
        public double Condition { get; internal set; }

        public bool MaintenanceOn { get; internal set; }

        /// <summary>The level being built, or 0.</summary>
        public int UpgradingTo { get; internal set; }

        public DateTime UpgradeDoneUtc { get; internal set; }
        public DateTime? LastLaunchUtc { get; internal set; }

        public bool IsUpgrading => UpgradingTo > 0;

        public string Name => Kind == FacilityKind.LaunchPad ? $"Launch pad, {Site?.Name ?? SiteId}" : FacilityCatalog.Name(Kind);

        public FacilityStatus Status =>
            Level == 0 ? (IsUpgrading ? FacilityStatus.UnderConstruction : FacilityStatus.NotBuilt)
            : Condition < FacilityCatalog.OutOfServiceBelow ? FacilityStatus.OutOfService
            : Condition < FacilityCatalog.WornBelow ? FacilityStatus.Worn
            : FacilityStatus.Good;

        /// <summary>The level it works at: one lower when worn (pads instead turn around slower), nothing when out of service.</summary>
        public int WorkingLevel
        {
            get
            {
                switch (Status)
                {
                    case FacilityStatus.Good: return Level;
                    case FacilityStatus.Worn: return Kind == FacilityKind.LaunchPad ? Level : Math.Max(1, Level - 1);
                    default: return 0;
                }
            }
        }

        public double UpkeepMillions => Level > 0 && MaintenanceOn ? FacilityCatalog.UpkeepMillions(Kind, Level) : 0;

        public double ValueMillions => FacilityCatalog.ValueMillions(Kind, Level, Site);

        /// <summary>Days a pad needs between launches right now.</summary>
        public int TurnaroundDays => FacilityCatalog.PadTurnaroundDays(Level) * (Status == FacilityStatus.Worn ? 2 : 1);

        public DateTime? ReadyUtc => LastLaunchUtc?.AddDays(TurnaroundDays);
    }

    /// <summary>
    /// The company's buildings: launch pads at launch sites, and the factories, lab and mission control at headquarters.
    /// Building and upgrading cost money and take months; every building costs upkeep and wears out over time.
    /// </summary>
    public sealed class Facilities
    {
        private readonly CompanyFinances _finances;
        private readonly List<Facility> _all = new List<Facility>();
        private readonly RecurringItem _upkeep;
        private readonly Dictionary<FacilityKind, int> _startLevels = new Dictionary<FacilityKind, int>();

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

        /// <summary>Goes up whenever anything changes.</summary>
        public int Version { get; private set; }

        public double MonthlyUpkeepMillions => _all.Sum(f => f.UpkeepMillions);

        /// <summary>A building finished (built or upgraded).</summary>
        public event Action<Facility> Completed;

        /// <summary>A building's condition crossed into worn or out of service.</summary>
        public event Action<Facility> Deteriorated;

        public Facility Get(FacilityKind kind) => _all.First(f => f.Kind == kind && f.SiteId == null);

        public Facility PadAt(string siteId) => _all.FirstOrDefault(f => f.Kind == FacilityKind.LaunchPad && f.SiteId == siteId);

        public int WorkingLevel(FacilityKind kind) => Get(kind).WorkingLevel;

        /// <summary>The level a building had when the game started (real companies' rockets are priced for it).</summary>
        public int StartLevel(FacilityKind kind) => _startLevels.TryGetValue(kind, out int l) ? l : 0;

        // ----- Starting position -----------------------------------------------------------------------

        /// <summary>Sets a building's level without paying (starting positions).</summary>
        public void SetLevel(FacilityKind kind, int level)
        {
            Get(kind).Level = Math.Max(0, Math.Min(FacilityCatalog.MaxLevel, level));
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

        /// <summary>Remembers the starting levels.</summary>
        public void MarkStart()
        {
            foreach (var kind in FacilityCatalog.HeadquartersKinds) _startLevels[kind] = Get(kind).Level;
        }

        // ----- Building --------------------------------------------------------------------------------

        public double UpgradeCostMillions(Facility f) => FacilityCatalog.BuildCostMillions(f.Kind, f.Level + 1, f.Site);

        public string UpgradeProblem(Facility f)
        {
            if (f.IsUpgrading) return $"Already building level {f.UpgradingTo}.";
            if (f.Level >= FacilityCatalog.MaxLevel) return "Fully upgraded.";
            if (_finances.Cash < UpgradeCostMillions(f)) return "Not enough cash.";
            return null;
        }

        /// <summary>Pays for the next level and starts building it. The building keeps working meanwhile.</summary>
        public void StartUpgrade(Facility f, DateTime nowUtc)
        {
            string problem = UpgradeProblem(f);
            if (problem != null) throw new InvalidOperationException(problem);
            int level = f.Level + 1;
            _finances.BuyAsset($"{f.Name}, level {level}", f.Kind == FacilityKind.LaunchPad ? AssetKind.LaunchInfrastructure : AssetKind.Facility,
                UpgradeCostMillions(f), FacilityCatalog.AssetLifeYears);
            f.UpgradingTo = level;
            f.UpgradeDoneUtc = nowUtc.AddMonths(FacilityCatalog.BuildMonths(f.Kind, level));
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

        /// <summary>A launch wears the pad and starts its turnaround.</summary>
        public void UsePad(LaunchSite site, DateTime nowUtc)
        {
            var pad = PadAt(site.Id);
            if (pad == null) return;
            var before = pad.Status;
            pad.LastLaunchUtc = nowUtc;
            pad.Condition = Math.Max(0, pad.Condition - FacilityCatalog.PadWearPerLaunch);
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
                next.Level = next.UpgradingTo;
                next.UpgradingTo = 0;
                next.Condition = 100;
                Changed();
                Completed?.Invoke(next);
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
            _finances.SetRecurringAmount(_upkeep, MonthlyUpkeepMillions);
        }

        // ----- Saving ----------------------------------------------------------------------------------

        /// <summary>Puts a building back as it was saved.</summary>
        public Facility Restore(FacilityKind kind, string siteId, int level, double condition, bool maintenanceOn, int upgradingTo,
            DateTime upgradeDoneUtc, DateTime? lastLaunchUtc)
        {
            var f = kind == FacilityKind.LaunchPad ? PadAt(siteId) : Get(kind);
            if (f == null)
            {
                f = new Facility(kind, siteId, 0);
                _all.Add(f);
            }
            f.Level = level;
            f.Condition = condition;
            f.MaintenanceOn = maintenanceOn;
            f.UpgradingTo = upgradingTo;
            f.UpgradeDoneUtc = upgradeDoneUtc;
            f.LastLaunchUtc = lastLaunchUtc;
            Changed();
            return f;
        }

        public IReadOnlyDictionary<FacilityKind, int> StartLevels => _startLevels;

        public void RestoreStartLevel(FacilityKind kind, int level) => _startLevels[kind] = level;
    }
}
