using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Slim bar at the top: date, time warp, cash, and buttons that open the other panels.</summary>
    public sealed class TopBar : HudPart
    {
        private readonly Image _logo;
        private readonly Label _company;
        private readonly Label _clock;
        private readonly Label _warp;
        private readonly Button _pause;
        private readonly Label _funds;
        private readonly Button _finance, _research, _sites, _satellites, _hangar, _launch;

        public TopBar(PrototypeHud hud) : base(hud, Ui.Element("panel", "topbar"))
        {
            _logo = new Image { scaleMode = UnityEngine.ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _logo.AddToClassList("company-logo");
            _company = Ui.Label("", "company-name");
            _clock = Ui.Label("", "clock");
            _pause = Ui.Button("Pause", () => Game.Clock.TogglePause(), "btn--small", "btn--pause");
            var slower = Ui.Button("<<", () => Game.Clock.SlowerWarp(), "btn--small");
            _warp = Ui.Label("", "warp");
            var faster = Ui.Button(">>", () => Game.Clock.FasterWarp(), "btn--small");
            _funds = Ui.Label("", "funds");
            _finance = Ui.Button("Finances", () => Hud.ShowFinance(!Hud.Finance.Visible));
            _research = Ui.Button("Research", () => Hud.ShowResearch(!Hud.Research.Visible));

            _sites = Ui.Button("Sites", () => Hud.Sites.Visible = !Hud.Sites.Visible);
            _satellites = Ui.Button("Satellites", () => Hud.Satellites.Visible = !Hud.Satellites.Visible);
            _hangar = Ui.Button("Hangar", () => Hud.ShowHangar(!Hud.Hangar.Visible));
            _launch = Ui.Button("Launch", () => Hud.ShowLaunch(!Hud.Launch.Visible));

            Root.Add(_logo);
            Root.Add(_company);
            Root.Add(Ui.Element("bar-divider"));
            Root.Add(_clock);
            Root.Add(_pause);
            Root.Add(slower);
            Root.Add(_warp);
            Root.Add(faster);
            Root.Add(Ui.Element("bar-divider"));
            Root.Add(_funds);
            Root.Add(_finance);
            Root.Add(_research);
            Root.Add(Ui.Element("bar-divider"));
            Root.Add(_sites);
            Root.Add(_satellites);
            Root.Add(_hangar);
            Root.Add(_launch);
        }

        public override void Refresh()
        {
            // The logo as designed: badge and name together, or the badge with the name as text.
            var design = Game.Company.Profile?.Logo;
            bool lockup = design != null && design.ShowsName && Game.LockupTexture != null;
            var logo = lockup ? Game.LockupTexture : Game.LogoTexture;
            if (_logo.image != logo)
            {
                _logo.image = logo;
                float height = lockup ? 38 : 30;
                _logo.style.height = height;
                _logo.style.width = logo != null ? height * logo.width / (float)logo.height : height;
                Ui.SetClass(_logo, "logo-plate--light", lockup && LogoTextures.NeedsLightPlate(design));
            }
            Ui.Show(_company, !lockup);
            Ui.SetText(_company, Game.Company.Name);

            var clock = Game.Clock;
            Ui.SetText(_clock, clock.NowUtc.ToString("ddd d MMM yyyy   HH:mm:ss") + " UTC");
            Ui.SetText(_warp, clock.IsPaused ? "paused" : $"{clock.Warp:N0}\u00d7");
            Ui.SetText(_pause, clock.IsPaused ? "Play" : "Pause");
            Ui.SetText(_funds, Format.Money(Game.Company.FundsMillions));
            Ui.SetClass(_funds, "funds--negative", Game.Company.FundsMillions < 0);
            Ui.SetClass(_finance, "btn--active", Hud.Finance.Visible);
            Ui.SetClass(_research, "btn--active", Hud.Research.Visible);
            var research = Game.Company.Research;
            Ui.SetText(_research, research.Active != null
                ? $"Research {research.Progress(Game.Clock.NowUtc) * 100:0}%"
                : $"Research · {research.Science:N0}");

            Ui.SetClass(_sites, "btn--active", Hud.Sites.Visible);
            Ui.SetClass(_satellites, "btn--active", Hud.Satellites.Visible);
            Ui.SetClass(_hangar, "btn--active", Hud.Hangar.Visible);
            Ui.SetClass(_launch, "btn--active", Hud.Launch.Visible);
        }
    }
}
