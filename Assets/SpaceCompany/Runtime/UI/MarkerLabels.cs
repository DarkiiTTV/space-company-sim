using System.Collections.Generic;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Name tags next to dots on the globe. To keep the view clean, launch sites are only named
    /// when zoomed in, and other satellites only when hovered or selected.
    /// </summary>
    public sealed class MarkerLabels : HudPart
    {
        /// <summary>Below this camera altitude every launch site is named.</summary>
        public const double SiteLabelAltitudeM = 9_000_000;

        private readonly Dictionary<GlobeMarker, Label> _labels = new Dictionary<GlobeMarker, Label>();
        private readonly HashSet<GlobeMarker> _seen = new HashSet<GlobeMarker>();
        private readonly List<GlobeMarker> _stale = new List<GlobeMarker>();
        private readonly Label _skyLabel;

        public MarkerLabels(PrototypeHud hud) : base(hud, Ui.Element("marker-layer"))
        {
            Root.pickingMode = PickingMode.Ignore;
            _skyLabel = Ui.Label("", "marker-label", "marker-label--sky");
            _skyLabel.pickingMode = PickingMode.Ignore;
            Ui.Show(_skyLabel, false);
            Root.Add(_skyLabel);
        }

        public override void Refresh()
        {
            var cam = Game.GlobeCamera != null ? Game.GlobeCamera.Camera : Camera.main;
            var panel = Root.panel;
            if (cam == null || panel == null) return;

            _seen.Clear();
            bool zoomedIn = Game.GlobeCamera != null && Game.GlobeCamera.AltitudeM < SiteLabelAltitudeM;
            var hovered = Game.HoveredMarker;

            foreach (var marker in Game.SiteMarkers)
            {
                bool selected = marker.Payload is LaunchSite site && Game.SelectedSite == site;
                Place(cam, panel, marker, marker.Label, zoomedIn || selected || marker == hovered, "marker-label--site", selected);
            }

            foreach (var marker in Game.GroundMarkers)
            {
                Place(cam, panel, marker, marker.Label, zoomedIn || Game.ShowGroundSiteChoices || marker == hovered, "marker-label--ground", false);
            }

            foreach (var view in Game.OrbitViews)
            {
                bool selected = Game.SelectedSatellite == view;
                bool ours = view.Satellite.Owner == Game.Company.Name;
                Place(cam, panel, view.Marker, view.Satellite.Name, selected || ours || view.Marker == hovered, null, selected);
            }

            foreach (var ascent in Game.Ascents)
            {
                Place(cam, panel, ascent.Marker, ascent.FlightName, true, "marker-label--rocket", false);
            }

            var hq = Game.HeadquartersMarker;
            if (hq != null && hq.gameObject.activeInHierarchy) Place(cam, panel, hq, Game.Company.Name + " HQ", true, "marker-label--hq", false, 22);

            PlaceSkyLabel(cam, panel, hovered);

            // Drop labels whose marker has gone (for example a rocket that reached orbit).
            _stale.Clear();
            foreach (var pair in _labels) if (!_seen.Contains(pair.Key)) _stale.Add(pair.Key);
            foreach (var marker in _stale)
            {
                _labels[marker].RemoveFromHierarchy();
                _labels.Remove(marker);
            }
        }

        /// <summary>Names the planet, Moon or bright star under the mouse, when nothing on the globe is.</summary>
        private void PlaceSkyLabel(Camera cam, IPanel panel, GlobeMarker hovered)
        {
            Vector2 mouse = InputAdapter.MousePosition;
            bool overUi = GlobeCameraController.IsPointerOverUi != null && GlobeCameraController.IsPointerOverUi(mouse);
            if (hovered != null || overUi || Game.Sky == null || !Game.Sky.TryHover(cam, mouse, out string name, out Vector3 screen))
            {
                Ui.Show(_skyLabel, false);
                return;
            }
            Ui.SetText(_skyLabel, name);
            Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            _skyLabel.style.left = p.x + 10;
            _skyLabel.style.top = p.y - 11;
            Ui.Show(_skyLabel, true);
        }

        private void Place(Camera cam, IPanel panel, GlobeMarker marker, string text, bool wanted, string extraClass, bool selected,
            float offsetX = 10)
        {
            if (marker == null) return;
            _seen.Add(marker);

            if (!_labels.TryGetValue(marker, out var label))
            {
                label = Ui.Label(text, "marker-label");
                if (extraClass != null) label.AddToClassList(extraClass);
                label.pickingMode = PickingMode.Ignore;
                Root.Add(label);
                _labels[marker] = label;
            }

            bool show = wanted && marker.IsVisibleFromCamera;
            Vector3 screen = Vector3.zero;
            if (show)
            {
                screen = cam.WorldToScreenPoint(marker.transform.position);
                show = screen.z > 0 && screen.x > -100 && screen.x < Screen.width + 100
                       && screen.y > -100 && screen.y < Screen.height + 100;
            }
            Ui.Show(label, show);
            if (!show) return;

            Ui.SetText(label, text);
            Ui.SetClass(label, "marker-label--selected", selected);
            // Panel coordinates have their origin at the top left.
            Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            label.style.left = p.x + offsetX;
            label.style.top = p.y - 11;
        }
    }
}
