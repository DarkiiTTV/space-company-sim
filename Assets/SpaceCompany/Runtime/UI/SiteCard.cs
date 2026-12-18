using SpaceCompany.Core.World;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Card in the bottom-left corner with facts about the selected launch site.</summary>
    public sealed class SiteCard : HudPart
    {
        private readonly Estimates _estimates = new Estimates();
        private readonly Label _title, _subtitle;
        private readonly Label _boost, _inclination, _downrange, _lease;
        private readonly Label _rocketHeader, _leo, _sso;

        public SiteCard(PrototypeHud hud) : base(hud, Ui.Element("panel", "card", "card--left"))
        {
            _title = Ui.Header(Root, "", () => Game.SelectSite(null, flyTo: false));
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);

            _boost = Ui.Stat(Root, "Boost from Earth's spin");
            _inclination = Ui.Stat(Root, "Lowest direct inclination");
            _downrange = Ui.Stat(Root, "Downrange");
            _lease = Ui.Stat(Root, "Land lease");

            Root.Add(Ui.Element("divider"));
            _rocketHeader = Ui.Label("", "section");
            Root.Add(_rocketHeader);
            _leo = Ui.Stat(Root, $"Low orbit, {Estimates.LeoAltitudeM / 1000:N0} km");
            _sso = Ui.Stat(Root, $"Sun-synchronous, {Estimates.SsoAltitudeM / 1000:N0} km");

            var actions = Ui.Row("actions");
            actions.Add(Ui.Button("Plan a launch", () => Hud.ShowLaunch(true), "btn--primary"));
            Root.Add(actions);
        }

        public override void Refresh()
        {
            var site = Game.SelectedSite;
            Visible = site != null;
            if (site == null) return;

            Ui.SetText(_title, site.Name);
            Ui.SetText(_subtitle, $"{site.Country}  \u00b7  {site.Position}");
            Ui.SetText(_boost, $"+{site.RotationBonusMps:N0} m/s");
            Ui.SetText(_inclination, $"{site.MinimumInclinationDeg:F1}\u00b0");
            Ui.SetText(_downrange, Describe(site.Downrange));
            Ui.SetText(_lease, Format.Money(site.LandCostMillions));

            var bp = Game.ActiveBlueprint;
            Ui.SetText(_rocketHeader, bp != null ? $"{bp.Name.ToUpperInvariant()} FROM HERE" : "ROCKET FROM HERE");
            if (_estimates.Update(site, bp, Game.AscentLossesFor(bp)))
            {
                Ui.SetText(_leo, Format.Tonnes(_estimates.LeoPayloadKg));
                Ui.SetText(_sso, _estimates.SsoReachable ? Format.Tonnes(_estimates.SsoPayloadKg) : "not reachable");
            }
            else
            {
                Ui.SetText(_leo, "design not flyable");
                Ui.SetText(_sso, "-");
            }
        }

        private static string Describe(DownrangeSafety d)
        {
            switch (d)
            {
                case DownrangeSafety.OpenSea: return "open sea";
                case DownrangeSafety.PartialSea: return "partly sea";
                default: return "over land";
            }
        }
    }
}
