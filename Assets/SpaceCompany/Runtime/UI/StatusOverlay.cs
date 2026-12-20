using CesiumForUnity;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Small things that float over the globe: the cursor readout with a help button,
    /// short notices (toasts), and a warning when the Earth imagery can't load.
    /// </summary>
    public sealed class StatusOverlay : HudPart
    {
        private readonly Label _status;
        private readonly Button _borders;
        private readonly VisualElement _help;
        private readonly VisualElement _toast;
        private readonly Label _toastText;
        private readonly VisualElement _banner;

        private string _toastMessage;
        private float _toastUntil;
        private Cesium3DTileset _tileset;
        private float _nextTokenCheck;

        public StatusOverlay(PrototypeHud hud) : base(hud, Ui.Element("overlay-layer"))
        {
            Root.pickingMode = PickingMode.Ignore;

            var bar = Ui.Element("panel", "status");
            _status = Ui.Label("", "status-text");
            bar.Add(_status);
            _borders = Ui.Button("Borders", () =>
            {
                if (Game.Borders != null) Game.Borders.ShowBorders = !Game.Borders.ShowBorders;
            }, "btn--small");
            bar.Add(_borders);
            bar.Add(Ui.Button("?", () => Ui.Show(_help, !Ui.IsShown(_help)), "btn--small"));
            Root.Add(bar);

            _help = Ui.Element("panel", "help");
            Ui.Header(_help, "Controls", () => Ui.Show(_help, false));
            AddHelp("Move the globe", "drag, or W A S D");
            AddHelp("Zoom", "scroll, or Q and E");
            AddHelp("Select", "click a dot");
            AddHelp("Pause", "Space");
            AddHelp("Game speed", ",  and  .");
            AddHelp("Close panels", "Esc");
            Ui.Show(_help, false);
            Root.Add(_help);

            _toast = Ui.Element("panel", "toast");
            _toastText = Ui.Label("", "toast-text");
            _toast.Add(_toastText);
            Ui.Show(_toast, false);
            Root.Add(_toast);

            _banner = Ui.Element("panel", "banner");
            _banner.Add(Ui.Label(
                "No Cesium ion token, so the Earth imagery can't load. In the Unity editor open " +
                "Cesium > Cesium, choose Connect to Cesium ion, then Token > Create new token.", "warn"));
            Ui.Show(_banner, false);
            Root.Add(_banner);
        }

        private void AddHelp(string action, string keys)
        {
            var value = Ui.Stat(_help, action);
            value.text = keys;
        }

        /// <summary>Shows a short notice above the status bar.</summary>
        public void Toast(string message, float seconds = 5f)
        {
            _toastMessage = message;
            _toastUntil = Time.unscaledTime + seconds;
        }

        public override void Refresh()
        {
            string cursor = Game.CursorPosition.HasValue ? Game.CursorPosition.Value.ToString() : "space";
            if (Game.CursorCountry != null) cursor += "   " + Game.CursorCountry.Name;
            else if (Game.CursorPosition.HasValue) cursor += "   sea";
            double altitude = Game.GlobeCamera != null ? Game.GlobeCamera.AltitudeM : 0;
            Ui.SetText(_status, $"{cursor}      Camera {Format.Km(altitude)}");
            Ui.SetClass(_borders, "btn--active", Game.Borders != null && Game.Borders.ShowBorders);

            // A rocket on its way up takes over the notice until it reaches orbit.
            string message = null;
            if (Game.Ascents.Count > 0)
            {
                var ascent = Game.Ascents[Game.Ascents.Count - 1];
                string what = ascent.Plan.IsSuborbital ? "flying to the edge of space and back" : "climbing to orbit";
                message = $"{ascent.FlightName} {what}  \u00b7  {ascent.Progress(Game.Clock.NowUtc):P0}";
            }
            else if (_toastMessage != null && Time.unscaledTime < _toastUntil)
            {
                message = _toastMessage;
            }
            Ui.Show(_toast, message != null && !Ui.IsShown(_help));
            if (message != null) Ui.SetText(_toastText, message);

            if (Time.unscaledTime >= _nextTokenCheck)
            {
                _nextTokenCheck = Time.unscaledTime + 2f;
                if (_tileset == null) _tileset = Object.FindFirstObjectByType<Cesium3DTileset>();
                bool missingToken = _tileset != null
                    && _tileset.tilesetSource == CesiumDataSource.FromCesiumIon
                    && string.IsNullOrEmpty(_tileset.ionAccessToken)
                    && (_tileset.ionServer == null || string.IsNullOrEmpty(_tileset.ionServer.defaultIonAccessToken));
                Ui.Show(_banner, missingToken);
            }
        }
    }
}
