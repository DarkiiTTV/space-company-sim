using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Runtime.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// The on-screen interface, built with UI Toolkit so text stays sharp at any resolution.
    /// Panels are created in code and styled by Resources/SpaceCompanyUI/SpaceCompany.uss.
    /// </summary>
    [RequireComponent(typeof(SpaceCompanyGame))]
    [DefaultExecutionOrder(100)] // after markers and the camera have moved, so labels don't lag
    public sealed class PrototypeHud : MonoBehaviour
    {
        private const string ThemePath = "SpaceCompanyUI/Theme";
        private const string StyleSheetPath = "SpaceCompanyUI/SpaceCompany";

        private readonly List<HudPart> _parts = new List<HudPart>();
        private UIDocument _document;
        private PanelSettings _panelSettings;
        private VisualElement _root;
        private VisualElement _gameLayer;
        private Func<Vector2, bool> _pointerCheck;
        private Func<bool> _typingCheck;

        public SpaceCompanyGame Game { get; private set; }
        public TopBar TopBar { get; private set; }
        public SiteCard SiteCard { get; private set; }
        public SatelliteCard SatelliteCard { get; private set; }
        public SitesDrawer Sites { get; private set; }
        public SatellitesDrawer Satellites { get; private set; }
        public HangarPanel Hangar { get; private set; }
        public SatelliteDesignerPanel SatelliteDesigner { get; private set; }
        public LaunchPanel Launch { get; private set; }
        public FinancePanel Finance { get; private set; }
        public ResearchPanel Research { get; private set; }
        public MarketPanel Market { get; private set; }
        public ProgrammesPanel Programmes { get; private set; }
        public CrewPanel Crew { get; private set; }
        public StaffPanel Staff { get; private set; }
        public ServicingPanel Servicing { get; private set; }
        public GroundPanel Ground { get; private set; }
        public CompaniesPanel Companies { get; private set; }
        public NetworkPanel Network { get; private set; }
        public FacilitiesPanel Facilities { get; private set; }
        public SavePanel Saves { get; private set; }
        public MusicPanel Music { get; private set; }
        public MarkerLabels Markers { get; private set; }
        public StatusOverlay Status { get; private set; }
        public StartMenu Menu { get; private set; }

        private void Awake()
        {
            Game = GetComponent<SpaceCompanyGame>();

            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.name = "Space Company UI";
            var theme = Resources.Load<ThemeStyleSheet>(ThemePath);
            if (theme == null) Debug.LogWarning($"Space Company: theme not found at Resources/{ThemePath}.tss");
            _panelSettings.themeStyleSheet = theme;
            // Lay out for 1920x1080 and scale to the real screen. UI Toolkit renders text as
            // signed distance fields, so it stays crisp at any scale.
            _panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            _panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panelSettings.match = 0.5f;

            // Create the document inactive so it starts with its panel settings already set.
            var host = new GameObject("Interface");
            host.SetActive(false);
            host.transform.SetParent(transform, false);
            _document = host.AddComponent<UIDocument>();
            _document.panelSettings = _panelSettings;
            host.SetActive(true);
        }

        private void Start()
        {
            var documentRoot = _document.rootVisualElement;
            documentRoot.pickingMode = PickingMode.Ignore;
            // Make sure the document fills the screen so corner-anchored panels land in the corners.
            documentRoot.style.position = Position.Absolute;
            documentRoot.style.left = 0;
            documentRoot.style.top = 0;
            documentRoot.style.right = 0;
            documentRoot.style.bottom = 0;

            var styleSheet = Resources.Load<StyleSheet>(StyleSheetPath);
            if (styleSheet != null) documentRoot.styleSheets.Add(styleSheet);
            else Debug.LogWarning($"Space Company: style sheet not found at Resources/{StyleSheetPath}.uss");

            _root = new VisualElement { name = "space-company-ui", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("sc-root");
            documentRoot.Add(_root);

            // Everything for the running game lives in one layer, hidden while the start menu shows.
            _gameLayer = new VisualElement { name = "game-layer", pickingMode = PickingMode.Ignore };
            _gameLayer.AddToClassList("layer");
            _root.Add(_gameLayer);

            // Order matters: later parts draw on top.
            Markers = Add(new MarkerLabels(this));
            Status = Add(new StatusOverlay(this));
            SiteCard = Add(new SiteCard(this));
            SatelliteCard = Add(new SatelliteCard(this));
            Sites = Add(new SitesDrawer(this));
            Satellites = Add(new SatellitesDrawer(this));
            Hangar = Add(new HangarPanel(this));
            SatelliteDesigner = Add(new SatelliteDesignerPanel(this));
            Launch = Add(new LaunchPanel(this));
            Finance = Add(new FinancePanel(this));
            Research = Add(new ResearchPanel(this));
            Market = Add(new MarketPanel(this));
            Programmes = Add(new ProgrammesPanel(this));
            Crew = Add(new CrewPanel(this));
            Staff = Add(new StaffPanel(this));
            Servicing = Add(new ServicingPanel(this));
            Ground = Add(new GroundPanel(this));
            Companies = Add(new CompaniesPanel(this));
            Network = Add(new NetworkPanel(this));
            Facilities = Add(new FacilitiesPanel(this));
            Saves = Add(new SavePanel(this));
            Music = Add(new MusicPanel(this));
            TopBar = Add(new TopBar(this));

            Menu = new StartMenu(this);
            _root.Add(Menu.Root);

            _pointerCheck = IsPointerOverUi;
            _typingCheck = IsTyping;
            GlobeCameraController.IsPointerOverUi = _pointerCheck;
            InputAdapter.KeyboardCaptured = _typingCheck;
            Game.SatelliteDeployed += OnSatelliteDeployed;
            Game.BoosterFlown += OnBoosterFlown;
            Game.CrewInOrbit += OnCrewInOrbit;
            Game.CrewFlightEnded += OnCrewFlightEnded;
            Game.LaunchFailed += OnLaunchFailed;
            Game.CompanyFounded += OnCompanyFounded;
            Game.ResearchCompleted += OnResearchCompleted;
            Game.Saved += OnSaved;
            Game.CompanyAcquired += OnCompanyAcquired;
        }

        private T Add<T>(T part) where T : HudPart
        {
            _gameLayer.Add(part.Root);
            _parts.Add(part);
            return part;
        }

        /// <summary>Opens or closes the Hangar. Only one big panel is open at a time.</summary>
        public void ShowHangar(bool open) => ShowCenterPanel(Hangar, open);

        /// <summary>Opens or closes the satellite designer. Only one big panel is open at a time.</summary>
        public void ShowSatelliteDesigner(bool open) => ShowCenterPanel(SatelliteDesigner, open);

        /// <summary>Opens or closes the launch planner. Only one big panel is open at a time.</summary>
        public void ShowLaunch(bool open) => ShowCenterPanel(Launch, open);

        /// <summary>Opens or closes the finances. Only one big panel is open at a time.</summary>
        public void ShowFinance(bool open) => ShowCenterPanel(Finance, open);

        /// <summary>Opens or closes the science tree. Only one big panel is open at a time.</summary>
        public void ShowResearch(bool open) => ShowCenterPanel(Research, open);

        /// <summary>Opens or closes the launch market. Only one big panel is open at a time.</summary>
        public void ShowMarket(bool open) => ShowCenterPanel(Market, open);

        /// <summary>Opens or closes the big programmes. Only one big panel is open at a time.</summary>
        public void ShowProgrammes(bool open) => ShowCenterPanel(Programmes, open);

        /// <summary>Opens or closes crewed flights. Only one big panel is open at a time.</summary>
        public void ShowCrew(bool open) => ShowCenterPanel(Crew, open);

        /// <summary>Opens or closes key staff. Only one big panel is open at a time.</summary>
        public void ShowStaff(bool open) => ShowCenterPanel(Staff, open);

        /// <summary>Opens or closes servicers and their jobs. Only one big panel is open at a time.</summary>
        public void ShowServicing(bool open) => ShowCenterPanel(Servicing, open);

        /// <summary>Opens or closes the ground station network. Only one big panel is open at a time.</summary>
        public void ShowGround(bool open) => ShowCenterPanel(Ground, open);

        /// <summary>Opens or closes the list of companies. Only one big panel is open at a time.</summary>
        public void ShowCompanies(bool open) => ShowCenterPanel(Companies, open);

        /// <summary>Opens or closes your connectivity network. Only one big panel is open at a time.</summary>
        public void ShowNetwork(bool open) => ShowCenterPanel(Network, open);

        /// <summary>Opens or closes the buildings. Only one big panel is open at a time.</summary>
        public void ShowFacilities(bool open) => ShowCenterPanel(Facilities, open);

        /// <summary>Opens or closes saving and loading. Only one big panel is open at a time.</summary>
        public void ShowSaves(bool open) => ShowCenterPanel(Saves, open);

        private bool AnyCenterPanel => Hangar.Visible || SatelliteDesigner.Visible || Launch.Visible || Finance.Visible || Research.Visible || Market.Visible ||
                                       Programmes.Visible || Crew.Visible || Staff.Visible || Servicing.Visible || Ground.Visible || Companies.Visible ||
                                       Network.Visible || Facilities.Visible || Saves.Visible;

        private void CloseCenterPanels()
        {
            Hangar.Visible = false;
            SatelliteDesigner.Visible = false;
            Launch.Visible = false;
            Finance.Visible = false;
            Research.Visible = false;
            Market.Visible = false;
            Programmes.Visible = false;
            Crew.Visible = false;
            Staff.Visible = false;
            Servicing.Visible = false;
            Ground.Visible = false;
            Companies.Visible = false;
            Network.Visible = false;
            Facilities.Visible = false;
            Saves.Visible = false;
        }

        private void ShowCenterPanel(HudPart panel, bool open)
        {
            if (open) CloseCenterPanels();
            panel.Visible = open;
        }

        private void LateUpdate()
        {
            if (_root == null || Game == null || Game.Clock == null) return;
            if (InputAdapter.KeyPressed(GameKey.Cancel)) Cancel();

            bool inMenu = Game.State == GameState.Menu;
            Ui.Show(_gameLayer, !inMenu);
            Menu.Visible = inMenu;

            // Clicking the globe while typing ends the typing, so the hotkeys work again.
            if (InputAdapter.DragStarted && IsTyping() && !IsPointerOverUi(InputAdapter.MousePosition))
            {
                (_root.panel.focusController.focusedElement as VisualElement)?.Blur();
            }

            if (inMenu) Menu.Refresh();
            else foreach (var part in _parts) part.Refresh();
        }

        /// <summary>Esc closes the topmost thing: a big panel, then the lists, then the selection.</summary>
        private void Cancel()
        {
            if (Game.State == GameState.Menu)
            {
                Menu.Back();
            }
            else if (Music.Visible)
            {
                Music.Visible = false;
            }
            else if (AnyCenterPanel)
            {
                CloseCenterPanels();
            }
            else if (Sites.Visible || Satellites.Visible)
            {
                Sites.Visible = false;
                Satellites.Visible = false;
            }
            else
            {
                Game.SelectSite(null, flyTo: false);
                Game.SelectSatellite(null);
            }
        }

        private void OnSatelliteDeployed(Core.World.SatelliteInfo satellite) =>
            Status.Toast($"{satellite.Name} reached orbit.");

        private void OnBoosterFlown(Core.Business.LaunchRecord record)
        {
            string booster = $"{record.RocketName} booster B{record.BoosterSerial}";
            string flight = record.BoosterFlight == 1 ? "on its first flight" : $"after flight {record.BoosterFlight}";
            Status.Toast(record.BoosterLanded == true
                ? $"{booster} landed {flight}. It can fly again for the cost of refurbishment."
                : $"{booster} was lost trying to land {flight}. The next flight needs a new booster.", 7f);
        }

        private void OnCrewInOrbit(Core.Market.CrewFlightResult flight)
        {
            var info = flight.Info;
            string who = flight.Test ? "The empty capsule" : $"{flight.Passengers} passenger{(flight.Passengers == 1 ? "" : "s")}";
            string paid = flight.Test ? "" : $" Tickets paid: {Format.Price(flight.RevenueMillions)}.";
            Status.Toast($"{who} reached orbit on the {info.Name.ToLowerInvariant()}. Back on Earth in {info.MissionDays:0} days.{paid}", 8f);
        }

        private void OnCrewFlightEnded(Core.Market.CrewFlightResult flight)
        {
            var info = flight.Info;
            string name = info.Name.ToLowerInvariant();
            string message;
            if (flight.ReachedSpace)
            {
                message = flight.Test
                    ? $"The {name} test capsule landed safely. Every good flight brings the rocket closer to carrying people."
                    : $"The {name} is home: {flight.Passengers} happy passenger{(flight.Passengers == 1 ? "" : "s")}" +
                      (info.IsSuborbital ? $" paid {Format.Price(flight.RevenueMillions)} in tickets." : " landed safely.");
            }
            else if (flight.Test)
            {
                message = $"The {name} test flight was lost with its rocket. No one was aboard.";
            }
            else if (flight.CrewSafe)
            {
                message = $"The rocket failed, but the launch escape system pulled the capsule clear: all {flight.Passengers} aboard are safe. " +
                          "Your reputation suffers and some people leave the waiting lists.";
            }
            else
            {
                message = $"Disaster: the {name} was lost with all {flight.Passengers} aboard. Your crewed flights are grounded for " +
                          $"{Core.Market.ContractMarket.CrewGroundingMonths} months, the waiting lists are empty and your reputation is badly hurt.";
            }
            Status.Toast(message, flight.CrewSafe ? 9f : 15f);
        }

        private Core.Finance.CompanyFinances _watchedBooks;

        private void OnCompanyFounded()
        {
            // A new or loaded game: nothing from the previous one stays open or selected.
            CloseCenterPanels();
            Sites.Visible = false;
            Satellites.Visible = false;
            Launch.SelectContract(null);
            Launch.SelectRocket(null);

            if (_watchedBooks != null) _watchedBooks.QuarterClosed -= OnQuarterClosed;
            _watchedBooks = Game.Company.Finances;
            _watchedBooks.QuarterClosed += OnQuarterClosed;
            WatchMarket(Game.Market);
            WatchFacilities(Game.Company.Facilities);
            WatchProduction(Game.Company);
            if (Game.StartedFromSave)
            {
                Status.Toast($"Loaded “{Game.SaveName}”: {Game.Company.Name}, {Game.Clock.NowUtc:d MMM yyyy}.", 6f);
                return;
            }
            var profile = Game.Company.Profile;
            if (profile == null) return;
            string verb = profile.PresetId != null ? "You're now running" : "Founded";
            Status.Toast($"{verb} {profile.Name}, with headquarters in {profile.HqPlace}, {profile.HqCountry}.", 8f);
        }

        private void OnSaved(string name) => Status.Toast($"Game saved as “{name}”.", 4f);

        private void OnCompanyAcquired(Core.Market.Acquisition deal) =>
            Status.Toast($"You bought {deal.CompanyName} for {Format.Money(deal.PriceMillions)}. It brings {deal.Summary}.", 10f);

        private Core.Buildings.Facilities _watchedFacilities;

        private void WatchFacilities(Core.Buildings.Facilities facilities)
        {
            if (_watchedFacilities != null)
            {
                _watchedFacilities.Completed -= OnFacilityCompleted;
                _watchedFacilities.Deteriorated -= OnFacilityDeteriorated;
            }
            _watchedFacilities = facilities;
            if (facilities == null) return;
            facilities.Completed += OnFacilityCompleted;
            facilities.Deteriorated += OnFacilityDeteriorated;
        }

        private Core.Business.Company _watchedProduction;

        private void WatchProduction(Core.Business.Company company)
        {
            if (_watchedProduction != null)
            {
                _watchedProduction.SatellitesBuilt -= OnSatellitesBuilt;
                _watchedProduction.StaffLeft -= OnStaffLeft;
                _watchedProduction.StaffWantsRaise -= OnStaffWantsRaise;
            }
            _watchedProduction = company;
            if (company == null) return;
            company.SatellitesBuilt += OnSatellitesBuilt;
            company.StaffLeft += OnStaffLeft;
            company.StaffWantsRaise += OnStaffWantsRaise;
        }

        private void OnStaffLeft(Core.Business.StaffMember member, string reason) =>
            Status.Toast($"{member.Name}, your {member.Title.ToLowerInvariant()}, {reason}. Hire someone new in Staff.", 10f);

        private void OnStaffWantsRaise(Core.Business.StaffMember member) =>
            Status.Toast($"{member.Name}, your {member.Title.ToLowerInvariant()}, wants a raise to {Format.Price(member.MarketSalaryMillions)} a month " +
                         "and may leave for a rival soon. See Staff.", 9f);

        private void OnWorldEventStarted(Core.Market.WorldEvent e)
        {
            // History that changes nothing for the company is shown briefly; events that do, longer.
            bool news = e.Kind == Core.Market.WorldEventKind.News;
            Status.Toast(news ? $"{e.StartUtc:yyyy}: {e.Title}. {e.Text}" : $"{e.Title}. {e.Text}", news ? 8f : 11f);
        }

        private void OnWorldEventEnded(Core.Market.WorldEvent e)
        {
            if (e.Kind == Core.Market.WorldEventKind.News || e.Kind == Core.Market.WorldEventKind.SolarStorm) return;
            Status.Toast($"Over: {e.Title.Substring(0, 1).ToLowerInvariant()}{e.Title.Substring(1)}.", 6f);
        }

        private void OnSatellitesBuilt(Core.Spacecraft.SatelliteDesign design, int count)
        {
            int ready = Game.Company.StoredCount(design);
            string what = count == 1 ? $"A {design.Name} satellite is finished" : $"{count} {design.Name} satellites are finished";
            Status.Toast($"{what}: {ready} ready to launch. Fly them from the Launch planner.", 6f);
        }

        private void OnFacilityCompleted(Core.Buildings.Facility f, Core.Buildings.ModuleSpec module)
        {
            string what = module != null ? $"The {module.Name.ToLowerInvariant()} at your {f.Name.ToLowerInvariant()} is ready. {module.Effect}"
                : f.IsModular ? $"Your {f.Name.ToLowerInvariant()} is ready. Add modules to it in Facilities."
                : $"{f.Name} is ready at level {f.Level}. {Core.Buildings.FacilityCatalog.PadEffect(f.Level)}";
            Status.Toast(what, 8f);
        }

        private void OnLaunchFailed(string flight, string payload, string client, string cause)
        {
            string lost = client != null ? $"{client}'s {payload} was lost; they won't pay the rest and your reputation suffers."
                : $"{payload} was lost.";
            Status.Toast($"{flight} failed: {cause}. {lost}", 10f);
        }

        private void OnFacilityDeteriorated(Core.Buildings.Facility f) =>
            Status.Toast(f.Status == Core.Buildings.FacilityStatus.OutOfService
                ? $"{f.Name} is out of service ({f.Condition:0}%). Repair it in Facilities."
                : $"{f.Name} is wearing out ({f.Condition:0}%) and works less well. Repair it in Facilities.", 8f);

        private Core.Market.ContractMarket _watchedMarket;

        private void WatchMarket(Core.Market.ContractMarket market)
        {
            if (_watchedMarket != null)
            {
                _watchedMarket.PlayerWon -= OnContractWon;
                _watchedMarket.PlayerLost -= OnContractLost;
                _watchedMarket.PlayerMissedDeadline -= OnContractMissed;
                _watchedMarket.PlayerCompleted -= OnContractCompleted;
                _watchedMarket.OfferReceived -= OnOfferReceived;
                _watchedMarket.NetworkMonthClosed -= OnNetworkMonth;
                _watchedMarket.ProgrammeAnnounced -= OnProgrammeAnnounced;
                _watchedMarket.PlayerWonLot -= OnLotWon;
                _watchedMarket.PlayerLostLot -= OnLotLost;
                _watchedMarket.PlayerFinishedLot -= OnLotFinished;
                _watchedMarket.WorldEventStarted -= OnWorldEventStarted;
                _watchedMarket.WorldEventEnded -= OnWorldEventEnded;
                _watchedMarket.ServicerBuilt -= OnServicerBuilt;
                _watchedMarket.ServicerRetired -= OnServicerRetired;
                _watchedMarket.ServiceJobDone -= OnServiceJobDone;
                _watchedMarket.ServiceJobFailed -= OnServiceJobFailed;
                _watchedMarket.GroundStationReady -= OnGroundStationReady;
            }
            _watchedMarket = market;
            if (market == null) return;
            market.PlayerWon += OnContractWon;
            market.PlayerLost += OnContractLost;
            market.PlayerMissedDeadline += OnContractMissed;
            market.PlayerCompleted += OnContractCompleted;
            market.OfferReceived += OnOfferReceived;
            market.NetworkMonthClosed += OnNetworkMonth;
            market.ProgrammeAnnounced += OnProgrammeAnnounced;
            market.PlayerWonLot += OnLotWon;
            market.PlayerLostLot += OnLotLost;
            market.PlayerFinishedLot += OnLotFinished;
            market.WorldEventStarted += OnWorldEventStarted;
            market.WorldEventEnded += OnWorldEventEnded;
            market.ServicerBuilt += OnServicerBuilt;
            market.ServicerRetired += OnServicerRetired;
            market.ServiceJobDone += OnServiceJobDone;
            market.ServiceJobFailed += OnServiceJobFailed;
            market.GroundStationReady += OnGroundStationReady;
        }

        private void OnServicerBuilt(Core.Market.Servicer s) =>
            Status.Toast($"{s.Info.Name} {s.Name} is built and waiting for a rocket. Launch it from Servicing.", 7f);

        private void OnServicerRetired(Core.Market.Servicer s)
        {
            Game.RemoveCompanySatellite(s.Name);
            if (s.Status == Core.Market.ServicerStatus.Retired) Status.Toast($"{s.Name} {s.RetiredWhy}.", 7f);
        }

        private void OnServiceJobDone(Core.Market.ServiceJob job)
        {
            string paid = job.Kind == Core.Market.ServiceJobKind.LifeExtension
                ? $"Its {job.Months / 12} years of life extension are over."
                : $"{job.ClientName} paid {Format.Money(job.PaymentMillions)}.";
            Status.Toast($"{job.KindName} done: {job.Target}. {paid}", 8f);
        }

        private void OnServiceJobFailed(Core.Market.ServiceJob job) =>
            Status.Toast($"{job.KindName} for {job.ClientName} went wrong: the servicer had to back away, burning propellant. " +
                         "The client went elsewhere and your reputation suffers.", 10f);

        private void OnGroundStationReady(Core.Market.GroundStation station) =>
            Status.Toast($"Your ground station at {station.Name} now has {station.Antennas} working antenna{(station.Antennas == 1 ? "" : "s")}.", 6f);

        private void OnProgrammeAnnounced(Core.Market.Programme p)
        {
            // The game's first programme is there from day one: no need to announce it.
            if (p.AnnouncedUtc <= Game.Market.ProgrammeEpochUtc) return;
            Status.Toast($"{p.Agency} announced {p.Name}: {p.Lots.Count} lots, bids close {p.Lots.Min(l => l.BidsCloseUtc):d MMM yyyy}. See Programmes.", 10f);
        }

        private void OnLotWon(Core.Market.ProgrammeLot lot)
        {
            var award = lot.PlayerAward;
            Status.Toast(lot.Kind == Core.Market.LotKind.Development
                ? $"You won {lot.Name} for {lot.Programme.Name}: {Format.Money(award.PriceMillions)} a year for {lot.Years} years."
                : $"You won {lot.Name} for {lot.Programme.Name}: {lot.Flights} flights at {Format.Money(award.PriceMillions)} each. " +
                  "They are in your Market contracts.", 10f);
        }

        private void OnLotLost(Core.Market.ProgrammeLot lot) =>
            Status.Toast($"You didn't win {lot.Name} for {lot.Programme.Name}: it went to " +
                         $"{string.Join(" and ", lot.Awards.Select(a => a.CompanyName))}.", 8f);

        private void OnLotFinished(Core.Market.ProgrammeLot lot) =>
            Status.Toast($"Your {lot.Name} work for {lot.Programme.Name} is done. Your reputation grows.", 8f);

        private void OnNetworkMonth(Core.Network.NetworkMonth month)
        {
            if (month?.Milestone != null) Status.Toast($"Your network passed {month.Milestone}. Your reputation grows.", 8f);
        }

        private void OnOfferReceived(Core.Market.SeriesOffer offer) =>
            Status.Toast($"{offer.ClientName} offers you a long-term deal: {offer.Launches} launches for {Format.Money(offer.TotalValueMillions)}. " +
                         $"See Market, open until {offer.ExpiresUtc:d MMM yyyy}.", 10f);

        private void OnContractCompleted(Core.Market.ClientContract c) =>
            Status.Toast(c.Type == Core.Market.ContractType.SatelliteBuild
                ? $"Delivered {c.PayloadName} to {c.ClientName}: {Format.Money(c.PriceMillions - c.AdvanceMillions)} paid."
                : $"Your {c.PayloadName} service for {c.ClientName} has ended. It earned {Format.Money(c.TotalValueMillions)}.", 8f);

        private void OnContractWon(Core.Market.ClientContract c)
        {
            switch (c.Type)
            {
                case Core.Market.ContractType.SatelliteBuild:
                    Status.Toast($"You won the {c.ClientName} order: build {c.PayloadName} for {Format.Money(c.PriceMillions)}. " +
                                 $"Production has started; it's due {c.LaunchByUtc:d MMM yyyy}.", 9f);
                    break;
                case Core.Market.ContractType.Service:
                    Status.Toast($"You won the {c.ClientName} contract: {c.PayloadName} at {Format.Money(c.PriceMillions)} a month " +
                                 $"until {c.LaunchByUtc:d MMM yyyy}.", 9f);
                    break;
                default:
                    Status.Toast($"You won the {c.ClientName} contract: {c.PayloadName} for {Format.Money(c.PriceMillions)}. " +
                                 $"{Format.Money(c.AdvanceMillions)} paid now; launch by {c.LaunchByUtc:d MMM yyyy}.", 9f);
                    break;
            }
        }

        private void OnContractLost(Core.Market.ClientContract c) =>
            Status.Toast(c.WinnerName != null
                ? $"{c.WinnerName} won the {c.ClientName} contract at {Format.Money(c.PriceMillions)}."
                : $"{c.ClientName} cancelled its {c.PayloadName} contract.", 7f);

        private void OnContractMissed(Core.Market.ClientContract c) =>
            Status.Toast(c.Type == Core.Market.ContractType.Service
                ? $"Your satellites can no longer serve {c.ClientName}. Penalty paid: {Format.Money(c.PenaltyMillions)}."
                : $"Missed the deadline for {c.ClientName}. Penalty paid: {Format.Money(c.PenaltyMillions)}.", 9f);

        private void OnResearchCompleted(Core.Research.TechNode node) =>
            Status.Toast(node.IsFuture ? $"Research complete: {node.Name}." : $"Research complete: {node.Name}. {node.Effect}", 7f);

        private void OnQuarterClosed(Core.Finance.QuarterReport report)
        {
            var books = Game.Company.Finances;
            double runway = books.RunwayMonths;
            string warning = runway < RunwayWarningMonths
                ? $" At this rate the cash lasts about {System.Math.Max(0, runway):0} month{(runway >= 0.5 && runway < 1.5 ? "" : "s")}: investors and lenders have offers in Finances."
                : "";
            Status.Toast($"{report.Label} closed: revenue {Format.Money(report.Revenue)}, net income {Format.Change(report.NetIncome)}. " +
                         $"Cash {Format.Money(report.CashEnd)}.{warning}", warning.Length > 0 ? 12f : 7f);
        }

        /// <summary>Below this many months of cash, the quarter report and the top bar warn the player.</summary>
        public const double RunwayWarningMonths = 12;

        /// <summary>True when the mouse is over a panel or button (screen position, bottom-left origin).</summary>
        private bool IsPointerOverUi(Vector2 screenPosition)
        {
            var panel = _root?.panel;
            if (panel == null) return false;
            Vector2 point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            var picked = panel.Pick(point);
            if (picked == null) return false;
            // The full-screen containers ignore the mouse; anything else (including open dropdown menus) counts.
            for (var e = _root; e != null; e = e.parent)
            {
                if (picked == e) return false;
            }
            return true;
        }

        /// <summary>True while a text box has keyboard focus.</summary>
        private bool IsTyping()
        {
            var focused = _root?.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null);
        }

        private void OnDestroy()
        {
            if (Game != null)
            {
                Game.SatelliteDeployed -= OnSatelliteDeployed;
                Game.BoosterFlown -= OnBoosterFlown;
                Game.CrewInOrbit -= OnCrewInOrbit;
                Game.CrewFlightEnded -= OnCrewFlightEnded;
                Game.LaunchFailed -= OnLaunchFailed;
                Game.CompanyFounded -= OnCompanyFounded;
                Game.ResearchCompleted -= OnResearchCompleted;
                Game.Saved -= OnSaved;
            }
            if (_watchedBooks != null) _watchedBooks.QuarterClosed -= OnQuarterClosed;
            WatchMarket(null);
            WatchFacilities(null);
            WatchProduction(null);
            if (GlobeCameraController.IsPointerOverUi == _pointerCheck) GlobeCameraController.IsPointerOverUi = null;
            if (InputAdapter.KeyboardCaptured == _typingCheck) InputAdapter.KeyboardCaptured = null;
            if (_panelSettings != null) Destroy(_panelSettings);
        }
    }
}
