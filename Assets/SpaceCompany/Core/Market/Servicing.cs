using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>The kinds of servicer spacecraft a company can build.</summary>
    public enum ServicerType
    {
        /// <summary>Grabs dead satellites and rocket stages and drags them down to burn up.</summary>
        DebrisRemover,
        /// <summary>Tops up the tanks of satellites running low on fuel.</summary>
        Tanker,
        /// <summary>Docks with an old geostationary satellite and keeps it in its slot for years.</summary>
        LifeExtension,
    }

    /// <summary>One kind of servicer: what it weighs, costs and can do before its tanks are empty.</summary>
    public sealed class ServicerInfo
    {
        public ServicerInfo(ServicerType type, string name, string shortName, string summary, double massKg, double costMillions,
            int buildMonths, int uses, string useName, double lifeYears, bool geostationary, params string[] techs)
        {
            Type = type;
            Name = name;
            ShortName = shortName;
            Summary = summary;
            MassKg = massKg;
            CostMillions = costMillions;
            BuildMonths = buildMonths;
            Uses = uses;
            UseName = useName;
            LifeYears = lifeYears;
            Geostationary = geostationary;
            Techs = techs;
        }

        public ServicerType Type { get; }
        public string Name { get; }

        /// <summary>The first part of each servicer's name ("Sweeper-2").</summary>
        public string ShortName { get; }

        public string Summary { get; }
        public double MassKg { get; }

        /// <summary>What one costs to build in the company's own satellite factory, before company discounts.</summary>
        public double CostMillions { get; }

        public int BuildMonths { get; }

        /// <summary>Jobs it has propellant for: captures, refuels, or geostationary clients one after another.</summary>
        public int Uses { get; }

        /// <summary>"capture", "refuel" or "client".</summary>
        public string UseName { get; }

        public double LifeYears { get; }

        /// <summary>Works in geostationary orbit; the others work in low orbit, in the plane they were launched into.</summary>
        public bool Geostationary { get; }

        public IReadOnlyList<string> Techs { get; }

        /// <summary>The orbit it is launched to by default.</summary>
        public double DefaultAltitudeKm => Geostationary ? Coverage.GeostationaryAltitudeKm : 600;
    }

    /// <summary>
    /// The servicers on offer. Sizes and prices follow real ones: Astroscale's and ClearSpace's debris removers weigh a few hundred
    /// kilograms; Northrop Grumman's Mission Extension Vehicles weigh about 2.3 t and earn roughly $13M a year per client.
    /// </summary>
    public static class Servicers
    {
        public static readonly ServicerInfo DebrisRemover = new ServicerInfo(ServicerType.DebrisRemover, "Debris remover", "Sweeper",
            "Grabs a dead satellite or rocket stage and drags it down to burn up in the atmosphere. Propellant for 3 captures, " +
            "all in the orbital plane it was launched into.",
            450, 24, 8, 3, "capture", 8, false, Tech.AutonomousDocking);

        public static readonly ServicerInfo Tanker = new ServicerInfo(ServicerType.Tanker, "Refuelling tanker", "Tanker",
            "Docks with satellites that are running low and tops up their tanks: 6 refuels in the plane it was launched into.",
            1_200, 38, 12, 6, "refuel", 10, false, Tech.AutonomousDocking, Tech.OrbitalRefuelling);

        public static readonly ServicerInfo LifeExtension = new ServicerInfo(ServicerType.LifeExtension, "Life-extension vehicle", "Tender",
            "Docks with an ageing geostationary satellite and takes over its station keeping for five years, then moves on to the next " +
            "client: 3 clients in its 15-year life. The client pays every month it is docked.",
            2_300, 75, 18, 3, "client", 15, true, Tech.AutonomousDocking, Tech.ElectricPropulsion, Tech.MediumBus);

        public static readonly IReadOnlyList<ServicerInfo> All = new[] { DebrisRemover, Tanker, LifeExtension };

        public static ServicerInfo Get(ServicerType type) => All.First(s => s.Type == type);
    }

    public enum ServicerStatus
    {
        /// <summary>In the factory (or at a maker).</summary>
        Building,
        /// <summary>Built and waiting for a rocket.</summary>
        Ready,
        InOrbit,
        /// <summary>Out of propellant or past its life: gone.</summary>
        Retired,
        /// <summary>Lost with its rocket.</summary>
        Lost,
    }

    /// <summary>One of the company's servicers, from the factory floor to its last job.</summary>
    public sealed class Servicer
    {
        internal Servicer(int id, ServicerType type, string name)
        {
            Id = id;
            Type = type;
            Name = name;
        }

        public int Id { get; }
        public ServicerType Type { get; }
        public string Name { get; }
        public ServicerInfo Info => Servicers.Get(Type);

        public ServicerStatus Status { get; internal set; }

        /// <summary>When it leaves the factory.</summary>
        public DateTime ReadyUtc { get; internal set; }

        public DateTime? LaunchedUtc { get; internal set; }

        /// <summary>When it reaches the end of its life in orbit.</summary>
        public DateTime? RetireUtc { get; internal set; }

        public double AltitudeKm { get; internal set; }
        public double InclinationDeg { get; internal set; }

        public int UsesLeft { get; internal set; }

        /// <summary>The job it is working on, or 0.</summary>
        public int JobId { get; internal set; }

        /// <summary>What it cost to build (held in inventory until launch).</summary>
        public double ValueMillions { get; internal set; }

        /// <summary>Why it was retired, for the panel.</summary>
        public string RetiredWhy { get; internal set; }

        public bool InOrbit => Status == ServicerStatus.InOrbit;
        public bool Idle => InOrbit && JobId == 0 && UsesLeft > 0;

        /// <summary>"Geostationary" or "550 km at 97.6°".</summary>
        public string OrbitText => Info.Geostationary ? "Geostationary" : $"{AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";
    }

    public enum ServiceJobKind
    {
        /// <summary>An agency pays to bring down a dead satellite or rocket stage.</summary>
        DebrisRemoval,
        /// <summary>An operator pays to remove one of its own satellites that died in orbit.</summary>
        Deorbit,
        /// <summary>An operator pays to top up a satellite's tanks.</summary>
        Refuel,
        /// <summary>A geostationary operator pays every month a servicer keeps its old satellite going.</summary>
        LifeExtension,
    }

    public enum ServiceJobStatus
    {
        Open,
        /// <summary>A servicer is on its way, or at work.</summary>
        Working,
        /// <summary>A life-extension vehicle is docked and paid monthly.</summary>
        Docked,
        Done,
        /// <summary>The capture or docking went wrong: the client walked away.</summary>
        Failed,
        /// <summary>Another company's servicer took it.</summary>
        TakenByRival,
        /// <summary>Nobody took it in time.</summary>
        Expired,
    }

    /// <summary>A job for a servicer, posted by an agency or an operator.</summary>
    public sealed class ServiceJob
    {
        internal ServiceJob(int id, ServiceJobKind kind, string clientName, string country, string target, double altitudeKm, double inclinationDeg,
            DateTime postedUtc, DateTime expiresUtc, double paymentMillions, double monthlyMillions, int months)
        {
            Id = id;
            Kind = kind;
            ClientName = clientName;
            Country = country;
            Target = target;
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
            PostedUtc = postedUtc;
            ExpiresUtc = expiresUtc;
            PaymentMillions = paymentMillions;
            MonthlyMillions = monthlyMillions;
            Months = months;
        }

        public int Id { get; }
        public ServiceJobKind Kind { get; }
        public string ClientName { get; }
        public string Country { get; }

        /// <summary>What the servicer has to deal with, in a phrase ("a dead 1.4 t upper stage from 2006").</summary>
        public string Target { get; }

        public double AltitudeKm { get; }
        public double InclinationDeg { get; }
        public DateTime PostedUtc { get; }

        /// <summary>The client gives up waiting (or hires someone else) then.</summary>
        public DateTime ExpiresUtc { get; }

        /// <summary>Paid when the job is done (0 for life extension).</summary>
        public double PaymentMillions { get; }

        /// <summary>Paid every month a life-extension vehicle is docked (0 for the others).</summary>
        public double MonthlyMillions { get; }

        /// <summary>Months of life extension the client wants.</summary>
        public int Months { get; }

        public ServiceJobStatus Status { get; internal set; }
        public int ServicerId { get; internal set; }
        public DateTime? StartedUtc { get; internal set; }

        /// <summary>When the servicer gets there and does the job (or docks).</summary>
        public DateTime? ArrivalUtc { get; internal set; }

        public int MonthsPaid { get; internal set; }

        /// <summary>The company that took it instead, for a job the player didn't take.</summary>
        public string TakenBy { get; internal set; }

        public bool Geostationary => Kind == ServiceJobKind.LifeExtension;
        public bool IsOpen => Status == ServiceJobStatus.Open;
        public bool IsActive => Status == ServiceJobStatus.Working || Status == ServiceJobStatus.Docked;

        public double TotalValueMillions => PaymentMillions + MonthlyMillions * Months;

        /// <summary>The kind of servicer it needs.</summary>
        public ServicerType NeededType => Kind == ServiceJobKind.LifeExtension ? ServicerType.LifeExtension
            : Kind == ServiceJobKind.Refuel ? ServicerType.Tanker : ServicerType.DebrisRemover;

        public string KindName => ServicingCatalog.KindName(Kind);

        public string OrbitText => Geostationary ? "Geostationary" : $"{AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";
    }

    /// <summary>Names, clients and orbits for servicer jobs.</summary>
    public static class ServicingCatalog
    {
        public static string KindName(ServiceJobKind kind)
        {
            switch (kind)
            {
                case ServiceJobKind.DebrisRemoval: return "Debris removal";
                case ServiceJobKind.Deorbit: return "Dead satellite removal";
                case ServiceJobKind.Refuel: return "Refuelling";
                default: return "Life extension";
            }
        }

        /// <summary>Orbital planes where most of the junk and the working satellites are: inclination, altitudes, weight.</summary>
        internal static readonly (double inc, double minKm, double maxKm, double weight)[] DebrisPlanes =
        {
            (98.0, 600, 850, 4), (86.4, 760, 800, 1), (82.9, 780, 1_000, 1.5), (74.0, 750, 850, 1), (71.0, 800, 850, 0.6),
            (53.0, 520, 560, 1.4), (51.6, 400, 430, 0.5), (28.5, 500, 600, 0.5),
        };

        /// <summary>Fictional operators of geostationary satellites that might want a few more years out of an old one.</summary>
        internal static readonly (string name, string country)[] GeoOperators =
        {
            ("Halden SatCom", "Norway"), ("Ostara Broadcast", "Germany"), ("Sierra Azul Satelital", "Mexico"),
            ("Coral Sea Telecom", "Australia"), ("Kumo Broadcast", "Japan"), ("Equatoria Satellite TV", "Brazil"),
            ("Lumen Networks", "Luxembourg"), ("Savanna Connect", "Kenya"), ("Northlight Broadcasting", "Canada"),
        };

        /// <summary>Fictional low-orbit operators with satellites to refuel or tow away.</summary>
        internal static readonly (string name, string country, double inc, double km)[] LeoOperators =
        {
            ("Terravue Imaging", "Netherlands", 97.6, 550), ("Cartograph Space", "Australia", 97.5, 520), ("Nimbus Analytics", "Germany", 97.8, 600),
            ("Skyfield Weather", "Finland", 98.0, 650), ("Sundial Space", "Japan", 97.4, 500), ("Polaris Links", "Canada", 53.0, 550),
            ("Orbitek", "India", 53.0, 540), ("Aurora Broadband", "United States", 53.0, 550), ("Halcyon Orbital", "United Kingdom", 86.4, 780),
        };

        internal static readonly string[] DebrisTargets =
        {
            "a dead {0} t upper stage left in {1}", "a dead weather satellite launched in {1}", "an old imaging satellite that failed in {1}",
            "a spent {0} t rocket body from {1}", "a broken science satellite from {1}", "a tumbling {0} t upper stage from {1}",
        };
    }

    /// <summary>
    /// In-space services: the company builds servicer spacecraft, launches them and sends them after jobs that agencies and
    /// operators post: debris to bring down, dead satellites to tow away, tanks to top up and old geostationary satellites to keep
    /// going. A low-orbit servicer works in the plane it was launched into (within a few degrees), so launch it where the jobs
    /// are. Jobs nobody takes go to rivals that know on-orbit servicing, or lapse.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>A low-orbit servicer can reach targets whose inclination is within this many degrees of its own.</summary>
        public const double PlaneToleranceDeg = 3;

        /// <summary>New servicer jobs a month across the world, on average, in 2027 (more later).</summary>
        public const double ServiceJobsPerMonth = 1.5;

        /// <summary>Servicer jobs a year grow by this share as orbits fill up.</summary>
        public const double ServiceJobGrowthPerYear = 0.06;

        /// <summary>The first year anyone pays for servicer work.</summary>
        public const int FirstServicingYear = 2019;

        /// <summary>Chance a capture or docking goes wrong (halved by on-orbit servicing research).</summary>
        public const double CaptureFailureChance = 0.06;

        /// <summary>Reputation for a job done, for debris cleared (good press), and lost for a botched capture.</summary>
        public const double ReputationForServiceJob = 2, ReputationForDebrisCleared = 4, ReputationForFailedCapture = 4;

        /// <summary>A servicer bought from a maker (no satellite factory of its own) costs this much more and takes longer.</summary>
        public const double MakerServicerMarkup = 1.3;
        public const int MakerServicerExtraMonths = 4;

        /// <summary>Share of a job's price a rival spends doing it.</summary>
        private const double RivalServicingCostShare = 0.6;

        private readonly List<Servicer> _servicers = new List<Servicer>();
        private readonly List<ServiceJob> _serviceJobs = new List<ServiceJob>();
        private Random _servicingRandomValue;
        private int _nextServicerId = 1, _nextServiceJobId = 1;

        /// <summary>Luck for servicer jobs, kept apart so it doesn't shift the rest of the market's luck.</summary>
        private Random ServicingRandom => _servicingRandomValue ?? (_servicingRandomValue = new Random(_seed ^ 0x5E4C1CE));

        /// <summary>The company's servicers, newest last (retired and lost ones too).</summary>
        public IReadOnlyList<Servicer> PlayerServicers => _servicers;

        /// <summary>Every servicer job: open, under way and finished.</summary>
        public IReadOnlyList<ServiceJob> ServiceJobs => _serviceJobs;

        public IEnumerable<ServiceJob> OpenServiceJobs => _serviceJobs.Where(j => j.IsOpen);

        /// <summary>Raised whenever servicers or jobs change.</summary>
        public int ServicingVersion { get; private set; }

        public event Action<Servicer> ServicerBuilt;
        public event Action<Servicer> ServicerRetired;
        public event Action<ServiceJob> ServiceJobDone;
        public event Action<ServiceJob> ServiceJobFailed;

        /// <summary>Whether servicers are a business yet (from 2019), or the company already has some.</summary>
        public bool ServicingVisible => NowUtc.Year >= FirstServicingYear || _servicers.Count > 0;

        /// <summary>Whether the company knows how to build a kind of servicer.</summary>
        public bool CanBuildServicer(ServicerType type) => Servicers.Get(type).Techs.All(_player.Research.Knows);

        public IEnumerable<string> MissingServicerTech(ServicerType type) => Servicers.Get(type).Techs.Where(t => !_player.Research.Knows(t));

        /// <summary>Whether the company builds servicers in its own satellite factory (or has to buy them from a maker).</summary>
        public bool BuildsOwnServicers => _player.Facilities.WorkingLevel(FacilityKind.SatelliteFactory) > 0;

        /// <summary>What a new servicer costs the company now.</summary>
        public double ServicerCostMillions(ServicerType type) =>
            Servicers.Get(type).CostMillions * _player.FocusInfo.ServicerCostMultiplier * _player.WorldCostFactor *
            (BuildsOwnServicers ? _player.StaffSatelliteCostFactor : MakerServicerMarkup);

        /// <summary>Months until a servicer ordered now is ready.</summary>
        public int ServicerBuildMonths(ServicerType type)
        {
            int months = Servicers.Get(type).BuildMonths;
            if (!BuildsOwnServicers) return months + MakerServicerExtraMonths;
            return Math.Max(2, (int)Math.Ceiling(months / Math.Max(0.5, _player.StaffProductionSpeed)));
        }

        /// <summary>Why a servicer can't be ordered now, or null.</summary>
        public string ServicerOrderProblem(ServicerType type)
        {
            if (!CanBuildServicer(type))
                return $"Research {string.Join(" and ", MissingServicerTech(type).Select(t => TechTree.Get(t)?.Name ?? t))} first.";
            if (!_player.CanAfford(ServicerCostMillions(type))) return "Not enough cash. Borrow or raise money in Finances.";
            return null;
        }

        /// <summary>Pays for a servicer and starts building it.</summary>
        public Servicer OrderServicer(ServicerType type)
        {
            string problem = ServicerOrderProblem(type);
            if (problem != null) throw new InvalidOperationException(problem);
            var info = Servicers.Get(type);
            double cost = ServicerCostMillions(type);
            var servicer = NewServicer(type);
            servicer.Status = ServicerStatus.Building;
            servicer.ReadyUtc = NowUtc.AddMonths(ServicerBuildMonths(type));
            servicer.ValueMillions = cost;
            _player.Finances.AddToInventory(cost, $"{info.Name} {servicer.Name}" + (BuildsOwnServicers ? "" : " (bought from a maker)"));
            ServicingVersion++;
            Changed(board: false);
            return servicer;
        }

        private Servicer NewServicer(ServicerType type)
        {
            var info = Servicers.Get(type);
            int n = _servicers.Count(s => s.Type == type) + 1;
            var servicer = new Servicer(_nextServicerId++, type, $"{info.ShortName}-{n}") { UsesLeft = info.Uses };
            _servicers.Add(servicer);
            return servicer;
        }

        /// <summary>Why a servicer can't be launched to this orbit, or null.</summary>
        public string ServicerLaunchProblem(Servicer servicer, double altitudeKm)
        {
            if (servicer == null) return "Pick a servicer.";
            if (servicer.Status == ServicerStatus.Building) return $"{servicer.Name} is still being built: ready {servicer.ReadyUtc:MMMM yyyy}.";
            if (servicer.Status != ServicerStatus.Ready) return $"{servicer.Name} has already flown.";
            if (servicer.Info.Geostationary && altitudeKm < Coverage.GeostationaryAltitudeKm - 500)
                return $"A {servicer.Info.Name.ToLowerInvariant()} works in geostationary orbit: launch it to {Coverage.GeostationaryAltitudeKm:N0} km.";
            if (!servicer.Info.Geostationary && altitudeKm > Coverage.LowOrbitMaxKm)
                return $"A {servicer.Info.Name.ToLowerInvariant()} works in low orbit, up to {Coverage.LowOrbitMaxKm:N0} km.";
            return null;
        }

        /// <summary>
        /// A servicer has been launched (the rocket's cost is booked with the launch): it goes to work in that orbit, or is lost
        /// with the rocket.
        /// </summary>
        public void ServicerLaunched(Servicer servicer, bool succeeded, double altitudeKm, double inclinationDeg, DateTime launchUtc)
        {
            if (servicer == null || servicer.Status != ServicerStatus.Ready) return;
            servicer.LaunchedUtc = launchUtc;
            if (succeeded)
            {
                servicer.Status = ServicerStatus.InOrbit;
                servicer.AltitudeKm = altitudeKm;
                servicer.InclinationDeg = inclinationDeg;
                servicer.RetireUtc = launchUtc.AddMonths((int)Math.Round(servicer.Info.LifeYears * 12));
                _player.Finances.PutInService($"{servicer.Info.Name} {servicer.Name}", AssetKind.Satellite, servicer.ValueMillions, 0,
                    servicer.Info.LifeYears);
            }
            else
            {
                servicer.Status = ServicerStatus.Lost;
                servicer.RetiredWhy = "lost with its rocket";
                _player.Finances.WriteOffInventory(servicer.ValueMillions, $"{servicer.Name} lost with its rocket");
            }
            ServicingVersion++;
            Changed(board: false);
        }

        /// <summary>Why a servicer can't take a job, or null.</summary>
        public string ServiceJobProblem(ServiceJob job, Servicer servicer)
        {
            if (job == null || !job.IsOpen) return "This job isn't open any more.";
            var needed = Servicers.Get(job.NeededType);
            if (servicer == null)
            {
                return CanBuildServicer(job.NeededType)
                    ? $"Needs a {needed.Name.ToLowerInvariant()} in orbit{(job.Geostationary ? "" : $" near {job.InclinationDeg:0.#}\u00b0")}."
                    : $"Needs a {needed.Name.ToLowerInvariant()}: research {string.Join(" and ", MissingServicerTech(job.NeededType).Select(t => TechTree.Get(t)?.Name ?? t))}.";
            }
            if (servicer.Type != job.NeededType) return $"Needs a {needed.Name.ToLowerInvariant()}, not a {servicer.Info.Name.ToLowerInvariant()}.";
            if (!servicer.InOrbit) return $"{servicer.Name} isn't in orbit.";
            if (servicer.JobId != 0) return $"{servicer.Name} is busy with another job.";
            if (servicer.UsesLeft <= 0) return $"{servicer.Name} has no propellant left.";
            if (!job.Geostationary && Math.Abs(servicer.InclinationDeg - job.InclinationDeg) > PlaneToleranceDeg)
            {
                return $"{servicer.Name} flies at {servicer.InclinationDeg:0.#}\u00b0; the target is at {job.InclinationDeg:0.#}\u00b0. " +
                       $"A servicer can only change its plane by about {PlaneToleranceDeg:0}\u00b0.";
            }
            return null;
        }

        /// <summary>The company's servicers that could take a job now.</summary>
        public IEnumerable<Servicer> ServicersFor(ServiceJob job) => _servicers.Where(s => ServiceJobProblem(job, s) == null);

        /// <summary>Months from taking a job to doing it (or docking): getting there, inspecting the target, the capture.</summary>
        public static int ServiceJobMonths(ServiceJobKind kind)
        {
            switch (kind)
            {
                case ServiceJobKind.DebrisRemoval: return 3;
                case ServiceJobKind.LifeExtension: return 3;
                default: return 2;
            }
        }

        /// <summary>Sends a servicer after a job.</summary>
        public void TakeServiceJob(ServiceJob job, Servicer servicer)
        {
            string problem = ServiceJobProblem(job, servicer);
            if (problem != null) throw new InvalidOperationException(problem);
            job.Status = ServiceJobStatus.Working;
            job.ServicerId = servicer.Id;
            job.StartedUtc = NowUtc;
            job.ArrivalUtc = NowUtc.AddMonths(ServiceJobMonths(job.Kind));
            servicer.JobId = job.Id;
            ServicingVersion++;
            Changed(board: false);
        }

        /// <summary>Chance the next capture or docking goes wrong.</summary>
        public double ServiceFailureChance => CaptureFailureChance * _player.Research.Effect(Tech.OrbitalServicing, 0.5);

        public Servicer ServicerById(int id) => _servicers.FirstOrDefault(s => s.Id == id);

        /// <summary>A new company of the in-space services type starts with a debris remover built and waiting for a rocket.</summary>
        private void OpenServicing(DateTime startUtc)
        {
            if (startUtc.Year >= FirstServicingYear)
            {
                for (int i = 0; i < 3; i++) PostServiceJob(startUtc.AddDays(-ServicingRandom.Next(0, 60)));
            }
            if (_player.Focus != Business.CompanyFocus.InSpaceServices) return;
            var first = NewServicer(ServicerType.DebrisRemover);
            first.Status = ServicerStatus.Ready;
            first.ReadyUtc = startUtc;
            first.ValueMillions = Servicers.DebrisRemover.CostMillions * _player.FocusInfo.ServicerCostMultiplier;
            // Already paid for: it is part of what the founders put in.
            _player.Finances.InventoryMillions += first.ValueMillions;
            // And there is work for it: a debris removal in a plane any site can reach.
            if (!_serviceJobs.Any(j => j.IsOpen && j.Kind == ServiceJobKind.DebrisRemoval))
                _serviceJobs.Add(CreateServiceJob(startUtc, ServiceJobKind.DebrisRemoval));
            ServicingVersion++;
        }

        /// <summary>The month for servicers: building, travelling, capturing, docking, paying, retiring; and new jobs.</summary>
        private void StepServicing(DateTime monthUtc)
        {
            bool changed = false;
            foreach (var s in _servicers.Where(s => s.Status == ServicerStatus.Building && s.ReadyUtc <= monthUtc).ToList())
            {
                s.Status = ServicerStatus.Ready;
                changed = true;
                ServicerBuilt?.Invoke(s);
            }

            foreach (var job in _serviceJobs.Where(j => j.Status == ServiceJobStatus.Working && j.ArrivalUtc <= monthUtc).ToList())
            {
                var servicer = ServicerById(job.ServicerId);
                changed = true;
                if (servicer == null || !servicer.InOrbit)
                {
                    job.Status = ServiceJobStatus.Failed;
                    continue;
                }
                if (ServicingRandom.NextDouble() < ServiceFailureChance)
                {
                    // The servicer backs off safely but burns propellant, and the client goes elsewhere.
                    job.Status = ServiceJobStatus.Failed;
                    servicer.JobId = 0;
                    servicer.UsesLeft--;
                    PlayerReputation = Math.Max(5, PlayerReputation - ReputationForFailedCapture);
                    ServiceJobFailed?.Invoke(job);
                    if (servicer.UsesLeft <= 0) RetireServicer(servicer, "its tanks ran dry after a failed capture");
                    continue;
                }
                if (job.Kind == ServiceJobKind.LifeExtension)
                {
                    job.Status = ServiceJobStatus.Docked;
                    continue;
                }
                FinishServiceJob(job, servicer);
            }

            // Docked life-extension vehicles: the client pays every month.
            foreach (var job in _serviceJobs.Where(j => j.Status == ServiceJobStatus.Docked).ToList())
            {
                var servicer = ServicerById(job.ServicerId);
                if (servicer == null || !servicer.InOrbit)
                {
                    job.Status = ServiceJobStatus.Done;
                    continue;
                }
                _player.Earn(job.MonthlyMillions, LedgerCategory.InSpaceServices, $"{servicer.Name} keeping {job.ClientName}'s satellite going");
                job.MonthsPaid++;
                changed = true;
                if (job.MonthsPaid >= job.Months) FinishServiceJob(job, servicer);
            }

            foreach (var s in _servicers.Where(s => s.InOrbit && s.RetireUtc <= monthUtc).ToList())
            {
                var job = _serviceJobs.FirstOrDefault(j => j.Id == s.JobId && j.IsActive);
                if (job != null) job.Status = job.Status == ServiceJobStatus.Docked ? ServiceJobStatus.Done : ServiceJobStatus.Failed;
                RetireServicer(s, "reached the end of its life");
                changed = true;
            }

            // Jobs nobody took: a rival servicer company takes them, or the client gives up for now.
            foreach (var job in _serviceJobs.Where(j => j.IsOpen && j.ExpiresUtc <= monthUtc).ToList())
            {
                var rival = _rivals.Where(r => r.KnownTech.Contains(Tech.OrbitalServicing) && r.Books != null)
                    .OrderBy(_ => ServicingRandom.Next()).FirstOrDefault();
                changed = true;
                if (rival == null)
                {
                    job.Status = ServiceJobStatus.Expired;
                    continue;
                }
                job.Status = ServiceJobStatus.TakenByRival;
                job.TakenBy = rival.Name;
                double value = job.TotalValueMillions;
                rival.ContractRevenueMillions += value;
                rival.Books.Earn(LedgerCategory.ContractRevenue, value, $"{job.KindName} for {job.ClientName}");
                rival.Books.Spend(LedgerCategory.SatelliteBuilds, value * RivalServicingCostShare, $"{job.KindName} for {job.ClientName}");
            }

            // New jobs: more each year as orbits fill up.
            if (monthUtc.Year >= FirstServicingYear)
            {
                double mean = ServiceJobsPerMonth * Math.Pow(1 + ServiceJobGrowthPerYear, monthUtc.Year - Eras.ModernYear);
                int count = Poisson(mean, ServicingRandom);
                for (int i = 0; i < count; i++) PostServiceJob(monthUtc.AddDays(ServicingRandom.Next(0, 20)));
                if (count > 0) changed = true;
            }

            // Keep the list from growing forever: finished jobs older than three years go.
            changed |= _serviceJobs.RemoveAll(j => !j.IsOpen && !j.IsActive && j.ExpiresUtc < monthUtc.AddYears(-3)) > 0;
            if (changed) ServicingVersion++;
        }

        private void FinishServiceJob(ServiceJob job, Servicer servicer)
        {
            job.Status = ServiceJobStatus.Done;
            servicer.JobId = 0;
            servicer.UsesLeft--;
            if (job.PaymentMillions > 0)
                _player.Earn(job.PaymentMillions, LedgerCategory.InSpaceServices, $"{job.KindName} for {job.ClientName} ({servicer.Name})");
            double rep = job.Kind == ServiceJobKind.DebrisRemoval ? ReputationForDebrisCleared : ReputationForServiceJob;
            PlayerReputation = Math.Min(99, PlayerReputation + rep);
            _player.Research.Practise(TechBranch.Satellites, 1);
            ServiceJobDone?.Invoke(job);
            if (servicer.UsesLeft <= 0)
            {
                RetireServicer(servicer, servicer.Type == ServicerType.DebrisRemover ? "burned up with its last catch"
                    : servicer.Type == ServicerType.Tanker ? "gave away its last propellant" : "moved to a graveyard orbit with its tanks empty");
            }
        }

        private void RetireServicer(Servicer servicer, string why)
        {
            servicer.Status = ServicerStatus.Retired;
            servicer.RetiredWhy = why;
            servicer.JobId = 0;
            // Whatever it was still worth on paper goes with it.
            var asset = _player.Finances.Assets.FirstOrDefault(a => !a.IsRetired && a.Name == $"{servicer.Info.Name} {servicer.Name}");
            if (asset != null) _player.Finances.ImpairAsset(asset, 1, $"{servicer.Name} retired");
            ServicerRetired?.Invoke(servicer);
        }

        private static int Poisson(double mean, Random random)
        {
            int k = 0;
            double l = Math.Exp(-mean), p = 1;
            while (true)
            {
                p *= random.NextDouble();
                if (p <= l) return k;
                k++;
            }
        }

        private void PostServiceJob(DateTime postedUtc)
        {
            double roll = ServicingRandom.NextDouble();
            var kind = roll < 0.32 ? ServiceJobKind.DebrisRemoval : roll < 0.6 ? ServiceJobKind.Deorbit
                : roll < 0.8 ? ServiceJobKind.Refuel : ServiceJobKind.LifeExtension;
            _serviceJobs.Add(CreateServiceJob(postedUtc, kind));
        }

        private ServiceJob CreateServiceJob(DateTime postedUtc, ServiceJobKind kind)
        {
            var random = ServicingRandom;
            int year = postedUtc.Year;
            string client, country, target;
            double alt, inc, payment = 0, monthly = 0;
            int months = 0, openMonths = 6;
            switch (kind)
            {
                case ServiceJobKind.DebrisRemoval:
                {
                    var agencies = ContractGenerator.GovernmentCountries(year).Take(10).ToArray();
                    country = agencies[random.Next(agencies.Length)];
                    client = $"{ContractGenerator.Demonym(country)} space agency";
                    var plane = PickPlane(random);
                    inc = plane.inc;
                    alt = Math.Round((plane.minKm + random.NextDouble() * (plane.maxKm - plane.minKm)) / 10) * 10;
                    double tonnes = Math.Round(0.6 + random.NextDouble() * 2.4, 1);
                    int from = Math.Max(1965, year - 10 - random.Next(0, 45));
                    target = string.Format(ServicingCatalog.DebrisTargets[random.Next(ServicingCatalog.DebrisTargets.Length)], tonnes, from);
                    payment = Math.Round((12 + 8 * tonnes + random.NextDouble() * 8) * _player.WorldCostFactor, 1);
                    break;
                }
                case ServiceJobKind.Deorbit:
                case ServiceJobKind.Refuel:
                {
                    // An operator in the game (with a fleet in low orbit) or one of the others.
                    var rivals = _rivals.Where(r => r.Fleet.Any(f => f.Kind == PayloadKind.EarthImaging) || r.OrderPlan?.ForNetwork == true).ToList();
                    if (rivals.Count > 0 && random.NextDouble() < 0.35)
                    {
                        var r = rivals[random.Next(rivals.Count)];
                        client = r.Name;
                        country = r.Country;
                        bool imaging = r.Fleet.Any(f => f.Kind == PayloadKind.EarthImaging);
                        inc = imaging ? 97.6 : r.OrderPlan?.InclinationDeg > 0 ? r.OrderPlan.InclinationDeg : 53;
                        alt = r.OrderPlan?.AltitudeKm > 0 ? r.OrderPlan.AltitudeKm : 550;
                    }
                    else
                    {
                        var o = ServicingCatalog.LeoOperators[random.Next(ServicingCatalog.LeoOperators.Length)];
                        client = o.name;
                        country = o.country;
                        inc = o.inc;
                        alt = o.km;
                    }
                    if (kind == ServiceJobKind.Deorbit)
                    {
                        target = "one of its satellites that died in orbit and is drifting into busy lanes";
                        payment = Math.Round((7 + random.NextDouble() * 8) * _player.WorldCostFactor, 1);
                    }
                    else
                    {
                        double tonnes = Math.Round(0.8 + random.NextDouble() * 2.2, 1);
                        int years = 3 + random.Next(0, 4);
                        target = $"its {tonnes} t satellite, nearly out of fuel: a refill keeps it working {years} more years";
                        payment = Math.Round((7 + 2.2 * tonnes + random.NextDouble() * 4) * _player.WorldCostFactor, 1);
                    }
                    break;
                }
                default:
                {
                    var o = ServicingCatalog.GeoOperators[random.Next(ServicingCatalog.GeoOperators.Length)];
                    client = o.name;
                    country = o.country;
                    alt = Coverage.GeostationaryAltitudeKm;
                    inc = 0;
                    int built = year - 12 - random.Next(0, 8);
                    int slot = random.Next(-60, 100);
                    target = $"its {built} TV and data satellite at {Math.Abs(slot)}\u00b0{(slot < 0 ? "W" : "E")}, running out of fuel for station keeping";
                    months = 60;
                    monthly = Math.Round((0.9 + random.NextDouble() * 0.5) * _player.WorldCostFactor, 2);
                    openMonths = 8;
                    break;
                }
            }
            return new ServiceJob(_nextServiceJobId++, kind, client, country, target, alt, inc, postedUtc, postedUtc.AddMonths(openMonths),
                payment, monthly, months);
        }

        private static (double inc, double minKm, double maxKm, double weight) PickPlane(Random random)
        {
            var planes = ServicingCatalog.DebrisPlanes;
            double total = planes.Sum(p => p.weight);
            double roll = random.NextDouble() * total;
            foreach (var p in planes)
            {
                roll -= p.weight;
                if (roll <= 0) return p;
            }
            return planes[0];
        }

        /// <summary>Puts servicers and jobs back as they were saved.</summary>
        internal void RestoreServicing(IEnumerable<Servicer> servicers, IEnumerable<ServiceJob> jobs, int nextServicerId, int nextJobId)
        {
            _servicers.Clear();
            _serviceJobs.Clear();
            _servicers.AddRange(servicers);
            _serviceJobs.AddRange(jobs);
            _nextServicerId = Math.Max(nextServicerId, _servicers.Select(s => s.Id).DefaultIfEmpty(0).Max() + 1);
            _nextServiceJobId = Math.Max(nextJobId, _serviceJobs.Select(j => j.Id).DefaultIfEmpty(0).Max() + 1);
            ServicingVersion++;
        }

        internal int NextServicerId => _nextServicerId;
        internal int NextServiceJobId => _nextServiceJobId;

        internal static Servicer RestoreServicer(int id, ServicerType type, string name) => new Servicer(id, type, name);

        internal static ServiceJob RestoreServiceJob(int id, ServiceJobKind kind, string client, string country, string target, double altitudeKm,
            double inclinationDeg, DateTime posted, DateTime expires, double payment, double monthly, int months) =>
            new ServiceJob(id, kind, client, country, target, altitudeKm, inclinationDeg, posted, expires, payment, monthly, months);
    }
}
