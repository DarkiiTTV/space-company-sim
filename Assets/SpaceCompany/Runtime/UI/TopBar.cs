using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Graphics;
using SpaceCompany.Core.Research;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The bar at the top: the company, the date and game speed, cash, and icon buttons that open the other panels.
    /// Grouped into sections: company · time · money · panels (company, world, rockets).
    /// </summary>
    public sealed class TopBar : HudPart
    {
        private sealed class NavButton
        {
            public Button Button;
            public Label Label;
            public Label Badge;
            public VisualElement Dot;
            public VisualElement Progress;
            public VisualElement ProgressFill;
        }

        private readonly Image _logo;
        private readonly Label _company;
        private readonly Label _date, _time;
        private readonly Button _pause;
        private readonly VisualElement _pauseIcon;
        private readonly Label _warp;
        private readonly Label _cash;
        private readonly Label _cashCaption;
        private readonly Label _netCaption, _net;
        private readonly Label _reputation;
        private readonly NavButton _finance, _research, _market, _programmes, _crew, _staff, _servicing, _ground, _network, _companies, _facilities, _sites, _satellites, _hangar, _launch, _saves, _music;
        private readonly HashSet<int> _seenContracts = new HashSet<int>();
        private string _researchKey;
        private bool _researchReady;
        private object _seenMarket;
        private int _toFlyVersion = -1;
        private int _toFly;

        public TopBar(PrototypeHud hud) : base(hud, Ui.Element("panel", "topbar"))
        {
            // Company
            var brand = Ui.Row("topbar-section", "topbar-brand");
            _logo = new Image { scaleMode = UnityEngine.ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _logo.AddToClassList("company-logo");
            _company = Ui.Label("", "company-name");
            brand.Add(_logo);
            brand.Add(_company);
            Root.Add(brand);
            Root.Add(Ui.Element("bar-divider"));

            // Date and game speed
            var time = Ui.Row("topbar-section", "topbar-time");
            var stack = Ui.Element("topbar-stack", "topbar-clock");
            _date = Ui.Label("", "topbar-date");
            _time = Ui.Label("", "topbar-sub");
            stack.Add(_date);
            stack.Add(_time);
            time.Add(stack);

            var speed = Ui.Row("speed-control");
            _pause = IconButton(UiIcon.Pause, () => Game.TogglePause(), out _pauseIcon);
            speed.Add(_pause);
            speed.Add(IconButton(UiIcon.Slower, () => Game.Slower(), out _));
            _warp = Ui.Label("", "speed-value");
            speed.Add(_warp);
            speed.Add(IconButton(UiIcon.Faster, () => Game.Faster(), out _));
            time.Add(speed);
            Root.Add(time);
            Root.Add(Ui.Element("bar-divider"));

            // Money
            var money = Ui.Element("topbar-section", "topbar-stack", "topbar-cash");
            _cashCaption = Ui.Label("CASH", "topbar-caption");
            money.Add(_cashCaption);
            money.RegisterCallback<ClickEvent>(_ => Hud.ShowFinance(!Hud.Finance.Visible));
            _cash = Ui.Label("", "funds");
            money.Add(_cash);
            Root.Add(money);

            // Net earnings of the quarter so far, green or red. Opens the finances.
            var quarter = Ui.Element("topbar-section", "topbar-stack", "topbar-net");
            _netCaption = Ui.Label("", "topbar-caption");
            _net = Ui.Label("", "net-value");
            quarter.Add(_netCaption);
            quarter.Add(_net);
            quarter.RegisterCallback<ClickEvent>(_ => Hud.ShowFinance(!Hud.Finance.Visible));
            Root.Add(quarter);

            // Reputation: clients pick on it, and long-term deals come with it.
            var standing = Ui.Element("topbar-section", "topbar-stack", "topbar-rep");
            standing.Add(Ui.Label("REPUTATION", "topbar-caption"));
            _reputation = Ui.Label("", "reputation-value");
            standing.Add(_reputation);
            Root.Add(standing);
            Root.Add(Ui.Element("bar-divider"));

            // Panels: running the company, the world, the rockets.
            var nav = Ui.Row("topbar-section", "topbar-nav");
            _finance = Nav(nav, UiIcon.Finances, "Finances", () => Hud.ShowFinance(!Hud.Finance.Visible));
            _research = Nav(nav, UiIcon.Research, "Research", () => Hud.ShowResearch(!Hud.Research.Visible));
            _market = Nav(nav, UiIcon.Market, "Market", () => Hud.ShowMarket(!Hud.Market.Visible));
            _programmes = Nav(nav, UiIcon.Programmes, "Programmes", () => Hud.ShowProgrammes(!Hud.Programmes.Visible));
            _crew = Nav(nav, UiIcon.Crew, "Crew", () => Hud.ShowCrew(!Hud.Crew.Visible));
            _staff = Nav(nav, UiIcon.Staff, "Staff", () => Hud.ShowStaff(!Hud.Staff.Visible));
            _servicing = Nav(nav, UiIcon.Servicing, "Servicing", () => Hud.ShowServicing(!Hud.Servicing.Visible));
            _ground = Nav(nav, UiIcon.Dish, "Ground", () => Hud.ShowGround(!Hud.Ground.Visible));
            _network = Nav(nav, UiIcon.Network, "Network", () => Hud.ShowNetwork(!Hud.Network.Visible));
            _companies = Nav(nav, UiIcon.Companies, "Companies", () => Hud.ShowCompanies(!Hud.Companies.Visible));
            nav.Add(Ui.Element("nav-divider"));
            _facilities = Nav(nav, UiIcon.Facilities, "Facilities", () => Hud.ShowFacilities(!Hud.Facilities.Visible));
            _sites = Nav(nav, UiIcon.Sites, "Sites", () => Hud.Sites.Visible = !Hud.Sites.Visible);
            _satellites = Nav(nav, UiIcon.Satellites, "Satellites", () => Hud.Satellites.Visible = !Hud.Satellites.Visible);
            nav.Add(Ui.Element("nav-divider"));
            _hangar = Nav(nav, UiIcon.Hangar, "Hangar", () =>
            {
                bool open = Hud.Hangar.Visible || Hud.SatelliteDesigner.Visible;
                if (open) Hud.ShowHangar(false);
                if (open) Hud.ShowSatelliteDesigner(false);
                else Hud.ShowHangar(true);
            });
            _launch = Nav(nav, UiIcon.Launch, "Launch", () => Hud.ShowLaunch(!Hud.Launch.Visible));
            nav.Add(Ui.Element("nav-divider"));
            _saves = Nav(nav, UiIcon.Save, "Save", () => Hud.ShowSaves(!Hud.Saves.Visible));
            _music = Nav(nav, UiIcon.Music, "Music", () => Hud.Music.Visible = !Hud.Music.Visible);
            Root.Add(nav);
        }

        private static Button IconButton(UiIcon icon, Action onClick, out VisualElement iconElement)
        {
            var button = Ui.Button("", onClick, "speed-btn");
            iconElement = Ui.Icon(icon, "speed-icon");
            button.Add(iconElement);
            return button;
        }

        private static NavButton Nav(VisualElement parent, UiIcon icon, string text, Action onClick)
        {
            var nav = new NavButton { Button = Ui.Button("", onClick, "nav-btn") };
            var iconWrap = Ui.Element("nav-icon-wrap");
            iconWrap.pickingMode = PickingMode.Ignore;
            iconWrap.Add(Ui.Icon(icon, "nav-icon"));
            nav.Badge = Ui.Label("", "nav-badge");
            nav.Badge.pickingMode = PickingMode.Ignore;
            Ui.Show(nav.Badge, false);
            iconWrap.Add(nav.Badge);
            nav.Dot = Ui.Element("nav-dot");
            nav.Dot.pickingMode = PickingMode.Ignore;
            Ui.Show(nav.Dot, false);
            iconWrap.Add(nav.Dot);
            nav.Button.Add(iconWrap);

            nav.Label = Ui.Label(text, "nav-label");
            nav.Label.pickingMode = PickingMode.Ignore;
            nav.Button.Add(nav.Label);

            nav.Progress = Ui.Element("nav-progress");
            nav.Progress.pickingMode = PickingMode.Ignore;
            nav.ProgressFill = Ui.Element("nav-progress-fill");
            nav.Progress.Add(nav.ProgressFill);
            Ui.Show(nav.Progress, false);
            nav.Button.Add(nav.Progress);
            parent.Add(nav.Button);
            return nav;
        }

        public override void Refresh()
        {
            RefreshLogo();

            var clock = Game.Clock;
            Ui.SetText(_date, clock.NowUtc.ToString("ddd d MMM yyyy"));
            // Hours only: minutes and seconds just flicker at these speeds.
            Ui.SetText(_time, clock.WatchingLaunch ? clock.NowUtc.ToString("HH:mm") + " UTC" : clock.NowUtc.ToString("HH:00") + " UTC");
            Ui.SetText(_warp, clock.SpeedName);
            Ui.SetClass(_warp, "speed-value--paused", clock.IsPaused);
            Ui.SetIcon(_pauseIcon, clock.IsPaused ? UiIcon.Play : UiIcon.Pause);
            Ui.SetClass(_pause, "speed-btn--paused", clock.IsPaused);

            Ui.SetText(_cash, Format.Money(Game.Company.FundsMillions));
            Ui.SetClass(_cash, "funds--negative", Game.Company.FundsMillions < 0);
            // Running out: the caption says how long the cash lasts at the current burn.
            double runway = Game.Company.Finances.RunwayMonths;
            bool short_ = runway < PrototypeHud.RunwayWarningMonths;
            Ui.SetText(_cashCaption, short_ ? $"CASH · {System.Math.Max(0, runway):0} MO LEFT" : "CASH");
            Ui.SetClass(_cashCaption, "topbar-caption--warn", short_);
            RefreshNet();
            if (Game.Market != null)
            {
                double reputation = Game.Market.PlayerReputation;
                Ui.SetText(_reputation, $"{reputation:0}  {Core.Market.ReputationInfo.Label(reputation)}");
                Ui.SetClass(_reputation, "reputation-value--deals", reputation >= Core.Market.ContractMarket.SeriesMinReputation);
            }

            SetActive(_finance, Hud.Finance.Visible);
            SetActive(_research, Hud.Research.Visible);
            SetActive(_market, Hud.Market.Visible);
            SetActive(_programmes, Hud.Programmes.Visible);
            SetActive(_crew, Hud.Crew.Visible);
            SetActive(_staff, Hud.Staff.Visible);
            SetActive(_servicing, Hud.Servicing.Visible);
            SetActive(_ground, Hud.Ground.Visible);
            // Only companies that can do the work see these: servicers need docking know-how, stations need ground-station know-how.
            var research = Game.Company.Research;
            Ui.Show(_servicing.Button, research.Knows(Core.Research.Tech.AutonomousDocking) && Game.Market != null && Game.Market.ServicingVisible);
            Ui.Show(_ground.Button, research.Knows(Core.Research.Tech.GroundStations) || (Game.Market?.GroundStations.Count ?? 0) > 0);
            RefreshProgrammes();
            SetActive(_network, Hud.Network.Visible);
            SetActive(_companies, Hud.Companies.Visible);
            SetActive(_facilities, Hud.Facilities.Visible);
            RefreshFacilities();
            SetActive(_sites, Hud.Sites.Visible);
            SetActive(_satellites, Hud.Satellites.Visible);
            SetActive(_hangar, Hud.Hangar.Visible || Hud.SatelliteDesigner.Visible);
            SetActive(_launch, Hud.Launch.Visible);
            SetActive(_saves, Hud.Saves.Visible);
            SetActive(_music, Hud.Music.Visible);
            Ui.SetClass(_music.Button, "nav-btn--muted", Game.Music != null && !Game.Music.On);

            RefreshResearch();
            RefreshMarket();
        }

        /// <summary>This quarter's net earnings so far: green when the company is making money, red when it's losing it.</summary>
        private void RefreshNet()
        {
            var quarter = Game.Company.Finances.CurrentQuarter;
            double net = quarter?.NetIncome ?? 0;
            bool flat = System.Math.Abs(net) < 0.05;
            Ui.SetText(_netCaption, quarter != null ? $"{quarter.Quarter.Label.ToUpperInvariant()} NET" : "QUARTER NET");
            Ui.SetText(_net, flat ? Format.Money(0) : Format.Change(net));
            Ui.SetClass(_net, "net-value--up", !flat && net > 0);
            Ui.SetClass(_net, "net-value--down", !flat && net < 0);
        }

        private void RefreshLogo()
        {
            // The logo as designed: badge and name together, or the badge with the name as text.
            var design = Game.Company.Profile?.Logo;
            bool lockup = design != null && design.ShowsName && Game.LockupTexture != null;
            var logo = lockup ? Game.LockupTexture : Game.LogoTexture;
            if (_logo.image != logo)
            {
                _logo.image = logo;
                float height = lockup ? 34 : 30;
                _logo.style.height = height;
                _logo.style.width = logo != null ? height * logo.width / (float)logo.height : height;
                Ui.SetClass(_logo, "logo-plate--light", lockup && LogoTextures.NeedsLightPlate(design));
            }
            Ui.Show(_company, !lockup);
            Ui.SetText(_company, Game.Company.Name);
        }

        /// <summary>A progress line while a project runs; a dot when the team is idle and something can be started.</summary>
        private void RefreshResearch()
        {
            var research = Game.Company.Research;
            bool running = research.Active != null;
            Ui.Show(_research.Progress, running);
            if (running) _research.ProgressFill.style.width = Length.Percent((float)(research.Progress(Game.Clock.NowUtc) * 100));

            string key = $"{research.Version}|{(int)research.Science}|{research.Slots}";
            if (key != _researchKey)
            {
                _researchKey = key;
                _researchReady = research.HasFreeSlot && TechTree.All.Any(n => !n.IsFuture && research.WhyNot(n) == null);
            }
            Ui.Show(_research.Dot, _researchReady);
        }

        /// <summary>The badge shows contracts waiting for your launch, or new contracts you haven't looked at yet.</summary>
        private void RefreshMarket()
        {
            var market = Game.Market;
            if (market == null)
            {
                Ui.Show(_market.Badge, false);
                return;
            }
            if (_seenMarket != market)
            {
                _seenMarket = market;
                _seenContracts.Clear();
                _toFlyVersion = -1;
            }
            if (Hud.Market.Visible)
            {
                foreach (var c in market.Open) _seenContracts.Add(c.Id);
            }
            if (_toFlyVersion != market.Version)
            {
                _toFlyVersion = market.Version;
                _toFly = market.PlayerLaunchesDueNext.Count();
            }
            int toFly = _toFly;
            int unseen = 0;
            foreach (var c in market.Open)
            {
                if (!_seenContracts.Contains(c.Id)) unseen++;
            }
            int shown = toFly > 0 ? toFly : unseen;
            Ui.Show(_market.Badge, shown > 0);
            Ui.SetText(_market.Badge, shown > 9 ? "9+" : shown.ToString());
            Ui.SetClass(_market.Badge, "nav-badge--quiet", toFly == 0);
        }

        private float _programmesCheckedAt = float.NegativeInfinity;
        private bool _programmesReady;

        /// <summary>A dot on Programmes while a lot is taking bids that the company could do and hasn't bid on.</summary>
        private void RefreshProgrammes()
        {
            var market = Game.Market;
            if (market == null)
            {
                Ui.Show(_programmes.Dot, false);
                return;
            }
            if (UnityEngine.Time.unscaledTime - _programmesCheckedAt > 1f)
            {
                _programmesCheckedAt = UnityEngine.Time.unscaledTime;
                _programmesReady = market.Programmes.SelectMany(p => p.Lots)
                    .Any(l => l.IsOpen && l.PlayerBidMillions == null && market.LotCapabilityProblem(l) == null);
            }
            Ui.Show(_programmes.Dot, _programmesReady);
        }

        /// <summary>A dot on Facilities when a building is worn or out of service.</summary>
        private void RefreshFacilities()
        {
            var facilities = Game.Company.Facilities;
            if (facilities.Version != _facilitiesVersion || facilities != _facilitiesSeen)
            {
                _facilitiesVersion = facilities.Version;
                _facilitiesSeen = facilities;
                _facilitiesNeedRepair = facilities.All.Any(f => f.Level > 0 && f.Condition < Core.Buildings.FacilityCatalog.WornBelow);
            }
            Ui.Show(_facilities.Dot, _facilitiesNeedRepair);
        }

        private int _facilitiesVersion = -1;
        private object _facilitiesSeen;
        private bool _facilitiesNeedRepair;

        private static void SetActive(NavButton nav, bool active) => Ui.SetClass(nav.Button, "nav-btn--active", active);
    }
}
