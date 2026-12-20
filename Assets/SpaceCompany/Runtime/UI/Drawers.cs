using System.Collections.Generic;
using SpaceCompany.Core.World;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Drawer on the left listing every launch site. Closed by default.</summary>
    public sealed class SitesDrawer : HudPart
    {
        private readonly List<(LaunchSite site, Button button)> _rows = new List<(LaunchSite, Button)>();

        public SitesDrawer(PrototypeHud hud) : base(hud, Ui.Element("panel", "drawer", "drawer--left"))
        {
            Ui.Header(Root, "Launch sites", () => Visible = false, Core.Graphics.UiIcon.Sites);
            Root.Add(Ui.Label("Pick a site, or click an orange dot on the globe.", "muted", "drawer-hint"));
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("list");
            foreach (var site in LaunchSiteCatalog.All)
            {
                var s = site;
                var button = Ui.Button($"{site.Name}   <color=#8c97aa>{site.Country}</color>",
                    () => Game.SelectSite(s, flyTo: true), "btn--link");
                _rows.Add((site, button));
                list.Add(button);
            }
            Root.Add(list);
            Visible = false;
        }

        public override void Refresh()
        {
            if (!Visible) return;
            bool past = Game.Era == Core.World.GameEra.SpaceRace;
            int year = Game.Clock.NowUtc.Year;
            foreach (var (site, button) in _rows)
            {
                Ui.SetClass(button, "btn--active", Game.SelectedSite == site);
                Ui.Show(button, !past || site.IsOpenIn(year));
            }
        }
    }

    /// <summary>Drawer on the right listing satellites and rockets on their way up.</summary>
    public sealed class SatellitesDrawer : HudPart
    {
        private readonly ScrollView _list;
        private readonly List<(OrbitView view, Toggle toggle, Button button)> _rows = new List<(OrbitView, Toggle, Button)>();
        private readonly List<(AscentView ascent, Label label)> _ascentRows = new List<(AscentView, Label)>();
        private int _builtSatellites = -1, _builtAscents = -1, _builtSession = -1;

        public SatellitesDrawer(PrototypeHud hud) : base(hud, Ui.Element("panel", "drawer", "drawer--right"))
        {
            Ui.Header(Root, "Satellites", () => Visible = false, Core.Graphics.UiIcon.Satellites);
            Root.Add(Ui.Label("Tick to show an orbit. Click a name for details.", "muted", "drawer-hint"));
            _list = new ScrollView(ScrollViewMode.Vertical);
            _list.AddToClassList("list");
            Root.Add(_list);
            Visible = false;
        }

        public override void Refresh()
        {
            if (!Visible) return;
            if (_builtSatellites != Game.OrbitViews.Count || _builtAscents != Game.Ascents.Count || _builtSession != Game.Session) Rebuild();

            foreach (var (view, toggle, button) in _rows)
            {
                toggle.SetValueWithoutNotify(view.ShowOrbit);
                Ui.SetClass(button, "btn--active", Game.SelectedSatellite == view);
            }
            var now = Game.Clock.NowUtc;
            foreach (var (ascent, label) in _ascentRows)
            {
                if (ascent != null) Ui.SetText(label, $"{ascent.FlightName}: climbing, {ascent.Progress(now):P0}");
            }
        }

        private void Rebuild()
        {
            _list.Clear();
            _rows.Clear();
            _ascentRows.Clear();
            _builtSatellites = Game.OrbitViews.Count;
            _builtAscents = Game.Ascents.Count;
            _builtSession = Game.Session;

            foreach (var ascent in Game.Ascents)
            {
                var label = Ui.Label("", "muted", "ascent-row");
                _ascentRows.Add((ascent, label));
                _list.Add(label);
            }

            foreach (var view in Game.OrbitViews)
            {
                var v = view;
                var row = Ui.Row("list-row");
                var toggle = Ui.Toggle("", v.ShowOrbit, e => v.ShowOrbit = e.newValue);
                toggle.AddToClassList("row-toggle");
                bool ours = v.Satellite.Owner == Game.Company.Name;
                var button = Ui.Button(ours ? $"{v.Satellite.Name}   <color=#ffcd78>yours</color>" : v.Satellite.Name,
                    () => Game.SelectSatellite(v), "btn--link");
                button.style.flexGrow = 1;
                row.Add(toggle);
                row.Add(button);
                _rows.Add((v, toggle, button));
                _list.Add(row);
            }
        }
    }
}
