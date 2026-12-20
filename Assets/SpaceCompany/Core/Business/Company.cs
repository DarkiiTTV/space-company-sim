using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Business
{
    public sealed class LaunchRecord
    {
        public LaunchRecord(int flightNumber, string rocketName, string siteName, string payloadName, DateTime launchUtc,
            double costMillions, bool success, string failureCause = null, bool ownRocket = true, int boosterSerial = 0,
            int boosterFlight = 0, bool? boosterLanded = null)
        {
            BoosterSerial = boosterSerial;
            BoosterFlight = boosterFlight;
            BoosterLanded = boosterSerial == 0 ? null : boosterLanded;
            FailureCause = success ? null : failureCause;
            OwnRocket = ownRocket;
            FlightNumber = flightNumber;
            RocketName = rocketName;
            SiteName = siteName;
            PayloadName = payloadName;
            LaunchUtc = launchUtc;
            CostMillions = costMillions;
            Success = success;
        }

        public int FlightNumber { get; }
        public string RocketName { get; }
        public string SiteName { get; }
        public string PayloadName { get; }
        public DateTime LaunchUtc { get; }
        public double CostMillions { get; }
        public bool Success { get; }

        /// <summary>What went wrong on a failed launch, or null.</summary>
        public string FailureCause { get; }

        /// <summary>The company's own rocket, not a launch bought from another company.</summary>
        public bool OwnRocket { get; }

        /// <summary>The recovered booster that flew (see <see cref="Booster.Serial"/>), or 0 for an expendable first stage.</summary>
        public int BoosterSerial { get; }

        /// <summary>Which flight of that booster this was (1 = its first).</summary>
        public int BoosterFlight { get; }

        /// <summary>Whether the booster came back: true landed, false lost, null for no recovery.</summary>
        public bool? BoosterLanded { get; }
    }

    /// <summary>
    /// The company's own satellites from one launch (or one batch taken over): identical satellites in the same
    /// orbit, launched together and retiring together.
    /// </summary>
    public sealed class OwnedSatellite
    {
        /// <summary>Orbit assumed for satellites saved before orbits were recorded.</summary>
        public const double DefaultAltitudeKm = 550, DefaultInclinationDeg = 53;

        public OwnedSatellite(string name, PayloadKind kind, double massKg, DateTime launchUtc, int count = 1,
            double altitudeKm = DefaultAltitudeKm, double inclinationDeg = DefaultInclinationDeg, double longitudeDeg = 0,
            SatellitePerformance? performance = null, string designName = null)
        {
            Performance = performance ?? SatellitePerformance.Standard;
            DesignName = designName;
            LongitudeDeg = longitudeDeg;
            Name = name;
            Kind = kind;
            MassKg = massKg;
            LaunchUtc = launchUtc;
            Count = System.Math.Max(1, count);
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
        }

        public string Name { get; }
        public PayloadKind Kind { get; }

        /// <summary>Mass of each satellite.</summary>
        public double MassKg { get; }
        public DateTime LaunchUtc { get; }

        /// <summary>How many identical satellites (1 for a single satellite).</summary>
        public int Count { get; }

        public double AltitudeKm { get; }
        public double InclinationDeg { get; }

        /// <summary>For a geostationary satellite, the longitude it hangs over.</summary>
        public double LongitudeDeg { get; }

        public bool IsGeostationary => AltitudeKm >= Coverage.GeostationaryAltitudeKm - 500;

        /// <summary>What the design they were built to does: capacity, coverage, delay, lifespan.</summary>
        public SatellitePerformance Performance { get; }

        /// <summary>The satellite design they were built to, or null for satellites from before the designer.</summary>
        public string DesignName { get; }

        public DateTime EndOfLifeUtc
        {
            get
            {
                double years = Performance.LifeYears;
                return years == System.Math.Floor(years) ? LaunchUtc.AddYears((int)years) : LaunchUtc.AddDays(years * 365.25);
            }
        }

        public bool InService(DateTime nowUtc) => nowUtc < EndOfLifeUtc;

        /// <summary>Service clients they can serve at once: one per satellite, plus three per tonne (more with a better design).</summary>
        public int ServiceCapacity => Count * (1 + (int)System.Math.Floor(MassKg / 1000 * 3 * Performance.CapacityFactor + 1e-9));

        public string OrbitDescription => Shell.Describe();

        /// <summary>These satellites as a network shell.</summary>
        public Shell Shell => new Shell(AltitudeKm, InclinationDeg, Count, MassKg, LongitudeDeg,
            Performance.CapacityFactor, Performance.ElevationReliefDeg, Performance.LatencyBonus);
    }

    /// <summary>The player's company: its books, knowledge, profile and launch history.</summary>
    public sealed partial class Company
    {
        /// <summary>Day one of the modern-era game.</summary>
        public static readonly DateTime DefaultStartUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>One-off science for the company's first payload in orbit.</summary>
        public const double FirstOrbitScience = 40;

        /// <summary>Extra experience (in months) each launch gives the technologies it uses.</summary>
        public const double PracticePerLaunchMonths = 0.5;

        private readonly List<LaunchRecord> _launches = new List<LaunchRecord>();
        private readonly List<OwnedSatellite> _satellites = new List<OwnedSatellite>();
        private readonly HashSet<string> _startingTech;
        private readonly RecurringItem _researchSalaries;
        private readonly RecurringItem _programmes;
        private readonly HashSet<string> _engineMakers = new HashSet<string>();
        private readonly Dictionary<string, int> _heritage = new Dictionary<string, int>();
        private RocketTech _rocketTech;
        private int _rocketTechVersion = -1;
        private int _rocketTechFacilities = -1;
        private int _rocketTechMakers = -1;
        private bool _rocketTechPriced;

        /// <summary>A launch provider with only cash: no staff, research team, buildings, assets, debt or history.</summary>
        public Company(string name, double startingFundsMillions)
            : this(name, new FinancialStart { CashMillions = startingFundsMillions }.Create(DefaultStartUtc), team: ResearchTeam.None)
        {
            foreach (var kind in FacilityCatalog.HeadquartersKinds) Facilities.SetLevel(kind, 0);
            Facilities.MarkStart();
        }

        /// <param name="knownTech">Starting knowledge; the company type's own list when null.</param>
        public Company(string name, CompanyFinances finances, CompanyFocus focus = CompanyFocus.LaunchProvider,
            IEnumerable<string> knownTech = null, ResearchTeam? team = null)
        {
            Name = name;
            Finances = finances ?? throw new ArgumentNullException(nameof(finances));
            Focus = focus;
            var info = FocusInfo;
            Research = new ResearchState(knownTech ?? info.StartingTech, info.StartingScience)
            {
                HomeBranch = info.HomeBranch,
                Team = team ?? info.Team,
            };
            _researchSalaries = new RecurringItem("Research team", LedgerCategory.Research,
                ResearchTeamInfo.CostPerMonthMillions(Research.Team));
            Finances.AddRecurring(_researchSalaries);
            // R&D programmes: a real company starts with its own; anyone can fund them from the Research window.
            _programmes = Finances.Recurring.FirstOrDefault(r => r.Name == CompanyFinances.ResearchProgrammesName && r.Category == LedgerCategory.Research);
            if (_programmes == null)
            {
                _programmes = new RecurringItem(CompanyFinances.ResearchProgrammesName, LedgerCategory.Research, 0);
                Finances.AddRecurring(_programmes);
            }
            Finances.MonthClosed += _ =>
            {
                Research.AddScience(
                    (ResearchTeamInfo.SciencePerMonth(Research.Team) + ResearchTeamInfo.ScienceFromBudget(_programmes.MonthlyMillions)) *
                    Facilities.ScienceMultiplier);
                // Every month of use makes the company a little better at what it knows.
                Research.GainExperience();
            };
            _startingTech = new HashSet<string>(Research.Known);

            Facilities = new Facilities(Finances) { Knows = Research.Knows };
            Research.SlotsFrom = () => Facilities.ResearchSlots;
            Research.TimeFactor = branch => Facilities.ResearchTimeMultiplier(branch) * StaffResearchFactor(branch);
            // A space-race company can't research what nobody yet knows how to do.
            Research.Gate = node => Era == GameEra.SpaceRace ? TechHistory.NotYet(node.Id, Finances.NowUtc.Year) : null;
            foreach (var (kind, level) in DefaultFacilities(focus)) Facilities.SetLevel(kind, level);
            Facilities.MarkStart();
        }

        /// <summary>Buildings each company type starts with at headquarters. Pads are placed when the company is founded.</summary>
        public static IEnumerable<(FacilityKind kind, int level)> DefaultFacilities(CompanyFocus focus)
        {
            yield return (FacilityKind.ResearchLab, 1);
            switch (focus)
            {
                case CompanyFocus.LaunchProvider:
                    yield return (FacilityKind.RocketFactory, 1);
                    yield return (FacilityKind.MissionControl, 1);
                    break;
                case CompanyFocus.SatelliteManufacturer:
                    yield return (FacilityKind.SatelliteFactory, 1);
                    yield return (FacilityKind.MissionControl, 1);
                    break;
                case CompanyFocus.SatelliteOperator:
                case CompanyFocus.EarthObservation:
                    yield return (FacilityKind.MissionControl, 1);
                    break;
                case CompanyFocus.PropulsionMaker:
                    yield return (FacilityKind.RocketFactory, 1);
                    break;
                case CompanyFocus.SpaceTourism:
                    yield return (FacilityKind.RocketFactory, 1);
                    yield return (FacilityKind.MissionControl, 1);
                    break;
                case CompanyFocus.InSpaceServices:
                    yield return (FacilityKind.SatelliteFactory, 1);
                    yield return (FacilityKind.MissionControl, 1);
                    break;
                case CompanyFocus.GroundNetwork:
                    yield return (FacilityKind.MissionControl, 1);
                    break;
            }
        }

        /// <summary>
        /// What a crewed flight costs besides the rocket: refurbishing the capsule, training, mission control and recovery (and a
        /// station's fee). A test flight needs the capsule and mission control, but no passengers to train and no station to pay.
        /// A space tourism company does it for less.
        /// </summary>
        public double CrewOperationsMillions(Market.CrewMissionInfo mission, bool test) =>
            mission.OperationsMillions * (test ? 0.5 : 1) * FocusInfo.CrewOperationsMultiplier;

        /// <summary>Launch pads, factories, the research lab and mission control.</summary>
        public Facilities Facilities { get; }

        /// <summary>
        /// True for real companies: their rockets are already tuned to real performance and prices, so the
        /// knowledge they start with (and their company-type strengths) must not improve them again.
        /// Only research done in the game does.
        /// </summary>
        public bool RealRocketsPricedIn
        {
            get => _realRocketsPricedIn;
            set
            {
                _realRocketsPricedIn = value;
                // A real company has years of practice with what it knows: fully mastered from day one.
                if (value) Research.SetExperience(_startingTech, ResearchState.MonthsToMaster);
            }
        }

        private bool _realRocketsPricedIn;

        public string Name { get; set; }

        /// <summary>Logo and headquarters, chosen when the company is founded.</summary>
        public CompanyProfile Profile { get; set; }

        /// <summary>Id of the real company this game started as, or null for the player's own start-up.</summary>
        public string PresetId => Profile?.PresetId;

        public CompanyFocus Focus { get; }
        public CompanyFocusInfo FocusInfo => CompanyFocusInfo.Get(Focus);

        public CompanyFinances Finances { get; }
        public ResearchState Research { get; }

        public double FundsMillions => Finances.Cash;
        public IReadOnlyList<LaunchRecord> Launches => _launches;

        /// <summary>The company's own communications and imaging satellites.</summary>
        public IReadOnlyList<OwnedSatellite> Satellites => _satellites;

        /// <summary>Service clients the company's working satellites of a kind can serve at once.</summary>
        public int ServiceCapacity(PayloadKind kind, DateTime nowUtc)
        {
            int capacity = 0;
            foreach (var s in _satellites)
            {
                if (s.Kind == kind && s.InService(nowUtc)) capacity += s.ServiceCapacity;
            }
            return capacity;
        }

        /// <summary>Working communications satellites grouped by orbit, for the company's network.</summary>
        public IReadOnlyList<Shell> NetworkShells(DateTime nowUtc)
        {
            // Same orbit and same design performance: one shell. Different designs in one orbit stay separate shells,
            // since their coverage differs.
            var groups = new Dictionary<(double alt, double inc, double lon, double cap, double relief, double ping), (int count, double kg)>();
            foreach (var s in _satellites)
            {
                if (s.Kind != PayloadKind.Communications || !s.InService(nowUtc)) continue;
                var p = s.Performance;
                var key = (System.Math.Round(s.AltitudeKm / 10) * 10, System.Math.Round(s.InclinationDeg * 2) / 2,
                    s.IsGeostationary ? System.Math.Round(s.LongitudeDeg) : 0,
                    System.Math.Round(p.CapacityFactor, 4), System.Math.Round(p.ElevationReliefDeg, 2), System.Math.Round(p.LatencyBonus, 3));
                groups.TryGetValue(key, out var g);
                groups[key] = (g.count + s.Count, g.kg + s.MassKg * s.Count);
            }
            return groups.OrderBy(p => p.Key.alt).ThenBy(p => p.Key.inc).ThenBy(p => p.Key.lon).ThenBy(p => p.Key.cap)
                .Select(p => new Shell(p.Key.alt, p.Key.inc, p.Value.count, p.Value.kg / p.Value.count, p.Key.lon,
                    p.Key.cap, p.Key.relief, p.Key.ping)).ToList();
        }

        /// <summary>Number of the company's working satellites of a kind.</summary>
        public int SatelliteCount(PayloadKind kind, DateTime nowUtc) =>
            _satellites.Where(s => s.Kind == kind && s.InService(nowUtc)).Sum(s => s.Count);

        /// <summary>What the company's network gets from its satellites, technology and buildings.</summary>
        public PlayerNetworkSetup NetworkSetup(DateTime nowUtc) => new PlayerNetworkSetup
        {
            Shells = NetworkShells(nowUtc),
            QualityBonus = Facilities.NetworkQualityBonus,
            // Without its own ground stations the company rents gateways for half as much again; its own get cheaper with practice.
            GatewayCostMultiplier = 1.5 * Research.Effect(Tech.GroundStations, 2.0 / 3),
            WholesaleMultiplier = CommsIncomeMultiplier,
            CapacityMultiplier = Research.Effect(Tech.FrequencyReuse, 1.1) * StaffPayloadFactor,
            SupportCostMultiplier = Facilities.NetworkSupportMultiplier * Research.Effect(Tech.NetworkSoftware, 0.75),
            TerminalCostMultiplier = Research.Effect(Tech.UserTerminals, 0.6),
        };

        /// <summary>The company type's and the factory's boost to communications income, less a cut for rented ground time.</summary>
        public double CommsIncomeMultiplier =>
            FocusInfo.CommsIncomeMultiplier * Facilities.CommsIncomeMultiplier *
            (Research.Knows(Tech.GroundStations) ? 1 : SatelliteEconomics.RentedGroundShare);

        /// <summary>What the company knew on day one (real companies' rockets are priced for it).</summary>
        internal IReadOnlyCollection<string> StartingTech => _startingTech;

        /// <summary>Puts back a satellite and a launch from a saved game.</summary>
        public void RestoreSatellite(OwnedSatellite satellite) => _satellites.Add(satellite);
        public void RestoreLaunch(LaunchRecord record) => _launches.Add(record);

        /// <summary>Moves the books and research forward to the game time.</summary>
        public void Advance(DateTime nowUtc)
        {
            Finances.Advance(nowUtc);
            Research.Advance(nowUtc);
            Facilities.Advance(nowUtc);
            AdvanceProduction(nowUtc);
            AdvanceStaff(nowUtc);
            // New know-how (a satellite type, a bigger bus) may mean a first design to offer.
            if (Research.Version != _starterDesignsCheckedAt)
            {
                _starterDesignsCheckedAt = Research.Version;
                AddStarterDesigns();
            }
        }

        private int _starterDesignsCheckedAt = -1;

        public void SetResearchTeam(ResearchTeam team)
        {
            Research.Team = team;
            Finances.SetRecurringAmount(_researchSalaries, ResearchTeamInfo.CostPerMonthMillions(team));
        }

        /// <summary>Monthly spending on R&D programmes, on top of the research team.</summary>
        public double ResearchBudgetMillions => _programmes.MonthlyMillions;

        /// <summary>
        /// Sets the monthly R&D programmes budget. It adds science (with diminishing returns), and investors watch it:
        /// more R&D lifts the company's value, and a cut lowers it straight away.
        /// </summary>
        public void SetResearchBudget(double monthlyMillions) =>
            Finances.SetRecurringAmount(_programmes, System.Math.Max(0, System.Math.Round(monthlyMillions, 2)));

        /// <summary>Makers whose engines the company may use: its own (a real company), plus companies it has bought.</summary>
        public IReadOnlyCollection<string> EngineMakers => _engineMakers;

        /// <summary>Goes up when the company gains an engine maker.</summary>
        public int EngineMakersVersion { get; private set; }

        /// <summary>True if the company builds this maker's engines itself (it is that company, or bought it).</summary>
        public bool MakesEnginesOf(string maker) => maker != null && (maker == PresetId || _engineMakers.Contains(maker));

        public void AddEngineMaker(string maker)
        {
            if (!string.IsNullOrEmpty(maker) && _engineMakers.Add(maker)) EngineMakersVersion++;
        }

        /// <summary>Flights rockets the company took over had made before (by rocket name).</summary>
        public IReadOnlyDictionary<string, int> AcquiredHeritage => _heritage;

        public void AddHeritage(string rocketName, int flights)
        {
            if (string.IsNullOrEmpty(rocketName) || flights <= 0) return;
            _heritage[rocketName] = (_heritage.TryGetValue(rocketName, out int n) ? n : 0) + flights;
        }

        public bool CanAfford(double costMillions) => FundsMillions >= costMillions;

        public void Spend(double costMillions, LedgerCategory category = LedgerCategory.LaunchCosts, string note = null)
        {
            if (costMillions < 0) throw new ArgumentOutOfRangeException(nameof(costMillions));
            if (!CanAfford(costMillions)) throw new InvalidOperationException("Not enough funds.");
            Finances.Spend(category, costMillions, note);
        }

        public void Earn(double amountMillions, LedgerCategory category = LedgerCategory.ContractRevenue, string note = null)
        {
            if (amountMillions < 0) throw new ArgumentOutOfRangeException(nameof(amountMillions));
            Finances.Earn(category, amountMillions, note);
        }

        // ----- What the company can build ------------------------------------------------------------

        /// <summary>Own rockets need launch operations know-how; hired launches don't.</summary>
        public bool CanFlyOwnRockets => PresetId != null || Research.Knows(Tech.Telemetry);

        public int MaxStages => Research.Knows(Tech.Staging) ? RocketBlueprint.MaxStages : 2;

        /// <summary>Delta-v lost to gravity and drag on the way up, in m/s.</summary>
        public double AscentLossesMps =>
            LaunchBudget.DefaultAscentLossesMps - Research.Amount(Tech.AscentProfiles, 100) - Research.Amount(Tech.ThrottleRestart, 50) -
            Research.Amount(Tech.ClosedLoopGuidance, 50);

        /// <summary>Engines the company can put on a stage: generic ones it has researched, its own real engines, and engines it can buy.</summary>
        public IReadOnlyList<EngineModel> AvailableEngines
        {
            get
            {
                var list = new List<EngineModel>();
                foreach (var engine in EngineCatalog.All)
                {
                    bool own = MakesEnginesOf(engine.Maker);
                    bool researched = engine.Maker == null && Research.KnowsAll(TechTree.EngineRequirements(engine.Id));
                    // In a space-race game, makers' catalogues only hold the engines of the day.
                    bool onSale = engine.SoldToAll && (Era != GameEra.SpaceRace || Finances.NowUtc.Year >= TechHistory.EngineYear(engine.Id));
                    if (own || researched || onSale) list.Add(engine);
                }
                return list;
            }
        }

        /// <summary>Mass and cost modifiers from the company's technology and strengths, for its own rockets.</summary>
        public RocketTech RocketTech
        {
            get
            {
                if (_rocketTech != null && _rocketTechVersion == Research.Version && _rocketTechPriced == RealRocketsPricedIn &&
                    _rocketTechFacilities == Facilities.Version && _rocketTechMakers == EngineMakersVersion) return _rocketTech;
                _rocketTechMakers = EngineMakersVersion;
                _rocketTechPriced = RealRocketsPricedIn;
                _rocketTechFacilities = Facilities.Version;
                var info = FocusInfo;
                _rocketTechVersion = Research.Version;
                // A technology's effect now (with the company's expertise), and on day one (fully mastered) for real companies.
                System.Func<string, double, double> now = Research.Effect;
                System.Func<string, double, double> start = (id, factor) =>
                    _startingTech.Contains(id) ? 1 + (factor - 1) * (1 + ResearchState.MaxExpertiseBonus) : 1;
                bool priced = RealRocketsPricedIn;
                // The factory's lines and bays; real companies' rockets are already priced for the factory they start with.
                var factory = Facilities.Factory;
                var startFactory = priced ? Facilities.StartFactory : FactoryEffects.None;
                _rocketTech = new RocketTech
                {
                    TankMassMultiplier = TankMass(now) * factory.TankMass / (priced ? TankMass(start) * startFactory.TankMass : 1),
                    TankCostMultiplier = TankCost(now) * factory.TankCost / (priced ? TankCost(start) * startFactory.TankCost : 1),
                    EngineCostMultiplier = (priced ? 1 : info.EngineCostMultiplier) * factory.EngineCost / startFactory.EngineCost *
                                           EngineCost(now) / (priced ? EngineCost(start) : 1),
                    LaunchOperationsMultiplier = (priced ? 1 : info.LaunchOperationsMultiplier) *
                                                 now(Tech.RangeAutomation, 0.75) / (priced ? start(Tech.RangeAutomation, 0.75) : 1),
                    ProductionCostMultiplier = factory.Production / startFactory.Production *
                                               now(Tech.AutomatedProduction, 0.88) / (priced ? start(Tech.AutomatedProduction, 0.88) : 1),
                    StructureMassMultiplier = now(Tech.CompositeStructures, 0.7) / (priced ? start(Tech.CompositeStructures, 0.7) : 1),
                    IspMultiplier = Isp(now) / (priced ? Isp(start) : 1),
                    OwnEngineMakers = _engineMakers.Count > 0 ? _engineMakers.ToList() : null,
                };
                return _rocketTech;
            }
        }

        // Each takes a technology's effect: (id, factor when new) -> factor with expertise, 1 when not known.
        private static double TankMass(System.Func<string, double, double> effect) =>
            System.Math.Min(effect(Tech.CompositeTanks, 0.75), effect(Tech.AlLiTanks, 0.85)) * effect(Tech.DensifiedPropellants, 0.95);

        private static double TankCost(System.Func<string, double, double> effect) =>
            effect(Tech.SteelTanks, 0.7) * effect(Tech.FrictionStirWelding, 0.85);

        private static double EngineCost(System.Func<string, double, double> effect) =>
            effect(Tech.TurbopumpRefinements, 0.9) * effect(Tech.PrintedEngines, 0.8);

        private static double Isp(System.Func<string, double, double> effect) =>
            effect(Tech.StagedCombustion, 1.03) * effect(Tech.FullFlow, 1.04);

        /// <summary>Heaviest satellite the company can build, from its satellite bus knowledge.</summary>
        public double MaxSatelliteKg =>
            Research.Knows(Tech.LargeBus) ? 8_000 :
            Research.Knows(Tech.MediumBus) ? 3_000 :
            Research.Knows(Tech.SmallBus) ? 500 :
            Research.Knows(Tech.CubeSats) ? 50 : 0;

        /// <summary>Why the company can't fly this payload, or null if it can.</summary>
        public string PayloadProblem(PayloadKind kind, double massKg)
        {
            if (kind == PayloadKind.TestMass || kind == PayloadKind.Customer) return null;
            if (kind == PayloadKind.Communications && !Research.Knows(Tech.Comms))
                return "Research Communications payloads to build communications satellites.";
            if (kind == PayloadKind.EarthImaging && !Research.Knows(Tech.Imaging))
                return "Research Imaging and weather payloads to build imaging satellites.";
            double max = MaxSatelliteKg;
            if (massKg > max)
            {
                return max <= 0
                    ? "Research CubeSats to build satellites."
                    : $"Your satellite bus tops out at {max:N0} kg. Research a bigger bus.";
            }
            return null;
        }

        public double SatelliteCostMillions(PayloadKind kind, double massKg) =>
            SatelliteEconomics.BuildCostMillions(kind, massKg) * (kind == PayloadKind.TestMass ? 1 : FocusInfo.SatelliteCostMultiplier *
                Facilities.SatelliteCostMultiplier * Research.Effect(Tech.SatelliteProductionLine, 0.85) * WorldCostFactor * StaffSatelliteCostFactor);

        /// <summary>How much more building rockets and satellites costs because of what's happening in the world (parts shortages): 1 is normal.</summary>
        public double WorldCostFactor { get; set; } = 1;

        /// <summary>
        /// Satellites lost in orbit (a solar storm): the rest of the group keeps flying, and the lost share of its value is written off.
        /// </summary>
        public void LoseSatellites(OwnedSatellite group, int lost, DateTime nowUtc, string cause)
        {
            int index = _satellites.IndexOf(group);
            if (index < 0 || lost <= 0) return;
            lost = System.Math.Min(lost, group.Count);
            var asset = Finances.Assets.FirstOrDefault(a => a.Kind == AssetKind.Satellite && !a.IsRetired && a.Name == group.Name &&
                                                            System.Math.Abs((a.AcquiredUtc - group.LaunchUtc).TotalDays) < 3);
            Finances.ImpairAsset(asset, lost / (double)group.Count, $"{cause}: {lost} \u00d7 {group.Name} lost");
            if (lost >= group.Count) _satellites.RemoveAt(index);
            else
            {
                _satellites[index] = new OwnedSatellite(group.Name, group.Kind, group.MassKg, group.LaunchUtc, group.Count - lost,
                    group.AltitudeKm, group.InclinationDeg, group.LongitudeDeg, group.Performance, group.DesignName);
            }
            SatellitesVersion++;
        }

        /// <summary>Goes up when satellites are launched or lost.</summary>
        public int SatellitesVersion { get; private set; }

        /// <summary>Building several identical satellites at once: each costs less the more there are.</summary>
        public double SatelliteBatchCostMillions(PayloadKind kind, double massEachKg, int count) =>
            count <= 1 ? SatelliteCostMillions(kind, massEachKg) : SatelliteCostMillions(kind, massEachKg) * count * SatelliteEconomics.BatchFactor(count);

        /// <summary>Why the company's own rocket can't fly from this site right now, or null if it can.</summary>
        public string OwnLaunchProblem(LaunchSite site, double liftoffKg, DateTime nowUtc)
        {
            if (!CanFlyOwnRockets) return "Your company can fly its own rockets once it researches Telemetry and range safety.";
            var factory = Facilities.Get(FacilityKind.RocketFactory);
            if (factory.WorkingLevel <= 0)
            {
                return factory.Level > 0
                    ? $"Your rocket factory is out of service ({factory.Condition:0}%). Repair it in Facilities."
                    : "You need a rocket factory to build your own rockets. Build one in Facilities.";
            }
            return Facilities.PadProblem(site, liftoffKg, nowUtc);
        }

        /// <summary>
        /// Monthly income a new imaging satellite earns selling pictures and data, with the company's strengths and ground
        /// network. Communications satellites earn through the company's network instead (see <see cref="Network.ConnectivityMarket"/>):
        /// its subscribers, and spare capacity sold in bulk.
        /// </summary>
        public double SatelliteIncomeMillions(PayloadKind kind, double massKg)
        {
            if (kind != PayloadKind.EarthImaging) return 0;
            double income = SatelliteEconomics.MonthlyRevenueMillions(kind, massKg);
            if (income <= 0) return 0;
            income *= FocusInfo.ImagingIncomeMultiplier * Research.Effect(Tech.ImageryAnalytics, 1.2);
            if (!Research.Knows(Tech.GroundStations)) income *= SatelliteEconomics.RentedGroundShare;
            income *= StaffPayloadFactor;
            return income;
        }

        // ----- Reliability ----------------------------------------------------------------------------

        /// <summary>Flights of a design so far: the company's own, plus a real rocket's record before the game started.</summary>
        public int FlightsOf(RocketBlueprint rocket)
        {
            if (rocket == null) return 0;
            int flights = CompanyPresets.HeritageFlights(PresetId, rocket.Name) +
                          (_heritage.TryGetValue(rocket.Name ?? "", out int bought) ? bought : 0);
            foreach (var l in _launches)
            {
                if (l.OwnRocket && l.RocketName == rocket.Name) flights++;
            }
            return flights;
        }

        /// <summary>The company's quality work and know-how: the failure chance of its own rockets is multiplied by this.</summary>
        public double FailureMultiplier =>
            Facilities.LaunchFailureMultiplier * Research.Effect(Tech.AscentProfiles, 0.9) * Research.Effect(Tech.ThrottleRestart, 0.8) *
            Research.Effect(Tech.FaultTolerantAvionics, 0.85) * StaffFailureFactor;

        /// <summary>Chance the rocket's next launch fails.</summary>
        public double FailureChance(RocketBlueprint rocket) =>
            rocket.IsHired ? LaunchReliability.HiredFailureChance : LaunchReliability.FailureChance(rocket, FlightsOf(rocket), FailureMultiplier);

        /// <summary>Chance the rocket's next launch reaches orbit, 0 to 1.</summary>
        public double Reliability(RocketBlueprint rocket) => 1 - FailureChance(rocket);

        /// <summary>
        /// Decides how the next launch of a rocket goes. The dice depend on the game and the flight number, so loading a
        /// save and flying the same flight again gives the same result.
        /// </summary>
        public LaunchOutcome RollLaunch(RocketBlueprint rocket)
        {
            unchecked
            {
                int seed = Finances.Seed * 7919 + (_launches.Count + 1) * 104729;
                foreach (char ch in rocket.Name ?? "") seed = seed * 31 + ch;
                return LaunchReliability.Roll(new Random(seed), rocket, FailureChance(rocket));
            }
        }

        /// <summary>
        /// A number from 0 to 1 that decides whether the launch escape system saves the crew of the flight just recorded, if its
        /// rocket fails. Like the launch, it depends on the game and the flight number.
        /// </summary>
        public double CrewEscapeRoll()
        {
            unchecked
            {
                return new Random(Finances.Seed * 4253 + _launches.Count * 7717).NextDouble();
            }
        }

        // ----- Satellite designs ----------------------------------------------------------------------

        private readonly List<SatelliteDesign> _satelliteDesigns = new List<SatelliteDesign>();

        /// <summary>The company's satellite designs, newest last.</summary>
        public IReadOnlyList<SatelliteDesign> SatelliteDesigns => _satelliteDesigns;

        /// <summary>Bumped when a design is added or removed.</summary>
        public int SatelliteDesignsVersion { get; private set; }

        public void AddSatelliteDesign(SatelliteDesign design)
        {
            if (design == null || _satelliteDesigns.Contains(design)) return;
            _satelliteDesigns.Add(design);
            SatelliteDesignsVersion++;
        }

        /// <summary>Deletes a design, unless satellites of it are built or on order.</summary>
        public void RemoveSatelliteDesign(SatelliteDesign design)
        {
            if (design == null || SatellitesTiedTo(design) > 0) return;
            if (_satelliteDesigns.Remove(design)) SatelliteDesignsVersion++;
        }

        /// <summary>
        /// A first design for each kind of satellite the company knows how to build, so there is always one to fly:
        /// basic parts, sized to the bus. Called when research completes and when a game starts.
        /// </summary>
        public void AddStarterDesigns()
        {
            string prefix = (Name ?? "").Split(' ')[0];
            foreach (var kind in new[] { PayloadKind.Communications, PayloadKind.EarthImaging })
            {
                if (PayloadProblem(kind, 1) != null || _satelliteDesigns.Any(d => d.Kind == kind)) continue;
                double kg = System.Math.Min(MaxSatelliteKg, kind == PayloadKind.Communications ? 300 : 200);
                AddSatelliteDesign(new SatelliteDesign(kind == PayloadKind.Communications ? $"{prefix} Comsat" : $"{prefix} Imager", kind, kg));
            }
        }

        /// <summary>Why the company can't build satellites of this design and mass, or null if it can.</summary>
        public string DesignProblem(SatelliteDesign design, double massKg)
        {
            string problem = PayloadProblem(design.Kind, massKg);
            if (problem != null) return problem;
            var missing = design.MissingPart(Research);
            if (missing != null) return $"{design.Name} uses {missing.Name}: research {TechTree.Get(missing.Requires).Name} first.";
            return null;
        }

        /// <summary>
        /// How satellites of a design would do if built now at this altitude: the parts, made better by the company's expertise
        /// with each part's technology, and its longer-life technologies.
        /// </summary>
        public SatellitePerformance DesignPerformance(SatelliteDesign design, double altitudeKm)
        {
            var p = design.Performance(altitudeKm, Research.ExpertiseOf);
            double life = Research.Effect(Tech.CollisionAvoidance, 1.1) * Research.Effect(Tech.OrbitalServicing, 1.2);
            return life == 1 ? p : p.WithLife(p.LifeYears * life);
        }

        /// <summary>One satellite of a design, built alone.</summary>
        public double DesignUnitCostMillions(SatelliteDesign design, double massKg = -1) =>
            SatelliteCostMillions(design.Kind, massKg >= 0 ? massKg : design.MassKg) * DesignPerformance(design, OwnedSatellite.DefaultAltitudeKm).CostFactor;

        /// <summary><paramref name="count"/> satellites of a design built together.</summary>
        public double DesignCostMillions(SatelliteDesign design, int count, double massKg = -1) =>
            DesignUnitCostMillions(design, massKg) * System.Math.Max(1, count) * SatelliteEconomics.BatchFactor(count);

        /// <summary>Monthly income of one imaging satellite of a design (communications satellites earn through the network).</summary>
        public double DesignIncomeMillions(SatelliteDesign design) =>
            SatelliteIncomeMillions(design.Kind, design.MassKg) * DesignPerformance(design, OwnedSatellite.DefaultAltitudeKm).IncomeFactor;

        /// <summary>Rocket plus building the payload it carries (<paramref name="count"/> identical satellites sharing the mass).</summary>
        public double LaunchTotalMillions(double rocketCostMillions, PayloadKind kind, double payloadKg, int count = 1) =>
            rocketCostMillions + PayloadCostMillions(kind, payloadKg, count);

        /// <summary>Building the payload: <paramref name="count"/> identical satellites sharing <paramref name="payloadKg"/>.</summary>
        public double PayloadCostMillions(PayloadKind kind, double payloadKg, int count = 1) =>
            kind == PayloadKind.Customer || kind == PayloadKind.TestMass || count <= 1
                ? SatelliteCostMillions(kind, payloadKg)
                : SatelliteBatchCostMillions(kind, payloadKg / count, count);

        /// <summary>
        /// Pays for a launch and the payload it carries, and records it. A satellite goes on the balance sheet as an
        /// asset and earns service income; a test mass is simply a cost. Every flight adds science.
        /// </summary>
        /// <param name="ownRocket">The company's own rocket: it needs a working factory and a free pad at the site, and wears the pad.</param>
        /// <param name="outcome">How the launch goes (see <see cref="RollLaunch"/>); a success when null. A failed launch loses
        /// the rocket and its payload and earns only half the science.</param>
        /// <param name="count">Identical satellites sharing the payload mass (a batch for a constellation).</param>
        /// <param name="design">The satellite design the payload is built to (its kind wins over <paramref name="kind"/>), or null for a
        /// basic satellite of that kind.</param>
        /// <param name="rocket">The design that flew, so a recovered booster can be tracked; null for none.</param>
        /// <param name="payloadCostMillions">What the payload costs when the company doesn't build it as a satellite or test mass
        /// (a crew capsule's flight: refurbishing it, training, mission control); null to work it out from the payload.</param>
        public LaunchRecord RecordLaunch(LaunchPlan plan, string rocketName, string payloadName, double rocketCostMillions,
            PayloadKind kind = PayloadKind.TestMass, bool ownRocket = false, LaunchOutcome outcome = null, int count = 1,
            SatelliteDesign design = null, RocketBlueprint rocket = null, double? payloadCostMillions = null)
        {
            outcome = outcome ?? LaunchOutcome.Success;
            if (design != null) kind = design.Kind;
            if (kind == PayloadKind.TestMass || kind == PayloadKind.Customer || count < 1) count = 1;
            double eachKg = plan.PayloadKg / count;
            if (!plan.CanReachOrbit) throw new InvalidOperationException(plan.Problem);
            if (ownRocket)
            {
                string padProblem = OwnLaunchProblem(plan.Site, plan.Rocket.WetMassKg + plan.PayloadKg, plan.LaunchUtc);
                if (padProblem != null) throw new InvalidOperationException(padProblem);
            }
            string problem = design != null ? DesignProblem(design, eachKg) : PayloadProblem(kind, eachKg);
            if (problem != null) throw new InvalidOperationException(problem);
            // A design's satellites have to be built first: they come out of storage, already paid for.
            if (design != null && StoredCount(design) < count)
                throw new InvalidOperationException($"Only {StoredCount(design)} {design.Name} built and ready. Build or buy more first.");
            var performance = design != null ? DesignPerformance(design, plan.Target.AltitudeM / 1000) : SatellitePerformance.Standard;
            double cashNeeded = rocketCostMillions + (payloadCostMillions ?? (design != null ? 0 : PayloadCostMillions(kind, plan.PayloadKg, count)));
            if (!CanAfford(cashNeeded)) throw new InvalidOperationException("Not enough funds.");

            Advance(plan.LaunchUtc);
            double stored = design != null ? TakeFromStorage(design, count) : 0;
            double total = cashNeeded + stored;
            if (design != null)
            {
                if (outcome.Succeeded)
                {
                    Finances.PutInService(payloadName, AssetKind.Satellite, stored, cashNeeded, performance.LifeYears,
                        SatelliteIncomeMillions(kind, eachKg) * performance.IncomeFactor * count);
                    _satellites.Add(new OwnedSatellite(payloadName, kind, eachKg, plan.LaunchUtc, count,
                        plan.Target.AltitudeM / 1000, plan.Target.InclinationDeg, 0, performance, design.Name));
                }
                else
                {
                    Finances.Spend(LedgerCategory.LaunchCosts, cashNeeded, $"{rocketName}: {payloadName} (lost)");
                    Finances.WriteOffInventory(stored, $"{count} \u00d7 {design.Name} lost with {rocketName}");
                }
            }
            else if (!outcome.Succeeded)
            {
                Finances.Spend(LedgerCategory.LaunchCosts, total, $"{rocketName}: {payloadName} (lost)");
            }
            else if (kind == PayloadKind.Customer)
            {
                Finances.Spend(LedgerCategory.LaunchCosts, total, $"{rocketName}: {payloadName}");
            }
            else if (kind != PayloadKind.TestMass && plan.PayloadKg > 0)
            {
                Finances.BuyAsset(payloadName, AssetKind.Satellite, total, performance.LifeYears,
                    SatelliteIncomeMillions(kind, eachKg) * performance.IncomeFactor * count);
                _satellites.Add(new OwnedSatellite(payloadName, kind, eachKg, plan.LaunchUtc, count,
                    plan.Target.AltitudeM / 1000, plan.Target.InclinationDeg, 0, performance, design?.Name));
            }
            else
            {
                Finances.Spend(LedgerCategory.LaunchCosts, total, $"{rocketName}: {payloadName}");
            }
            // Flying teaches: the rocket techs get a little practice from every own launch, the satellite techs from every satellite.
            if (ownRocket)
            {
                Research.Practise(TechBranch.Propulsion, PracticePerLaunchMonths);
                Research.Practise(TechBranch.Structures, PracticePerLaunchMonths);
                Research.Practise(TechBranch.Guidance, PracticePerLaunchMonths);
            }
            if (kind == PayloadKind.Communications || kind == PayloadKind.EarthImaging)
            {
                Research.Practise(TechBranch.Satellites, PracticePerLaunchMonths);
                Research.Practise(TechBranch.Payloads, PracticePerLaunchMonths);
            }
            if (outcome.Succeeded)
            {
                Finances.MarketPremiumMillions += CompanyFinances.TrackRecordPerLaunchMillions;
                Research.AddScience(FocusInfo.SciencePerLaunch + (!_launches.Any(l => l.Success) ? FirstOrbitScience : 0));
            }
            else
            {
                // Investors mark the company down; engineers learn from what broke.
                Finances.MarketPremiumMillions = System.Math.Max(0, Finances.MarketPremiumMillions - 2 * CompanyFinances.TrackRecordPerLaunchMillions);
                Research.AddScience(FocusInfo.SciencePerLaunch / 2);
            }

            // A recovered booster flies back; it may not make it.
            var (boosterSerial, boosterFlight, landed) = ownRocket ? FlyBooster(rocket, outcome) : (0, 0, (bool?)null);
            if (landed == true && !_launches.Any(l => l.BoosterLanded == true)) Research.AddScience(FirstLandingScience);

            var record = new LaunchRecord(_launches.Count + 1, rocketName, plan.Site.Name, payloadName, plan.LaunchUtc,
                total, outcome.Succeeded, outcome.Cause, ownRocket, boosterSerial, boosterFlight, landed);
            _launches.Add(record);
            if (ownRocket) Facilities.UsePad(plan.Site, plan.LaunchUtc, failed: !outcome.Succeeded);
            return record;
        }
    }
}
