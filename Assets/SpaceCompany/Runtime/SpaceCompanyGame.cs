using System;
using System.Collections.Generic;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Time;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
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

        private readonly List<GlobeMarker> _siteMarkers = new List<GlobeMarker>();
        private readonly List<OrbitView> _orbitViews = new List<OrbitView>();
        private readonly List<AscentView> _ascents = new List<AscentView>();
        private readonly List<RocketBlueprint> _blueprints = new List<RocketBlueprint>
        {
            RocketBlueprint.Pathfinder(),
            RocketBlueprint.Skylark(),
        };
        private Transform _satellitesRoot;
        private Vector2 _pressPosition;

        public GameClock Clock { get; private set; }
        public Company Company { get; private set; }

        /// <summary>The player's rocket designs. Edited in the Hangar.</summary>
        public List<RocketBlueprint> Blueprints => _blueprints;

        /// <summary>The design used for quick performance figures in the site panel.</summary>
        public RocketBlueprint ActiveBlueprint { get; set; }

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
            ActiveBlueprint = _blueprints[0];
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

            _satellitesRoot = new GameObject("Satellites").transform;
            _satellitesRoot.SetParent(transform, false);
            var satellites = SatelliteCatalog.Demo(Clock.StartUtc);
            for (int i = 0; i < satellites.Count; i++)
            {
                _orbitViews.Add(OrbitView.Create(satellites[i], SatelliteColors[i % SatelliteColors.Length], _satellitesRoot));
            }
        }

        /// <summary>Plans a launch of <paramref name="blueprint"/> from a site, right now.</summary>
        public LaunchPlan PlanLaunch(LaunchSite site, RocketBlueprint blueprint, double payloadKg, LaunchTarget target) =>
            LaunchPlanner.Plan(site, blueprint.ToDesign(), payloadKg, target, Clock.NowUtc);

        /// <summary>Pays for and starts a launch. The payload appears in orbit when the ascent finishes.</summary>
        public AscentView Launch(LaunchPlan plan, RocketBlueprint blueprint, string payloadName)
        {
            // Re-plan for this exact moment: the orbit's orientation depends on launch time.
            plan = LaunchPlanner.Plan(plan.Site, plan.Rocket, plan.PayloadKg, plan.Target, Clock.NowUtc);
            var record = Company.RecordLaunch(plan, blueprint.Name, payloadName, blueprint.CostMillions);
            string flightName = $"{blueprint.Name} flight {record.FlightNumber}";
            var view = AscentView.Create(plan, flightName, payloadName, _satellitesRoot);
            _ascents.Add(view);

            // Slow time down so the climb is visible (about a minute of real time).
            if (Clock.IsPaused || Clock.Warp > 10) Clock.WarpIndex = 2;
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

        private void Update()
        {
            if (InputAdapter.KeyPressed(GameKey.Pause)) Clock.TogglePause();
            if (InputAdapter.KeyPressed(GameKey.FasterWarp)) Clock.FasterWarp();
            if (InputAdapter.KeyPressed(GameKey.SlowerWarp)) Clock.SlowerWarp();

            Clock.Advance(Time.unscaledDeltaTime);
            DateTime now = Clock.NowUtc;

            if (sun != null) sun.UpdateSun(now);

            Camera cam = globeCamera != null ? globeCamera.Camera : Camera.main;
            foreach (var view in _orbitViews) view.Refresh(now, cam);
            UpdateAscents(now, cam);

            UpdateCursor(cam);
            HandleClick(cam);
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
            if (!overUi) HoveredMarker = FindMarkerAt(mouse, cam);

            if (InputAdapter.DragStarted) _pressPosition = mouse;
            if (!InputAdapter.ClickReleased || overUi) return;
            if ((mouse - _pressPosition).sqrMagnitude > 25) return; // it was a drag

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

                var satellite = new SatelliteInfo(ascent.PayloadName, Company.Name, ascent.Plan.Orbit);
                var view = AddSatellite(satellite, CompanySatelliteColor);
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
            var globe = GlobeContext.Instance;
            CursorPosition = null;
            if (cam == null || globe == null || globe.Georeference == null) return;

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
            if (disc < 0) return;
            double t = (-qb - System.Math.Sqrt(disc)) / (2 * qa);
            if (t < 0) return;
            CursorPosition = Wgs84.FromEcef(origin + dir * t);
        }
    }
}
