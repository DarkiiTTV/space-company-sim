using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.Time;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    public enum GameState
    {
        /// <summary>Title screen and new-company setup.</summary>
        Menu,
        Playing,
    }

    /// <summary>
    /// Root of the globe prototype: owns the game clock, spawns launch sites and satellites
    /// on the globe, and handles selection.
    /// </summary>
    public sealed class SpaceCompanyGame : MonoBehaviour
    {
        [SerializeField] private GlobeCameraController globeCamera;
        [SerializeField] private SunLight sun;
        [SerializeField] private int startYear = 2027;
        [SerializeField] private string companyName = "New Horizon Launch Co.";
        [SerializeField] private double startingFundsMillions = 250;

        private static readonly Color SiteColor = new Color(1f, 0.62f, 0.15f);
        private static readonly Color[] SatelliteColors =
        {
            new Color(0.35f, 0.85f, 1f),
            new Color(0.55f, 1f, 0.55f),
            new Color(1f, 0.5f, 0.85f),
            new Color(1f, 0.95f, 0.4f),
        };

        private static readonly Color CompanySatelliteColor = new Color(1f, 0.82f, 0.3f);
        private static readonly Color ClientSatelliteColor = new Color(0.75f, 0.9f, 1f);
        private static readonly Color CrewCapsuleColor = new Color(0.55f, 1f, 0.7f);

        private static readonly Color GroundStationColor = new Color(0.3f, 1f, 0.85f);
        private static readonly Color GroundSiteChoiceColor = new Color(0.55f, 0.62f, 0.7f);

        private readonly List<GlobeMarker> _siteMarkers = new List<GlobeMarker>();
        /// <summary>Every place a ground station can go: the company's own stations bright, the rest shown while choosing.</summary>
        private readonly Dictionary<string, GlobeMarker> _groundMarkers = new Dictionary<string, GlobeMarker>();
        private string _groundMarkersKey;
        private readonly List<OrbitView> _orbitViews = new List<OrbitView>();
        private readonly List<AscentView> _ascents = new List<AscentView>();
        private readonly Dictionary<AscentView, LaunchRecord> _ascentBoosters = new Dictionary<AscentView, LaunchRecord>();
        /// <summary>Crewed flights on their way up (or, for a hop, up and back down).</summary>
        private readonly Dictionary<AscentView, CrewFlightResult> _crewAscents = new Dictionary<AscentView, CrewFlightResult>();
        /// <summary>Capsules in orbit with people aboard, and when they come home. Not saved: the flight is booked at launch.</summary>
        private readonly Dictionary<OrbitView, (CrewFlightResult flight, DateTime returnUtc)> _capsules =
            new Dictionary<OrbitView, (CrewFlightResult, DateTime)>();

        /// <summary>How far through the climb a recovered booster is back on the ground (it lands while the upper stage still burns).</summary>
        private const double BoosterReturnProgress = 0.55;
        private readonly Dictionary<AscentView, string> _ascentOwners = new Dictionary<AscentView, string>();
        private readonly List<RocketBlueprint> _blueprints = new List<RocketBlueprint>();
        private List<RocketBlueprint> _hired = LaunchMarket.Vehicles();
        private readonly List<RocketBlueprint> _launchVehicles = new List<RocketBlueprint>();
        private readonly HashSet<OrbitView> _demoViews = new HashSet<OrbitView>();
        private readonly List<OrbitView> _demoOrder = new List<OrbitView>();
        private int _eraVisibilityMonth = -1;
        private Transform _satellitesRoot;
        private Vector2 _pressPosition;
        private BordersView _borders;
        private GlobeMarker _headquarters;
        private Texture2D _logoTexture;
        private Texture2D _lockupTexture;
        private Vector2 _countryCursor = new Vector2(float.NaN, float.NaN);

        public GameState State { get; private set; } = GameState.Menu;
        public GameClock Clock { get; private set; }
        public Company Company { get; private set; }

        /// <summary>Contracts and rival companies (null until a company is founded).</summary>
        public ContractMarket Market { get; private set; }

        /// <summary>The company's logo as a texture (null until a company is founded).</summary>
        public Texture2D LogoTexture => State == GameState.Playing ? _logoTexture : null;

        /// <summary>The logo with the company name, as designed (null until a company is founded).</summary>
        public Texture2D LockupTexture => State == GameState.Playing ? _lockupTexture : null;

        /// <summary>Raised when the player clicks the ground (not a marker or the interface). Used to place the HQ.</summary>
        public event Action<GeodeticPosition> GroundClicked;

        /// <summary>Raised once the player has founded their company (or loaded a saved game) and the game starts.</summary>
        public event Action CompanyFounded;

        /// <summary>Goes up each time a game starts or is loaded, so views know to drop what they showed.</summary>
        public int Session { get; private set; }

        /// <summary>True when the running game came from a save file.</summary>
        public bool StartedFromSave { get; private set; }

        /// <summary>The name the game was last saved or loaded under, or null.</summary>
        public string SaveName { get; private set; }

        /// <summary>Raised after the game is saved, with the save's name (not for autosaves).</summary>
        public event Action<string> Saved;

        public BordersView Borders => _borders;

        /// <summary>The headquarters marker on the globe, if placed.</summary>
        public GlobeMarker HeadquartersMarker => _headquarters;

        /// <summary>The player's rocket designs. Edited in the Hangar.</summary>
        public List<RocketBlueprint> Blueprints => _blueprints;

        /// <summary>Rockets other companies sell launches on (not those of companies the player has bought).</summary>
        public IReadOnlyList<RocketBlueprint> HiredVehicles
        {
            get
            {
                _hiredNow.Clear();
                foreach (var h in _hired)
                {
                    if (Market == null || !Market.Owns(h.Provider)) _hiredNow.Add(h);
                }
                return _hiredNow;
            }
        }

        private readonly List<RocketBlueprint> _hiredNow = new List<RocketBlueprint>();

        /// <summary>
        /// Everything the company can launch on right now: its own designs (once it knows how to fly them)
        /// followed by hired rockets.
        /// </summary>
        public IReadOnlyList<RocketBlueprint> LaunchVehicles
        {
            get
            {
                _launchVehicles.Clear();
                if (Company.CanFlyOwnRockets) _launchVehicles.AddRange(_blueprints);
                _launchVehicles.AddRange(HiredVehicles);
                return _launchVehicles;
            }
        }

        private RocketBlueprint _activeBlueprint;

        /// <summary>The rocket used for quick performance figures in the site panel.</summary>
        public RocketBlueprint ActiveBlueprint
        {
            get
            {
                var vehicles = LaunchVehicles;
                if (_activeBlueprint == null || !Contains(vehicles, _activeBlueprint))
                {
                    _activeBlueprint = vehicles.Count > 0 ? vehicles[0] : null;
                }
                return _activeBlueprint;
            }
            set => _activeBlueprint = value;
        }

        /// <summary>Raised when a research project finishes.</summary>
        public event Action<TechNode> ResearchCompleted;

        public IReadOnlyList<AscentView> Ascents => _ascents;

        /// <summary>Raised when a payload reaches orbit.</summary>
        /// <summary>A recovered booster flew: it landed, or was lost (see <see cref="LaunchRecord.BoosterLanded"/>).</summary>
        public event Action<LaunchRecord> BoosterFlown;

        /// <summary>A crewed capsule reached orbit; it comes home after its mission.</summary>
        public event Action<CrewFlightResult> CrewInOrbit;

        /// <summary>A crewed flight is over: the capsule landed, the crew escaped a failing rocket, or the crew was lost.</summary>
        public event Action<CrewFlightResult> CrewFlightEnded;

        public event Action<SatelliteInfo> SatelliteDeployed;

        /// <summary>A rocket was lost on the way up: flight name, payload, the client it flew for (null for your own), what went wrong.</summary>
        public event Action<string, string, string, string> LaunchFailed;
        public LaunchSite SelectedSite { get; private set; }
        public OrbitView SelectedSatellite { get; private set; }
        public IReadOnlyList<GlobeMarker> SiteMarkers => _siteMarkers;
        public IReadOnlyList<OrbitView> OrbitViews => _orbitViews;
        public GlobeCameraController GlobeCamera => globeCamera;

        /// <summary>Stars, Milky Way, Sun, Moon and planets behind the globe, and the atmosphere's glow.</summary>
        public SkyView Sky { get; private set; }

        /// <summary>The background music.</summary>
        public MusicPlayer Music { get; private set; }

        /// <summary>Point on the globe under the mouse, if any.</summary>
        public GeodeticPosition? CursorPosition { get; private set; }

        /// <summary>Country under the mouse, if any.</summary>
        public Country CursorCountry { get; private set; }

        /// <summary>The site, satellite or rocket marker under the mouse, if any.</summary>
        public GlobeMarker HoveredMarker { get; private set; }

        public void Configure(GlobeCameraController cameraController, SunLight sunLight)
        {
            globeCamera = cameraController;
            sun = sunLight;
        }

        private void Awake()
        {
            Clock = new GameClock(new DateTime(startYear, 1, 1, 9, 0, 0, DateTimeKind.Utc));
            Company = new Company(companyName, startingFundsMillions);
            if (!Clock.IsPaused) Clock.TogglePause(); // time starts when the company is founded
            if (globeCamera == null) globeCamera = FindFirstObjectByType<GlobeCameraController>();
            if (sun == null) sun = FindFirstObjectByType<SunLight>();
        }

        private void Start()
        {
            Sky = SkyView.Create(this);
            Music = MusicPlayer.Create(this);

            var sitesRoot = new GameObject("Launch sites").transform;
            sitesRoot.SetParent(transform, false);
            foreach (var site in LaunchSiteCatalog.All)
            {
                var marker = GlobeMarker.Create(site.Name, SiteColor, sitesRoot);
                marker.EcefPosition = Wgs84.ToEcef(new GeodeticPosition(site.Position.LatitudeDeg, site.Position.LongitudeDeg, 2_000));
                marker.Payload = site;
                _siteMarkers.Add(marker);
            }

            var groundRoot = new GameObject("Ground stations").transform;
            groundRoot.SetParent(transform, false);
            foreach (var site in GroundSites.All)
            {
                var marker = GlobeMarker.Create(site.Name, GroundSiteChoiceColor, groundRoot, 0.009f);
                marker.EcefPosition = Wgs84.ToEcef(new GeodeticPosition(site.Position.LatitudeDeg, site.Position.LongitudeDeg, 1_500));
                marker.Payload = site;
                marker.gameObject.SetActive(false);
                _groundMarkers[site.Id] = marker;
            }

            _borders = BordersView.Create(transform);
            if (globeCamera != null) globeCamera.IdleSpinDegPerSecond = 2;

            _satellitesRoot = new GameObject("Satellites").transform;
            _satellitesRoot.SetParent(transform, false);
            var satellites = SatelliteCatalog.Demo(Clock.StartUtc);
            for (int i = 0; i < satellites.Count; i++)
            {
                var view = OrbitView.Create(satellites[i], SatelliteColors[i % SatelliteColors.Length], _satellitesRoot);
                _orbitViews.Add(view);
                _demoViews.Add(view);
                _demoOrder.Add(view);
            }
        }

        /// <summary>Plans a launch of <paramref name="blueprint"/> from a site, right now.</summary>
        public LaunchPlan PlanLaunch(LaunchSite site, RocketBlueprint blueprint, double payloadKg, LaunchTarget target)
        {
            if (!blueprint.IsHired) blueprint.Tech = Company.RocketTech;
            return LaunchPlanner.Plan(site, blueprint.ToDesign(), payloadKg, target, Clock.NowUtc, AscentLossesFor(blueprint));
        }

        /// <summary>Hired rockets fly their provider's ascent; the company's own know-how only helps its own rockets.</summary>
        public double AscentLossesFor(RocketBlueprint blueprint) =>
            blueprint == null || blueprint.IsHired ? LaunchBudget.DefaultAscentLossesMps : Company.AscentLossesMps;

        /// <summary>Pays for and starts a launch. The payload appears in orbit when the ascent finishes.</summary>
        /// <param name="contract">A won launch contract this flight carries, or null for the company's own payload.</param>
        /// <param name="count">How many of the company's own satellites share the flight (the plan's payload is their total mass).</param>
        public AscentView Launch(LaunchPlan plan, RocketBlueprint blueprint, string payloadName, PayloadKind kind,
            ClientContract contract = null, int count = 1, Core.Spacecraft.SatelliteDesign design = null)
        {
            // Re-plan for this exact moment: the orbit's orientation depends on launch time.
            plan = LaunchPlanner.Plan(plan.Site, plan.Rocket, plan.PayloadKg, plan.Target, Clock.NowUtc, AscentLossesFor(blueprint));
            if (contract != null)
            {
                kind = PayloadKind.Customer;
                design = null;
            }
            if (design != null) kind = design.Kind;
            if (kind == PayloadKind.TestMass || kind == PayloadKind.Customer || count < 1) count = 1;
            // The dice are rolled now; the rocket is lost on screen when it gets that far.
            var outcome = Company.RollLaunch(blueprint);
            var record = Company.RecordLaunch(plan, blueprint.Name, payloadName, Company.FlightCostMillions(blueprint), kind,
                ownRocket: !blueprint.IsHired, outcome, count, design, blueprint);
            // A hired launch pays the company that flies it; bought engines pay their maker.
            Market?.RecordPlayerFlight(blueprint, outcome.Succeeded, Clock.NowUtc);
            if (contract != null)
            {
                if (outcome.Succeeded) Market.CompletePlayerContract(contract, Clock.NowUtc);
                else Market.FailPlayerContract(contract, Clock.NowUtc);
            }
            else
            {
                Market?.RecordOwnLaunch(outcome.Succeeded);
            }
            // New satellites change what the network can carry; the network panel shows it at once.
            if (kind == PayloadKind.Communications && outcome.Succeeded) Market?.RecomputeNetwork();
            string flightName = $"{blueprint.Name} flight {record.FlightNumber}";
            string shownName = count > 1 ? $"{payloadName} (×{count})" : payloadName;
            var view = AscentView.Create(plan, flightName, shownName, _satellitesRoot, outcome);
            _ascents.Add(view);
            _ascentOwners[view] = contract != null ? contract.ClientName : Company.Name;
            // The booster's fate is told when it gets back, a few minutes into the flight.
            if (record.BoosterLanded != null && outcome.FailedStage != 1) _ascentBoosters[view] = record;

            // Slow time down while the rocket climbs so it can be watched; the speed buttons skip it.
            _skipLaunchWatch = false;
            if (Clock.IsPaused) Clock.TogglePause();
            if (globeCamera != null)
            {
                globeCamera.FlyTo(plan.Site.Position.LatitudeDeg, plan.Site.Position.LongitudeDeg, 4_000_000);
            }
            return view;
        }

        /// <summary>
        /// Pays for the rocket and launches a servicer the company has built (it was paid for when ordered). It goes to work in the
        /// orbit it reaches, or is lost with the rocket.
        /// </summary>
        public AscentView LaunchServicer(LaunchPlan plan, RocketBlueprint blueprint, Servicer servicer)
        {
            plan = LaunchPlanner.Plan(plan.Site, plan.Rocket, plan.PayloadKg, plan.Target, Clock.NowUtc, AscentLossesFor(blueprint));
            double altitudeKm = plan.Target.AltitudeM / 1000;
            string problem = Market?.ServicerLaunchProblem(servicer, altitudeKm) ?? "No market.";
            if (problem != null) throw new InvalidOperationException(problem);
            var outcome = Company.RollLaunch(blueprint);
            string payloadName = $"{servicer.Info.Name} {servicer.Name}";
            var record = Company.RecordLaunch(plan, blueprint.Name, payloadName, Company.FlightCostMillions(blueprint), PayloadKind.TestMass,
                ownRocket: !blueprint.IsHired, outcome, 1, null, blueprint, 0);
            Market.RecordPlayerFlight(blueprint, outcome.Succeeded, Clock.NowUtc);
            Market.RecordOwnLaunch(outcome.Succeeded);
            Market.ServicerLaunched(servicer, outcome.Succeeded, altitudeKm, plan.Target.InclinationDeg, Clock.NowUtc);

            string flightName = $"{blueprint.Name} flight {record.FlightNumber}";
            var view = AscentView.Create(plan, flightName, servicer.Name, _satellitesRoot, outcome);
            _ascents.Add(view);
            _ascentOwners[view] = Company.Name;
            if (record.BoosterLanded != null && outcome.FailedStage != 1) _ascentBoosters[view] = record;
            _skipLaunchWatch = false;
            if (Clock.IsPaused) Clock.TogglePause();
            if (globeCamera != null) globeCamera.FlyTo(plan.Site.Position.LatitudeDeg, plan.Site.Position.LongitudeDeg, 4_000_000);
            return view;
        }

        /// <summary>Takes one of the company's own satellites off the globe (a servicer that has finished its work).</summary>
        public void RemoveCompanySatellite(string name)
        {
            for (int i = _orbitViews.Count - 1; i >= 0; i--)
            {
                var view = _orbitViews[i];
                if (_demoViews.Contains(view) || view.Satellite.Name != name || view.Satellite.Owner != Company?.Name) continue;
                if (SelectedSatellite == view) SelectSatellite(null);
                _orbitViews.RemoveAt(i);
                Destroy(view.gameObject);
            }
        }

        /// <summary>Ground station dots on the globe that are showing.</summary>
        public IEnumerable<GlobeMarker> GroundMarkers => _groundMarkers.Values.Where(m => m.gameObject.activeSelf);

        /// <summary>Show every place a ground station could go (while the player is choosing one), not just the company's own.</summary>
        public bool ShowGroundSiteChoices { get; set; }

        /// <summary>The company's ground stations on the globe, and the other sites while choosing.</summary>
        private void RefreshGroundMarkers()
        {
            var market = State == GameState.Playing ? Market : null;
            string key = market == null ? "none" : $"{Session}|{market.GroundVersion}|{ShowGroundSiteChoices}";
            if (key == _groundMarkersKey) return;
            _groundMarkersKey = key;
            foreach (var pair in _groundMarkers)
            {
                var station = market?.StationAt(pair.Key);
                bool show = market != null && (station != null || ShowGroundSiteChoices);
                if (pair.Value.gameObject.activeSelf != show) pair.Value.gameObject.SetActive(show);
                if (!show) continue;
                pair.Value.SetColor(station != null ? GroundStationColor : GroundSiteChoiceColor);
                pair.Value.Label = station != null ? $"{station.Name} ground station ({station.Antennas} antennas)" : $"{pair.Value.name}: free site";
            }
        }

        /// <summary>Plans a crewed flight (or a test flight of its capsule) on one of the company's rockets from a site, right now.</summary>
        public LaunchPlan PlanCrewFlight(LaunchSite site, RocketBlueprint blueprint, CrewMissionInfo mission)
        {
            if (!blueprint.IsHired) blueprint.Tech = Company.RocketTech;
            if (mission.IsSuborbital)
            {
                return LaunchPlanner.PlanSuborbital(site, blueprint.ToDesign(), mission.CapsuleKg, mission.AltitudeKm * 1000, Clock.NowUtc,
                    AscentLossesFor(blueprint));
            }
            return LaunchPlanner.Plan(site, blueprint.ToDesign(), mission.CapsuleKg, CrewTarget(site, mission), Clock.NowUtc, AscentLossesFor(blueprint));
        }

        /// <summary>A station's orbit, or for a trip to orbit, the lowest inclination the site launches into.</summary>
        public static LaunchTarget CrewTarget(LaunchSite site, CrewMissionInfo mission) =>
            new LaunchTarget(mission.Name, mission.AltitudeKm * 1000,
                mission.InclinationDeg ?? System.Math.Ceiling(site.MinimumInclinationDeg * 10) / 10);

        /// <summary>
        /// Pays for and starts a crewed flight, or an uncrewed test flight of the capsule (which helps human-rate the rocket).
        /// The passengers pay if it gets there; the capsule comes home when the mission is over.
        /// </summary>
        public AscentView LaunchCrew(LaunchSite site, RocketBlueprint blueprint, CrewMission mission, bool test)
        {
            var info = CrewMissions.Get(mission);
            string problem = Market?.CrewFlightProblem(mission, blueprint, test) ?? "No market.";
            if (problem != null) throw new InvalidOperationException(problem);
            var plan = PlanCrewFlight(site, blueprint, info);
            if (!plan.CanReachOrbit) throw new InvalidOperationException(plan.Problem);

            int passengers = test ? 0 : Market.PassengersForNextFlight(mission);
            string payloadName = test ? $"{info.Name} test flight" : $"{info.Name}, {passengers} aboard";
            var outcome = Company.RollLaunch(blueprint);
            var record = Company.RecordLaunch(plan, blueprint.Name, payloadName, Company.FlightCostMillions(blueprint), PayloadKind.TestMass,
                ownRocket: true, outcome, 1, null, blueprint, Company.CrewOperationsMillions(info, test));
            Market.RecordPlayerFlight(blueprint, outcome.Succeeded, Clock.NowUtc);
            // The launch escape is decided now too, from the game and flight number, like the launch itself.
            var result = Market.FlyCrew(mission, outcome, test, Clock.NowUtc, Company.CrewEscapeRoll());

            string flightName = $"{blueprint.Name} flight {record.FlightNumber}";
            var view = AscentView.Create(plan, flightName, payloadName, _satellitesRoot, outcome);
            _ascents.Add(view);
            _ascentOwners[view] = Company.Name;
            _crewAscents[view] = result;
            if (record.BoosterLanded != null && outcome.FailedStage != 1) _ascentBoosters[view] = record;

            _skipLaunchWatch = false;
            if (Clock.IsPaused) Clock.TogglePause();
            if (globeCamera != null)
            {
                globeCamera.FlyTo(plan.Site.Position.LatitudeDeg, plan.Site.Position.LongitudeDeg, mission == CrewMission.Suborbital ? 1_500_000 : 4_000_000);
            }
            return view;
        }


        public OrbitView AddSatellite(SatelliteInfo satellite, Color color)
        {
            var view = OrbitView.Create(satellite, color, _satellitesRoot);
            _orbitViews.Add(view);
            return view;
        }

        /// <summary>
        /// Places (or moves) the headquarters marker. The start menu uses this to preview the
        /// chosen spot before the company is founded.
        /// </summary>
        public void PlaceHeadquarters(GeodeticPosition position, Texture texture, string label)
        {
            if (_headquarters == null)
            {
                _headquarters = GlobeMarker.CreateBillboard("Headquarters", texture, transform, 0.032f);
            }
            _headquarters.gameObject.SetActive(true);
            _headquarters.SetTexture(texture);
            _headquarters.Label = label;
            _headquarters.EcefPosition = Wgs84.ToEcef(new GeodeticPosition(position.LatitudeDeg, position.LongitudeDeg, 6_000));
        }

        /// <summary>Hides the headquarters marker (the start menu switched away from the spot it showed).</summary>
        public void HideHeadquarters()
        {
            if (_headquarters != null) _headquarters.gameObject.SetActive(false);
        }

        /// <summary>The site of the company's first launch pad, or null if it has none.</summary>
        public LaunchSite HomeSite
        {
            get
            {
                if (Company == null) return null;
                foreach (var pad in Company.Facilities.Pads)
                {
                    if (pad.Site != null) return pad.Site;
                }
                return null;
            }
        }

        /// <summary>The era the running game started in.</summary>
        public GameEra Era => Company?.Era ?? GameEra.Modern;

        /// <summary>Starts the game with the player's new start-up, today or in 1961.</summary>
        public void FoundCompany(CompanyProfile profile, StartingCapital capital, CompanyFocus focus, GameEra era = GameEra.Modern)
        {
            var info = CompanyFocusInfo.Get(focus);
            var finances = StartingCapitalInfo.FinancialStart(capital);
            finances.Assets.AddRange(info.Assets);
            int year = Eras.StartUtc(era).Year;
            // A space-race company starts with what was known in 1961.
            var knownTech = era == GameEra.SpaceRace ? info.StartingTech.Where(t => TechHistory.YearOf(t) <= year).ToList() : null;
            StartCompany(profile, finances, info.CreateRockets(), focus, knownTech, null, company =>
            {
                // A launch or tourism company starts with a small pad at the launch site nearest its headquarters.
                if (focus == CompanyFocus.LaunchProvider || focus == CompanyFocus.SpaceTourism)
                {
                    company.Facilities.AddPad(LaunchSiteCatalog.Nearest(profile.Headquarters, year).Id, 1);
                    company.Facilities.MarkStart();
                }
            }, era);
        }

        /// <summary>Starts the game running a real company.</summary>
        public void TakeOver(CompanyPreset preset) =>
            StartCompany(preset.CreateProfile(), preset.CreateFinances(), preset.CreateRockets(),
                CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team, preset.SetUpCompany, GameEra.Modern);

        private void StartCompany(CompanyProfile profile, FinancialStart finances, List<RocketBlueprint> rockets,
            CompanyFocus focus, IEnumerable<string> knownTech, ResearchTeam? team, Action<Company> setUp, GameEra era)
        {
            // The game starts on the era's first morning.
            var start = Eras.StartUtc(era);
            Clock.SetNow(new DateTime(start.Year, 1, 1, 9, 0, 0, DateTimeKind.Utc));
            var books = finances.Create(Clock.NowUtc, seed: Environment.TickCount);
            Company = new Company(profile.Name, books, focus, knownTech, team)
            {
                Profile = profile,
                RealRocketsPricedIn = profile.PresetId != null,
                Era = era,
            };
            setUp?.Invoke(Company);
            Company.HireStartingStaff(Clock.NowUtc, established: profile.PresetId != null);
            Company.Research.Completed += OnResearchCompleted;
            _hired = LaunchMarket.Vehicles(era);
            Market = new ContractMarket(Company, Clock.NowUtc, Environment.TickCount, RivalCatalog.Create(profile.PresetId, era),
                RivalCatalog.StartingReputation(profile.PresetId), era);
            ClearPlayerSatellites();
            _blueprints.Clear();
            if (rockets != null) _blueprints.AddRange(rockets);
            StartedFromSave = false;
            SaveName = null;
            BeginPlaying(1);
        }

        /// <summary>Shared by a new game and a loaded one: logo, headquarters, camera, and the clock running.</summary>
        private void BeginPlaying(int speedIndex)
        {
            Session++;
            RefreshRocketTech();
            ActiveBlueprint = null;
            _skipLaunchWatch = false;
            var profile = Company.Profile;
            if (profile != null)
            {
                _logoTexture = LogoTextures.Render(profile.Logo, 256, _logoTexture);
                _lockupTexture = LogoTextures.RenderLockup(profile.Logo, 76, _lockupTexture);
                PlaceHeadquarters(profile.Headquarters, _logoTexture, profile.Name);
                var home = WorldAtlas.Countries?.ByIsoA3(profile.HqCountryIso);
                if (_borders != null) _borders.Highlight(home, new Color(1f, 0.8f, 0.42f, 0.9f));
            }

            // Long-term offers are sized to what the company's own rockets can lift from its pads.
            if (Market != null) Market.PlayerLiftKg = (altitudeKm, inclinationDeg) => BestOwnOption(altitudeKm, inclinationDeg, 0).CapacityKg;

            State = GameState.Playing;
            Clock.WarpIndex = speedIndex;
            _autosaveMonth = MonthNumber(Clock.NowUtc);
            _eraVisibilityMonth = -1;
            RefreshEraVisibility(Clock.NowUtc);
            SelectSatellite(null);
            SelectSite(HomeSite, flyTo: false);
            if (globeCamera != null)
            {
                globeCamera.IdleSpinDegPerSecond = 0;
                if (profile != null) globeCamera.FlyTo(profile.Headquarters.LatitudeDeg, profile.Headquarters.LongitudeDeg, 6_000_000);
            }
            CompanyFounded?.Invoke();
        }

        /// <summary>Takes the previous game's rockets and satellites off the globe (the demo satellites stay).</summary>
        private void ClearPlayerSatellites()
        {
            SelectSatellite(null);
            foreach (var ascent in _ascents) Destroy(ascent.gameObject);
            _ascents.Clear();
            _ascentBoosters.Clear();
            _ascentOwners.Clear();
            _crewAscents.Clear();
            _capsules.Clear();
            for (int i = _orbitViews.Count - 1; i >= 0; i--)
            {
                if (_demoViews.Contains(_orbitViews[i])) continue;
                Destroy(_orbitViews[i].gameObject);
                _orbitViews.RemoveAt(i);
            }
        }

        // ----- Saving and loading --------------------------------------------------------------------

        private int _autosaveMonth;

        private static int MonthNumber(DateTime utc) => utc.Year * 12 + utc.Month;

        /// <summary>Everything about the running game, ready to write to a file.</summary>
        public SaveData CaptureSave(string name)
        {
            var data = new SaveData
            {
                Name = name,
                SavedAtUtc = DateTime.UtcNow,
                NowUtc = Clock.NowUtc,
                SpeedIndex = Clock.WarpIndex,
                Company = Company,
                Market = Market,
            };
            data.Blueprints.AddRange(_blueprints);
            foreach (var view in _orbitViews)
            {
                if (!_demoViews.Contains(view) && !_capsules.ContainsKey(view)) data.Orbits.Add(view.Satellite);
            }
            // Rockets still climbing are saved with their payload already in orbit (or lost, if this flight fails).
            // Crewed flights are already booked; their capsules aren't kept.
            foreach (var ascent in _ascents)
            {
                if (!ascent.Outcome.Succeeded || _crewAscents.ContainsKey(ascent)) continue;
                string owner = _ascentOwners.TryGetValue(ascent, out var o) ? o : Company.Name;
                data.Orbits.Add(new SatelliteInfo(ascent.PayloadName, owner, ascent.Plan.Orbit));
            }
            return data;
        }

        /// <summary>Saves the running game under a name. Returns why it failed, or null.</summary>
        public string SaveGameAs(string name)
        {
            if (State != GameState.Playing) return "There is no game to save.";
            if (string.IsNullOrWhiteSpace(name)) return "Give the save a name.";
            try
            {
                SaveStore.Write(CaptureSave(name.Trim()));
                SaveName = name.Trim();
                Saved?.Invoke(SaveName);
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't save: " + e.Message;
            }
        }

        /// <summary>Loads a save, replacing the running game. Returns why it failed, or null.</summary>
        public string LoadGame(SaveSlot slot)
        {
            SaveData data;
            try
            {
                data = SaveStore.Read(slot);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return $"Couldn't load {slot.Name}: {e.Message}";
            }

            ClearPlayerSatellites();
            Clock.SetNow(data.NowUtc);
            Company = data.Company;
            Company.Research.Completed += OnResearchCompleted;
            _hired = LaunchMarket.Vehicles(Company.Era);
            Market = data.Market ?? new ContractMarket(Company, data.NowUtc, Environment.TickCount, RivalCatalog.Create(Company.PresetId, Company.Era),
                RivalCatalog.StartingReputation(Company.PresetId), Company.Era);
            _blueprints.Clear();
            _blueprints.AddRange(data.Blueprints);
            foreach (var satellite in data.Orbits)
            {
                AddSatellite(satellite, satellite.Owner == Company.Name ? CompanySatelliteColor : ClientSatelliteColor);
            }
            StartedFromSave = true;
            SaveName = data.Name;
            BeginPlaying(data.SpeedIndex);
            return null;
        }

        /// <summary>Real seconds between autosaves at least, so the fastest speeds don't save every few seconds.</summary>
        private const float AutosaveMinSeconds = 120;
        private float _lastAutosave = float.NegativeInfinity;

        /// <summary>Saves to the autosave slot at the start of each game month (at most every two minutes).</summary>
        private void AutosaveIfDue(DateTime now)
        {
            int month = MonthNumber(now);
            if (month == _autosaveMonth || Time.unscaledTime - _lastAutosave < AutosaveMinSeconds) return;
            _autosaveMonth = month;
            _lastAutosave = Time.unscaledTime;
            try
            {
                SaveStore.Write(CaptureSave(SaveStore.AutosaveName));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Space Company: autosave failed. " + e.Message);
            }
        }

        private bool _skipLaunchWatch;

        /// <summary>Pause or resume. During a launch this also stops slowing time down for it.</summary>
        public void TogglePause()
        {
            if (Clock.WatchingLaunch && !Clock.IsPaused) _skipLaunchWatch = true;
            Clock.TogglePause();
        }

        /// <summary>One speed up; during a launch the first press stops slowing time down for it.</summary>
        public void Faster()
        {
            if (Clock.WatchingLaunch && !Clock.IsPaused) _skipLaunchWatch = true;
            else Clock.FasterWarp();
        }

        public void Slower()
        {
            if (Clock.WatchingLaunch && !Clock.IsPaused) _skipLaunchWatch = true;
            Clock.SlowerWarp();
        }

        private void Update()
        {
            if (State == GameState.Playing)
            {
                if (InputAdapter.KeyPressed(GameKey.Pause)) TogglePause();
                if (InputAdapter.KeyPressed(GameKey.FasterWarp)) Faster();
                if (InputAdapter.KeyPressed(GameKey.SlowerWarp)) Slower();
            }

            Clock.WatchingLaunch = _ascents.Count > 0 && !_skipLaunchWatch;
            Clock.Advance(Time.unscaledDeltaTime);
            DateTime now = Clock.NowUtc;
            if (State == GameState.Playing)
            {
                Company.Advance(now);
                Market.Advance(now);
                AutosaveIfDue(now);
                RefreshEraVisibility(now);
            }
            RefreshGroundMarkers();

            if (sun != null) sun.UpdateSun(now);

            Camera cam = globeCamera != null ? globeCamera.Camera : Camera.main;
            foreach (var view in _orbitViews) view.Refresh(now, cam);
            UpdateAscents(now, cam);
            UpdateCapsules(now);

            UpdateCursor(cam);
            HandleClick(cam);
        }

        /// <summary>
        /// The best of the company's own rockets and launch pads for a circular orbit: only designs it can build (stages),
        /// at sites where it has a working pad that takes the rocket with this payload.
        /// </summary>
        public LaunchOption BestOwnOption(double altitudeKm, double inclinationDeg, double payloadKg)
        {
            if (Company == null || !Company.CanFlyOwnRockets) return default;
            var tech = Company.RocketTech;
            var rockets = new List<RocketBlueprint>();
            foreach (var bp in _blueprints)
            {
                if (!bp.IsValid || bp.Stages.Count > Company.MaxStages) continue;
                bp.Tech = tech;
                rockets.Add(bp);
            }
            var best = default(LaunchOption);
            foreach (var site in Company.Facilities.PadSites())
            {
                double padTonnes = Company.Facilities.PadCapacityTonnes(site);
                var fits = rockets.FindAll(b => (b.ToDesign().WetMassKg + payloadKg) / 1000 <= padTonnes);
                var option = LaunchCapability.Best(fits, new[] { site }, altitudeKm, inclinationDeg, Company.AscentLossesMps);
                if (option.Exists && option.CapacityKg > best.CapacityKg) best = option;
            }
            return best;
        }

        /// <summary>Applies the company's current technology to its own designs.</summary>
        public void RefreshRocketTech()
        {
            var tech = Company.RocketTech;
            foreach (var bp in _blueprints) bp.Tech = tech;
        }

        /// <summary>Adds a new design to the hangar with the company's technology.</summary>
        public void AddBlueprint(RocketBlueprint blueprint)
        {
            blueprint.Tech = Company.RocketTech;
            _blueprints.Add(blueprint);
        }

        /// <summary>The player bought a company: what came with it.</summary>
        public event Action<Acquisition> CompanyAcquired;

        /// <summary>Buys another company for cash. Its rockets join the Hangar. Returns why it couldn't, or null.</summary>
        public string BuyCompany(RivalCompany rival)
        {
            if (State != GameState.Playing || Market == null) return "There is no game running.";
            string problem = Market.AcquireProblem(rival);
            if (problem != null) return problem;
            var names = new List<string>();
            foreach (var bp in _blueprints) names.Add(bp.Name);
            var deal = Market.Acquire(rival, names);
            foreach (var rocket in deal.Rockets) AddBlueprint(rocket);
            RefreshRocketTech();
            CompanyAcquired?.Invoke(deal);
            return null;
        }

        private void OnResearchCompleted(TechNode node)
        {
            RefreshRocketTech();
            ResearchCompleted?.Invoke(node);
        }

        private static bool Contains(IReadOnlyList<RocketBlueprint> list, RocketBlueprint item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == item) return true;
            }
            return false;
        }

        public void SelectSite(LaunchSite site, bool flyTo)
        {
            SelectedSite = site;
            foreach (var marker in _siteMarkers) marker.SetHighlighted(marker.Payload == site);
            if (flyTo && site != null && globeCamera != null)
            {
                globeCamera.FlyTo(site.Position.LatitudeDeg, site.Position.LongitudeDeg,
                    System.Math.Min(globeCamera.AltitudeM, 6_000_000));
            }
        }

        public void SelectSatellite(OrbitView view)
        {
            if (SelectedSatellite != null) SelectedSatellite.ShowGroundTrack = false;
            SelectedSatellite = view;
            foreach (var v in _orbitViews) v.Marker.SetHighlighted(v == view);
            if (view != null)
            {
                view.ShowOrbit = true;
                view.ShowGroundTrack = true;
            }
        }

        private void HandleClick(Camera cam)
        {
            HoveredMarker = null;
            if (cam == null) return;
            Vector2 mouse = InputAdapter.MousePosition;
            bool overUi = GlobeCameraController.IsPointerOverUi != null && GlobeCameraController.IsPointerOverUi(mouse);
            if (!overUi && State == GameState.Playing) HoveredMarker = FindMarkerAt(mouse, cam);

            if (InputAdapter.DragStarted) _pressPosition = mouse;
            if (!InputAdapter.ClickReleased || overUi) return;
            if ((mouse - _pressPosition).sqrMagnitude > 25) return; // it was a drag

            if (State == GameState.Menu)
            {
                if (CursorPosition.HasValue) GroundClicked?.Invoke(CursorPosition.Value);
                return;
            }

            var best = HoveredMarker;
            if (best == null) return;
            if (best.Payload is LaunchSite site)
            {
                SelectSite(site, flyTo: false);
            }
            else if (best.Payload is SatelliteInfo)
            {
                SelectSatellite(_orbitViews.Find(v => v.Marker == best));
            }
        }

        /// <summary>Nearest visible marker within a few pixels of a screen position.</summary>
        private GlobeMarker FindMarkerAt(Vector2 screenPosition, Camera cam)
        {
            GlobeMarker best = null;
            float bestDistance = 14f; // pixels
            foreach (var marker in AllMarkers())
            {
                if (!marker.IsVisibleFromCamera) continue;
                Vector3 screen = cam.WorldToScreenPoint(marker.transform.position);
                if (screen.z <= 0) continue;
                float d = Vector2.Distance(screenPosition, new Vector2(screen.x, screen.y));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = marker;
                }
            }
            return best;
        }

        private void UpdateAscents(DateTime now, Camera cam)
        {
            for (int i = _ascents.Count - 1; i >= 0; i--)
            {
                var ascent = _ascents[i];
                ascent.Refresh(now, cam);
                if (_ascentBoosters.TryGetValue(ascent, out var flown) && (ascent.Progress(now) >= BoosterReturnProgress || ascent.Finished))
                {
                    _ascentBoosters.Remove(ascent);
                    BoosterFlown?.Invoke(flown);
                }
                if (!ascent.Finished) continue;

                string owner = _ascentOwners.TryGetValue(ascent, out var o) ? o : Company.Name;
                _ascentOwners.Remove(ascent);
                if (_crewAscents.TryGetValue(ascent, out var crew))
                {
                    _crewAscents.Remove(ascent);
                    _ascents.RemoveAt(i);
                    Destroy(ascent.gameObject);
                    if (ascent.Failed || ascent.Plan.Orbit == null)
                    {
                        // A hop is over when it lands; a failure is over when the rocket goes.
                        CrewFlightEnded?.Invoke(crew);
                        continue;
                    }
                    var capsule = AddSatellite(new SatelliteInfo(ascent.PayloadName, owner, ascent.Plan.Orbit), CrewCapsuleColor);
                    _capsules[capsule] = (crew, now.AddDays(System.Math.Max(0.1, crew.Info.MissionDays)));
                    SelectSatellite(capsule);
                    CrewInOrbit?.Invoke(crew);
                    continue;
                }
                if (ascent.Failed)
                {
                    _ascents.RemoveAt(i);
                    Destroy(ascent.gameObject);
                    LaunchFailed?.Invoke(ascent.FlightName, ascent.PayloadName, owner == Company.Name ? null : owner, ascent.Outcome.Cause);
                    continue;
                }
                var satellite = new SatelliteInfo(ascent.PayloadName, owner, ascent.Plan.Orbit);
                var view = AddSatellite(satellite, owner == Company.Name ? CompanySatelliteColor : ClientSatelliteColor);
                _ascents.RemoveAt(i);
                Destroy(ascent.gameObject);
                SelectSatellite(view);
                SatelliteDeployed?.Invoke(satellite);
            }
        }

        /// <summary>Brings crewed capsules home when their mission is over.</summary>
        private void UpdateCapsules(DateTime now)
        {
            if (_capsules.Count == 0) return;
            foreach (var pair in _capsules.Where(p => now >= p.Value.returnUtc).ToList())
            {
                _capsules.Remove(pair.Key);
                if (SelectedSatellite == pair.Key) SelectSatellite(null);
                _orbitViews.Remove(pair.Key);
                Destroy(pair.Key.gameObject);
                CrewFlightEnded?.Invoke(pair.Value.flight);
            }
        }

        /// <summary>
        /// In a game set in the past, launch sites that haven't opened yet and satellites that weren't up yet stay hidden. Checked
        /// once a month.
        /// </summary>
        private void RefreshEraVisibility(DateTime now)
        {
            int month = MonthNumber(now);
            if (month == _eraVisibilityMonth) return;
            _eraVisibilityMonth = month;
            bool past = Era == GameEra.SpaceRace;
            foreach (var marker in _siteMarkers)
            {
                bool open = !past || !(marker.Payload is LaunchSite site) || site.IsOpenIn(now.Year);
                if (marker.gameObject.activeSelf != open) marker.gameObject.SetActive(open);
            }
            for (int i = 0; i < _demoOrder.Count; i++)
            {
                if (_demoOrder[i] == null) continue;
                bool up = !past || now.Year >= SatelliteCatalog.DemoYear(i);
                if (_demoOrder[i].gameObject.activeSelf != up) _demoOrder[i].gameObject.SetActive(up);
            }
        }

        private IEnumerable<GlobeMarker> AllMarkers()
        {
            foreach (var m in _siteMarkers) if (m.gameObject.activeSelf) yield return m;
            foreach (var v in _orbitViews) if (v.gameObject.activeSelf) yield return v.Marker;
            foreach (var a in _ascents) yield return a.Marker;
        }

        private void UpdateCursor(Camera cam)
        {
            CursorPosition = FindCursor(cam);
            if (!CursorPosition.HasValue)
            {
                CursorCountry = null;
                _countryCursor = new Vector2(float.NaN, float.NaN);
                return;
            }

            // Country lookups cost a little, so only redo them when the cursor has moved.
            var cursor = CursorPosition.Value;
            var key = new Vector2((float)cursor.LatitudeDeg, (float)cursor.LongitudeDeg);
            if (float.IsNaN(_countryCursor.x) || (key - _countryCursor).sqrMagnitude > 1e-4f)
            {
                _countryCursor = key;
                CursorCountry = WorldAtlas.Countries?.Find(cursor.LatitudeDeg, cursor.LongitudeDeg);
            }
        }

        private static GeodeticPosition? FindCursor(Camera cam)
        {
            var globe = GlobeContext.Instance;
            if (cam == null || globe == null || globe.Georeference == null) return null;

            Ray ray = cam.ScreenPointToRay(InputAdapter.MousePosition);
            Vector3d origin = globe.WorldToEcef(ray.origin);
            Vector3d dir = (globe.WorldToEcef(ray.origin + ray.direction * 1000f) - origin).Normalized;

            // Intersect with the WGS84 ellipsoid by squashing it into a unit sphere.
            double a = Wgs84.EquatorialRadiusM, b = Wgs84.PolarRadiusM;
            var o = new Vector3d(origin.X / a, origin.Y / a, origin.Z / b);
            var d = new Vector3d(dir.X / a, dir.Y / a, dir.Z / b);
            double qa = Vector3d.Dot(d, d);
            double qb = 2 * Vector3d.Dot(o, d);
            double qc = Vector3d.Dot(o, o) - 1;
            double disc = qb * qb - 4 * qa * qc;
            if (disc < 0) return null;
            double t = (-qb - System.Math.Sqrt(disc)) / (2 * qa);
            if (t < 0) return null;
            return Wgs84.FromEcef(origin + dir * t);
        }
    }
}
