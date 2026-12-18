using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Orbits;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Card in the bottom-right corner with the selected satellite's orbit.</summary>
    public sealed class SatelliteCard : HudPart
    {
        private readonly Label _title, _owner;
        private readonly Label _altitude, _apsides, _inclination, _period, _over;
        private readonly Toggle _orbit, _track;

        public SatelliteCard(PrototypeHud hud) : base(hud, Ui.Element("panel", "card", "card--right"))
        {
            _title = Ui.Header(Root, "", () => Game.SelectSatellite(null));
            _owner = Ui.Label("", "subtitle");
            Root.Add(_owner);

            _altitude = Ui.Stat(Root, "Altitude now");
            _apsides = Ui.Stat(Root, "Perigee / apogee");
            _inclination = Ui.Stat(Root, "Inclination");
            _period = Ui.Stat(Root, "Period");
            _over = Ui.Stat(Root, "Over");

            Root.Add(Ui.Element("divider"));
            var toggles = Ui.Row("actions");
            _orbit = Ui.Toggle("Orbit", true, e => { if (Game.SelectedSatellite != null) Game.SelectedSatellite.ShowOrbit = e.newValue; });
            _track = Ui.Toggle("Ground track", true, e => { if (Game.SelectedSatellite != null) Game.SelectedSatellite.ShowGroundTrack = e.newValue; });
            toggles.Add(_orbit);
            toggles.Add(_track);
            toggles.Add(Ui.Element("spacer"));
            toggles.Add(Ui.Button("Look at", LookAt));
            Root.Add(toggles);
        }

        private void LookAt()
        {
            var sel = Game.SelectedSatellite;
            if (sel == null || Game.GlobeCamera == null) return;
            var sub = GroundTrack.SubSatellitePoint(sel.Satellite.Orbit, Game.Clock.NowUtc);
            Game.GlobeCamera.FlyTo(sub.LatitudeDeg, sub.LongitudeDeg, System.Math.Max(Game.GlobeCamera.AltitudeM, sub.HeightM * 3));
        }

        public override void Refresh()
        {
            var sel = Game.SelectedSatellite;
            Visible = sel != null;
            if (sel == null) return;

            var orbit = sel.Satellite.Orbit;
            var sub = GroundTrack.SubSatellitePoint(orbit, Game.Clock.NowUtc);
            Ui.SetText(_title, sel.Satellite.Name);
            Ui.SetText(_owner, sel.Satellite.Owner);
            Ui.SetText(_altitude, Format.Km(sub.HeightM));
            Ui.SetText(_apsides, $"{orbit.PeriapsisAltitudeM / 1000:N0} / {orbit.ApoapsisAltitudeM / 1000:N0} km");
            Ui.SetText(_inclination, $"{orbit.InclinationDeg:F1}\u00b0");
            Ui.SetText(_period, Format.Duration(orbit.PeriodSeconds));
            Ui.SetText(_over, new GeodeticPosition(sub.LatitudeDeg, sub.LongitudeDeg).ToString());
            _orbit.SetValueWithoutNotify(sel.ShowOrbit);
            _track.SetValueWithoutNotify(sel.ShowGroundTrack);
        }
    }
}
