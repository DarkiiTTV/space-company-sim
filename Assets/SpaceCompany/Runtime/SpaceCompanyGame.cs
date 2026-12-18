using System;
using System.Collections.Generic;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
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

        private readonly List<GlobeMarker> _siteMarkers = new List<GlobeMarker>();
        private readonly List<OrbitView> _orbitViews = new List<OrbitView>();
        private readonly List<AscentView> _ascents = new List<AscentView>();
        private readonly Dictionary<AscentView, string> _ascentOwners = new Dictionary<AscentView, string>();
        private readonly List<RocketBlueprint> _blueprints = new List<RocketBlueprint>();
        private readonly List<RocketBlueprint> _hired = LaunchMarket.Vehicles();
        private readonly List<RocketBlueprint> _launchVehicles = new List<RocketBlueprint>();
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

        /// <summary>Raised once the player has founded their company and the game starts.</summary>
        public event Action CompanyFounded;

        public BordersView Borders => _borders;

        /// <summary>The headquarters marker on the globe, if placed.</summary>
        public GlobeMarker HeadquartersMarker => _headquarters;

        /// <summary>The player's rocket designs. Edited in the Hangar.</summary>
        public List<RocketBlueprint> Blueprints => _blueprints;

        /// <summary>Rockets other companies sell launches on.</summary>
        public IReadOnlyList<RocketBlueprint> HiredVehicles => _hired;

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
                _launchVehicles.AddRange(_hired);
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
        public event Action<SatelliteInfo> SatelliteDeployed;
        public LaunchSite SelectedSite { get; private set; }
        public OrbitView SelectedSatellite { get; private set; }
        public IReadOnlyList<GlobeMarker> SiteMarkers => _siteMarkers;
        public IReadOnlyList<OrbitView> OrbitViews => _orbitViews;
        public GlobeCameraController GlobeCamera => globeCamera;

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
            var sitesRoot = new GameObject("Launch sites").transform;
            sitesRoot.SetParent(transform, false);
            foreach (var site in LaunchSiteCatalog.All)
            {
                var marker = GlobeMarker.Create(site.Name, SiteColor, sitesRoot);
                marker.EcefPosition = Wgs84.ToEcef(new GeodeticPosition(site.Position.LatitudeDeg, site.Position.LongitudeDeg, 2_000));
                marker.Payload = site;
                _siteMarkers.Add(marker);
            }

            _borders = BordersView.Create(transform);
            if (globeCamera != null) globeCamera.IdleSpinDegPerSecond = 2;

            _satellitesRoot = new GameObject("Satellites").transform;
            _satellitesRoot.SetParent(transform, false);
            var satellites = SatelliteCatalog.Demo(Clock.StartUtc);
            for (int i = 0; i < satellites.Count; i++)
            {
                _orbitViews.Add(OrbitView.Create(satellites[i], SatelliteColors[i % SatelliteColors.Length], _satellitesRoot));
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
        public AscentView Launch(LaunchPlan plan, RocketBlueprint blueprint, string payloadName, PayloadKind kind,
            LaunchContract contract = null)
        {
            // Re-plan for this exact moment: the orbit's orientation depends on launch time.
            plan = LaunchPlanner.Plan(plan.Site, plan.Rocket, plan.PayloadKg, plan.Target, Clock.NowUtc, AscentLossesFor(blueprint));
            if (contract != null) kind = PayloadKind.Customer;
            var record = Company.RecordLaunch(plan, blueprint.Name, payloadName, blueprint.CostMillions, kind, ownRocket: !blueprint.IsHired);
            if (contract != null) Market.CompletePlayerContract(contract, Clock.NowUtc);
            string flightName = $"{blueprint.Name} flight {record.FlightNumber}";
            var view = AscentView.Create(plan, flightName, payloadName, _satellitesRoot);
            _ascents.Add(view);
            _ascentOwners[view] = contract != null ? contract.ClientName : Company.Name;

            // Slow time down while the rocket climbs so it can be watched; the speed buttons skip it.
            _skipLaunchWatch = false;
            if (Clock.IsPaused) Clock.TogglePause();
            if (globeCamera != null)
            {
                globeCamera.FlyTo(plan.Site.Position.LatitudeDeg, plan.Site.Position.LongitudeDeg, 4_000_000);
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

        /// <summary>Starts the game with the player's new start-up.</summary>
        public void FoundCompany(CompanyProfile profile, StartingCapital capital, CompanyFocus focus)
        {
            var info = CompanyFocusInfo.Get(focus);
            var finances = StartingCapitalInfo.FinancialStart(capital);
            finances.Assets.AddRange(info.Assets);
            StartCompany(profile, finances, info.CreateRockets(), focus, null, null, facilities =>
            {
                // A launch company starts with a small pad at the launch site nearest its headquarters.
                if (focus == CompanyFocus.LaunchProvider)
                {
                    facilities.AddPad(LaunchSiteCatalog.Nearest(profile.Headquarters).Id, 1);
                    facilities.MarkStart();
                }
            });
        }

        /// <summary>Starts the game running a real company.</summary>
        public void TakeOver(CompanyPreset preset) =>
            StartCompany(preset.CreateProfile(), preset.CreateFinances(), preset.CreateRockets(),
                CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team, preset.SetUpFacilities);

        private void StartCompany(CompanyProfile profile, FinancialStart finances, List<RocketBlueprint> rockets,
            CompanyFocus focus, IEnumerable<string> knownTech, ResearchTeam? team, Action<Core.Buildings.Facilities> setUpFacilities)
        {
            var books = finances.Create(Clock.NowUtc, seed: Environment.TickCount);
            Company = new Company(profile.Name, books, focus, knownTech, team)
            {
                Profile = profile,
                RealRocketsPricedIn = profile.PresetId != null,
            };
            setUpFacilities?.Invoke(Company.Facilities);
            Company.Research.Completed += OnResearchCompleted;
            Market = new ContractMarket(Company, Clock.NowUtc, Environment.TickCount, RivalCatalog.Create(profile.PresetId),
                RivalCatalog.StartingReputation(profile.PresetId));
            _blueprints.Clear();
            if (rockets != null) _blueprints.AddRange(rockets);
            RefreshRocketTech();
            ActiveBlueprint = null;
            _logoTexture = LogoTextures.Render(profile.Logo, 256, _logoTexture);
            _lockupTexture = LogoTextures.RenderLockup(profile.Logo, 76, _lockupTexture);
            PlaceHeadquarters(profile.Headquarters, _logoTexture, profile.Name);

            var home = WorldAtlas.Countries?.ByIsoA3(profile.HqCountryIso);
            if (_borders != null) _borders.Highlight(home, new Color(1f, 0.8f, 0.42f, 0.9f));

            State = GameState.Playing;
            Clock.WarpIndex = 1;
            if (HomeSite != null) SelectSite(HomeSite, flyTo: false);
            if (globeCamera != null)
            {
                globeCamera.IdleSpinDegPerSecond = 0;
                globeCamera.FlyTo(profile.Headquarters.LatitudeDeg, profile.Headquarters.LongitudeDeg, 6_000_000);
            }
            CompanyFounded?.Invoke();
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
            }

            if (sun != null) sun.UpdateSun(now);

            Camera cam = globeCamera != null ? globeCamera.Camera : Camera.main;
            foreach (var view in _orbitViews) view.Refresh(now, cam);
            UpdateAscents(now, cam);

            UpdateCursor(cam);
            HandleClick(cam);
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
                if (!ascent.Finished) continue;

                string owner = _ascentOwners.TryGetValue(ascent, out var o) ? o : Company.Name;
                _ascentOwners.Remove(ascent);
                var satellite = new SatelliteInfo(ascent.PayloadName, owner, ascent.Plan.Orbit);
                var view = AddSatellite(satellite, owner == Company.Name ? CompanySatelliteColor : ClientSatelliteColor);
                _ascents.RemoveAt(i);
                Destroy(ascent.gameObject);
                SelectSatellite(view);
                SatelliteDeployed?.Invoke(satellite);
            }
        }

        private IEnumerable<GlobeMarker> AllMarkers()
        {
            foreach (var m in _siteMarkers) yield return m;
            foreach (var v in _orbitViews) yield return v.Marker;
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
