using System.Collections.Generic;
using CesiumForUnity;
using SpaceCompany.Core.Geo;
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

        private SpaceCompanyGame _game;
        private readonly List<Rect> _panels = new List<Rect>();
        private Vector2 _siteScroll;
        private GUIStyle _title, _small, _label, _warning;

        private LaunchSite _analysedSite;
        private AscentRequirement _leoAscent, _ssoAscent;
        private double _leoPayloadKg, _ssoPayloadKg;

        private const double LeoAltitudeM = 300_000;
        private const double SsoAltitudeM = 600_000;
        private const double SsoInclinationDeg = 97.8;

        private void Awake()
        {
            _game = GetComponent<SpaceCompanyGame>();
            GlobeCameraController.IsPointerOverUi = IsPointerOverPanel;
        }

        private void OnDestroy()
        {
            if (GlobeCameraController.IsPointerOverUi == (System.Func<Vector2, bool>)IsPointerOverPanel)
            {
                GlobeCameraController.IsPointerOverUi = null;
            }
        }

        /// <summary>Screen position uses Unity's bottom-left origin; IMGUI rects use top-left.</summary>
        private bool IsPointerOverPanel(Vector2 screenPosition)
        {
            var guiPoint = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            foreach (var r in _panels)
            {
                if (r.Contains(guiPoint)) return true;
            }
            return false;
        }

        private void OnGUI()
        {
            if (_game == null || _game.Clock == null) return;
            EnsureStyles();
            if (Event.current.type == EventType.Layout) _panels.Clear();

            DrawMarkerLabels();
            DrawTimeBar();
            DrawSitesPanel();
            DrawSatellitesPanel();
            DrawFooter();
            DrawTokenWarning();
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            _small.normal.textColor = new Color(0.8f, 0.82f, 0.86f);
            _warning = new GUIStyle(GUI.skin.box) { fontSize = 13, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            _warning.normal.textColor = new Color(1f, 0.75f, 0.5f);
        }

        private Rect Panel(Rect rect)
        {
            if (Event.current.type == EventType.Layout) _panels.Add(rect);
            GUI.Box(rect, GUIContent.none);
            return rect;
        }

        private void DrawTimeBar()
        {
            var clock = _game.Clock;
            var rect = Panel(new Rect((Screen.width - 520) / 2f, Margin, 520, 40));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 10));
            GUILayout.BeginHorizontal();
            GUILayout.Label(clock.NowUtc.ToString("ddd d MMM yyyy  HH:mm:ss") + " UTC", _title, GUILayout.Width(250));
            GUILayout.Label(clock.IsPaused ? "Paused" : $"{clock.Warp:N0}x", _label, GUILayout.Width(70));
            if (GUILayout.Button(clock.IsPaused ? "Play" : "Pause", GUILayout.Width(60))) clock.TogglePause();
            if (GUILayout.Button("<<", GUILayout.Width(40))) clock.SlowerWarp();
            if (GUILayout.Button(">>", GUILayout.Width(40))) clock.FasterWarp();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSitesPanel()
        {
            float height = Mathf.Min(Screen.height - 2 * Margin - 60, 620);
            var rect = Panel(new Rect(Margin, Margin, PanelWidth, height));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 16));
            GUILayout.Label("Launch sites", _title);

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
                GUILayout.Label("Click a site on the list or an orange dot on the globe.", _small);
            }
            else
            {
                AnalyseSite(s);
                GUILayout.Space(6);
                GUILayout.Label(s.Name, _title);
                GUILayout.Label($"{s.Country}  ·  {s.Position}", _small);
                GUILayout.Label($"Earth's spin gives +{s.RotationBonusMps:N0} m/s eastward", _label);
                GUILayout.Label($"Lowest direct inclination: {s.MinimumInclinationDeg:F1}°", _label);
                GUILayout.Label($"Downrange: {DescribeDownrange(s.Downrange)}", _label);
                GUILayout.Label($"Land lease (placeholder): ${s.LandCostMillions:N0}M", _label);

                GUILayout.Space(6);
                GUILayout.Label($"{_game.Rocket.Name} rocket from here", _title);
                GUILayout.Label($"LEO {LeoAltitudeM / 1000:N0} km at {s.MinimumInclinationDeg:F1}°: needs {_leoAscent.DeltaVMps:N0} m/s, payload {FormatTonnes(_leoPayloadKg)}", _label);
                GUILayout.Label(_ssoAscent.Reachable
                    ? $"Sun-synchronous {SsoAltitudeM / 1000:N0} km: needs {_ssoAscent.DeltaVMps:N0} m/s, payload {FormatTonnes(_ssoPayloadKg)}"
                    : "Sun-synchronous: not reachable directly", _label);
                GUILayout.Label($"Includes {LaunchBudget.DefaultAscentLossesMps:N0} m/s of ascent losses.", _small);
            }

            GUILayout.EndArea();
        }

        private void AnalyseSite(LaunchSite site)
        {
            if (_analysedSite == site) return;
            _analysedSite = site;
            double lat = site.Position.LatitudeDeg;
            _leoAscent = LaunchBudget.ToCircularOrbit(lat, LeoAltitudeM, site.MinimumInclinationDeg);
            _leoPayloadKg = PayloadCalculator.MaxPayloadKg(_game.Rocket, _leoAscent.DeltaVMps);
            _ssoAscent = LaunchBudget.ToCircularOrbit(lat, SsoAltitudeM, SsoInclinationDeg);
            _ssoPayloadKg = _ssoAscent.Reachable ? PayloadCalculator.MaxPayloadKg(_game.Rocket, _ssoAscent.DeltaVMps) : 0;
        }

        private void DrawSatellitesPanel()
        {
            var rect = Panel(new Rect(Screen.width - PanelWidth - Margin, Margin, PanelWidth, 400));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, rect.height - 16));
            GUILayout.Label("Satellites", _title);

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

            var sel = _game.SelectedSatellite;
            if (sel != null)
            {
                var orbit = sel.Satellite.Orbit;
                var now = _game.Clock.NowUtc;
                var sub = GroundTrack.SubSatellitePoint(orbit, now);
                GUILayout.Space(6);
                GUILayout.Label(sel.Satellite.Name, _title);
                GUILayout.Label($"Altitude now: {sub.HeightM / 1000:N0} km", _label);
                GUILayout.Label($"Perigee {orbit.PeriapsisAltitudeM / 1000:N0} km  ·  Apogee {orbit.ApoapsisAltitudeM / 1000:N0} km", _label);
                GUILayout.Label($"Inclination {orbit.InclinationDeg:F1}°  ·  Period {FormatDuration(orbit.PeriodSeconds)}", _label);
                GUILayout.Label($"Over {new GeodeticPosition(sub.LatitudeDeg, sub.LongitudeDeg)}", _small);
                sel.ShowGroundTrack = GUILayout.Toggle(sel.ShowGroundTrack, " Show ground track (next orbit)");
                if (GUILayout.Button("Look at satellite"))
                {
                    _game.GlobeCamera.FlyTo(sub.LatitudeDeg, sub.LongitudeDeg,
                        System.Math.Max(_game.GlobeCamera.AltitudeM, sub.HeightM * 3));
                }
            }
            else
            {
                GUILayout.Label("Pick a satellite to see its orbit details and ground track.", _small);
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
                _small);
            GUI.Label(new Rect(rect.x + 10, rect.y + 26, rect.width - 20, 20),
                $"Cursor: {cursor}    ·    Camera altitude: {_game.GlobeCamera.AltitudeM / 1000:N0} km    ·    Sun overhead at: {sun}",
                _small);
        }

        private Cesium3DTileset _tileset;
        private float _nextTokenCheck;
        private bool _missingToken;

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
            GUI.Label(rect,
                "  No Cesium ion token, so the Earth imagery can't load.\n" +
                "  In the Unity editor: Cesium > Cesium > Connect to Cesium ion, then Token > Create new token.",
                _warning);
        }

        private void DrawMarkerLabels()
        {
            var cam = _game.GlobeCamera != null ? _game.GlobeCamera.Camera : Camera.main;
            if (cam == null) return;
            foreach (var marker in _game.SiteMarkers)
            {
                if (!marker.IsVisibleFromCamera) continue;
                Vector3 screen = cam.WorldToScreenPoint(marker.transform.position);
                if (screen.z <= 0) continue;
                GUI.Label(new Rect(screen.x + 8, Screen.height - screen.y - 9, 200, 20), marker.Label, _small);
            }
            foreach (var view in _game.OrbitViews)
            {
                if (!view.Marker.IsVisibleFromCamera) continue;
                Vector3 screen = cam.WorldToScreenPoint(view.Marker.transform.position);
                if (screen.z <= 0) continue;
                GUI.Label(new Rect(screen.x + 8, Screen.height - screen.y - 9, 260, 20), view.Satellite.Name, _small);
            }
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

        private static string FormatTonnes(double kg) => kg <= 0 ? "none" : $"{kg / 1000:N1} t";

        private static string FormatDuration(double seconds)
        {
            var t = System.TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:D2} min" : $"{t.Minutes} min";
        }
    }
}
