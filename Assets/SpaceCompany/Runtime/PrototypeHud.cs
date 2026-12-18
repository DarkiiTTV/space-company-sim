using System.Text;
using CesiumForUnity;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Time;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Placeholder on-screen interface for the globe prototype (Unity IMGUI).
    /// The real game UI will replace this.
    /// </summary>
    [RequireComponent(typeof(SpaceCompanyGame))]
    public sealed class PrototypeHud : MonoBehaviour
    {
        private const float PanelWidth = 310;
        private const float Margin = 10;

        private const double LeoAltitudeM = 400_000;
        private const double SsoAltitudeM = 600_000;

        private SpaceCompanyGame _game;
        private HangarWindow _hangar;
        private LaunchWindow _launch;
        private Vector2 _siteScroll, _satelliteScroll;

        private string _analysisKey;
        private AscentRequirement _leoAscent, _ssoAscent;
        private double _leoPayloadKg, _ssoPayloadKg;

        private Cesium3DTileset _tileset;
        private float _nextTokenCheck;
        private bool _missingToken;

        private void Awake()
        {
            _game = GetComponent<SpaceCompanyGame>();
            _hangar = GetComponent<HangarWindow>();
            if (_hangar == null) _hangar = gameObject.AddComponent<HangarWindow>();
            _launch = GetComponent<LaunchWindow>();
            if (_launch == null) _launch = gameObject.AddComponent<LaunchWindow>();
        }

        private void OnGUI()
        {
            if (_game == null || _game.Clock == null) return;

            DrawMarkerLabels();
            DrawTimeBar();
            DrawSitesPanel();
            DrawSatellitesPanel();
            DrawFooter();
            DrawTokenWarning();
        }

        private static Rect Panel(Rect rect)
        {
            HudRegistry.Register(rect);
            GUI.Box(rect, GUIContent.none);
            return rect;
        }

        private void DrawTimeBar()
        {
            var clock = _game.Clock;
            var rect = Panel(new Rect((Screen.width - 760) / 2f, Margin, 760, 40));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 10));
            GUILayout.BeginHorizontal();
            GUILayout.Label(clock.NowUtc.ToString("ddd d MMM yyyy  HH:mm:ss") + " UTC", HudStyles.Title, GUILayout.Width(250));
            GUILayout.Label(clock.IsPaused ? "Paused" : $"{clock.Warp:N0}x", HudStyles.Label, GUILayout.Width(66));
            if (GUILayout.Button(clock.IsPaused ? "Play" : "Pause", GUILayout.Width(56))) clock.TogglePause();
            if (GUILayout.Button("<<", GUILayout.Width(34))) clock.SlowerWarp();
            if (GUILayout.Button(">>", GUILayout.Width(34))) clock.FasterWarp();
            GUILayout.Space(14);
            GUILayout.Label("Funds " + HudStyles.Money(_game.Company.FundsMillions), HudStyles.Title, GUILayout.Width(130));
            if (GUILayout.Button(_hangar.Visible ? "Close Hangar" : "Hangar", GUILayout.Width(90))) _hangar.Visible = !_hangar.Visible;
            if (GUILayout.Button(_launch.Visible ? "Close Launch" : "Launch", GUILayout.Width(90))) _launch.Visible = !_launch.Visible;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSitesPanel()
        {
            float height = Mathf.Min(Screen.height - 2 * Margin - 60, 640);
            var rect = Panel(new Rect(Margin, Margin, PanelWidth, height));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 16));
            GUILayout.Label("Launch sites", HudStyles.Title);

            _siteScroll = GUILayout.BeginScrollView(_siteScroll, GUILayout.Height(190));
            foreach (var site in LaunchSiteCatalog.All)
            {
                bool selected = _game.SelectedSite == site;
                string text = (selected ? "> " : "") + $"{site.Name}, {site.Country}";
                if (GUILayout.Button(text, GUI.skin.label)) _game.SelectSite(site, flyTo: true);
            }
            GUILayout.EndScrollView();

            var s = _game.SelectedSite;
            if (s == null)
            {
                GUILayout.Label("Click a site on the list or an orange dot on the globe.", HudStyles.Small);
            }
            else
            {
                GUILayout.Space(6);
                GUILayout.Label(s.Name, HudStyles.Title);
                GUILayout.Label($"{s.Country}  ·  {s.Position}", HudStyles.Small);
                GUILayout.Label($"Earth's spin gives +{s.RotationBonusMps:N0} m/s eastward", HudStyles.Label);
                GUILayout.Label($"Lowest direct inclination: {s.MinimumInclinationDeg:F1}°", HudStyles.Label);
                GUILayout.Label($"Downrange: {DescribeDownrange(s.Downrange)}", HudStyles.Label);
                GUILayout.Label($"Land lease (placeholder): ${s.LandCostMillions:N0}M", HudStyles.Label);

                var bp = _game.ActiveBlueprint;
                if (bp != null && bp.IsValid)
                {
                    AnalyseSite(s, bp);
                    GUILayout.Space(6);
                    GUILayout.Label($"{bp.Name} from here", HudStyles.Title);
                    GUILayout.Label($"Low orbit {LeoAltitudeM / 1000:N0} km at {s.MinimumInclinationDeg:F1}°: {HudStyles.Tonnes(_leoPayloadKg)}", HudStyles.Label);
                    GUILayout.Label(_ssoAscent.Reachable
                        ? $"Sun-synchronous {SsoAltitudeM / 1000:N0} km: {HudStyles.Tonnes(_ssoPayloadKg)}"
                        : "Sun-synchronous: not reachable directly", HudStyles.Label);
                }
                GUILayout.Space(4);
                if (GUILayout.Button("Plan a launch from here")) _launch.Visible = true;
            }

            GUILayout.EndArea();
        }

        private void AnalyseSite(LaunchSite site, RocketBlueprint blueprint)
        {
            string key = site.Id + "|" + Signature(blueprint);
            if (key == _analysisKey) return;
            _analysisKey = key;

            var rocket = blueprint.ToDesign();
            double lat = site.Position.LatitudeDeg;
            _leoAscent = LaunchBudget.ToCircularOrbit(lat, LeoAltitudeM, site.MinimumInclinationDeg);
            _leoPayloadKg = PayloadCalculator.MaxPayloadKg(rocket, _leoAscent.DeltaVMps);
            _ssoAscent = LaunchBudget.ToCircularOrbit(lat, SsoAltitudeM, LaunchTarget.SunSynchronousInclinationDeg(SsoAltitudeM));
            _ssoPayloadKg = _ssoAscent.Reachable ? PayloadCalculator.MaxPayloadKg(rocket, _ssoAscent.DeltaVMps) : 0;
        }

        /// <summary>A string that changes whenever the design changes, used to cache calculations.</summary>
        public static string Signature(RocketBlueprint blueprint)
        {
            var sb = new StringBuilder(blueprint.Name);
            foreach (var st in blueprint.Stages) sb.Append('|').Append(st.EngineId).Append('x').Append(st.EngineCount).Append(':').Append(st.PropellantTonnes.ToString("F2"));
            return sb.ToString();
        }

        private void DrawSatellitesPanel()
        {
            var rect = Panel(new Rect(Screen.width - PanelWidth - Margin, Margin, PanelWidth, 440));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 16));
            GUILayout.Label("Satellites", HudStyles.Title);

            _satelliteScroll = GUILayout.BeginScrollView(_satelliteScroll, GUILayout.Height(150));
            foreach (var view in _game.OrbitViews)
            {
                GUILayout.BeginHorizontal();
                view.ShowOrbit = GUILayout.Toggle(view.ShowOrbit, "", GUILayout.Width(18));
                bool selected = _game.SelectedSatellite == view;
                if (GUILayout.Button((selected ? "> " : "") + view.Satellite.Name, GUI.skin.label))
                {
                    _game.SelectSatellite(view);
                }
                GUILayout.EndHorizontal();
            }
            foreach (var ascent in _game.Ascents)
            {
                GUILayout.Label($"  {ascent.FlightName}: climbing, {ascent.Progress(_game.Clock.NowUtc):P0}", HudStyles.Small);
            }
            GUILayout.EndScrollView();

            var sel = _game.SelectedSatellite;
            if (sel != null)
            {
                var orbit = sel.Satellite.Orbit;
                var now = _game.Clock.NowUtc;
                var sub = GroundTrack.SubSatellitePoint(orbit, now);
                GUILayout.Space(6);
                GUILayout.Label(sel.Satellite.Name, HudStyles.Title);
                GUILayout.Label($"Owner: {sel.Satellite.Owner}", HudStyles.Small);
                GUILayout.Label($"Altitude now: {sub.HeightM / 1000:N0} km", HudStyles.Label);
                GUILayout.Label($"Perigee {orbit.PeriapsisAltitudeM / 1000:N0} km  ·  Apogee {orbit.ApoapsisAltitudeM / 1000:N0} km", HudStyles.Label);
                GUILayout.Label($"Inclination {orbit.InclinationDeg:F1}°  ·  Period {HudStyles.Duration(orbit.PeriodSeconds)}", HudStyles.Label);
                GUILayout.Label($"Over {new GeodeticPosition(sub.LatitudeDeg, sub.LongitudeDeg)}", HudStyles.Small);
                sel.ShowGroundTrack = GUILayout.Toggle(sel.ShowGroundTrack, " Show ground track (next orbit)");
                if (GUILayout.Button("Look at satellite"))
                {
                    _game.GlobeCamera.FlyTo(sub.LatitudeDeg, sub.LongitudeDeg,
                        System.Math.Max(_game.GlobeCamera.AltitudeM, sub.HeightM * 3));
                }
            }
            else
            {
                GUILayout.Label("Pick a satellite to see its orbit details and ground track.", HudStyles.Small);
            }

            GUILayout.EndArea();
        }

        private void DrawFooter()
        {
            var sun = Astronomy.SubsolarPoint(_game.Clock.NowUtc);
            string cursor = _game.CursorPosition.HasValue ? _game.CursorPosition.Value.ToString() : "-";
            var rect = Panel(new Rect(Margin, Screen.height - 50 - Margin, Screen.width - 2 * Margin, 50));
            GUI.Label(new Rect(rect.x + 10, rect.y + 6, rect.width - 20, 20),
                "Drag or WASD: move   ·   Scroll or Q/E: zoom   ·   Space: pause   ·   , and . : time warp   ·   Click a dot to select",
                HudStyles.Small);
            GUI.Label(new Rect(rect.x + 10, rect.y + 26, rect.width - 20, 20),
                $"{_game.Company.Name}  ·  {_game.Company.Launches.Count} launches    ·    Cursor: {cursor}    ·    " +
                $"Camera altitude: {_game.GlobeCamera.AltitudeM / 1000:N0} km    ·    Sun overhead at: {sun}",
                HudStyles.Small);
        }

        private void DrawTokenWarning()
        {
            if (Event.current.type == EventType.Layout && Time.unscaledTime >= _nextTokenCheck)
            {
                _nextTokenCheck = Time.unscaledTime + 2f;
                if (_tileset == null) _tileset = FindFirstObjectByType<Cesium3DTileset>();
                _missingToken = _tileset != null
                    && _tileset.tilesetSource == CesiumDataSource.FromCesiumIon
                    && string.IsNullOrEmpty(_tileset.ionAccessToken)
                    && (_tileset.ionServer == null || string.IsNullOrEmpty(_tileset.ionServer.defaultIonAccessToken));
            }
            if (!_missingToken) return;

            var rect = Panel(new Rect((Screen.width - 520) / 2f, 60, 520, 64));
            GUI.Label(new Rect(rect.x + 10, rect.y + 6, rect.width - 20, rect.height - 12),
                "No Cesium ion token, so the Earth imagery can't load.\n" +
                "In the Unity editor: Cesium > Cesium > Connect to Cesium ion, then Token > Create new token.",
                HudStyles.Warning);
        }

        private void DrawMarkerLabels()
        {
            var cam = _game.GlobeCamera != null ? _game.GlobeCamera.Camera : Camera.main;
            if (cam == null) return;
            foreach (var marker in _game.SiteMarkers) DrawLabel(cam, marker, marker.Label);
            foreach (var view in _game.OrbitViews) DrawLabel(cam, view.Marker, view.Satellite.Name);
            foreach (var ascent in _game.Ascents) DrawLabel(cam, ascent.Marker, ascent.FlightName);
        }

        private static void DrawLabel(Camera cam, GlobeMarker marker, string text)
        {
            if (marker == null || !marker.IsVisibleFromCamera) return;
            Vector3 screen = cam.WorldToScreenPoint(marker.transform.position);
            if (screen.z <= 0) return;
            GUI.Label(new Rect(screen.x + 8, Screen.height - screen.y - 9, 260, 20), text, HudStyles.Small);
        }

        private static string DescribeDownrange(DownrangeSafety d)
        {
            switch (d)
            {
                case DownrangeSafety.OpenSea: return "open sea";
                case DownrangeSafety.PartialSea: return "sea in some directions";
                default: return "over land";
            }
        }
    }
}
