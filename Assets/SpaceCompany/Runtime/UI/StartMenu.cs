using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Graphics;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Title screen, then the new-game setup: either found your own start-up (name, logo, headquarters
    /// picked on the globe, starting money) or take over a real launch company.
    /// </summary>
    public sealed class StartMenu : HudPart
    {
        private const int TileSize = 64;
        private const double NearestCityRangeM = 150_000;

        private readonly System.Random _random = new System.Random();
        private readonly VisualElement _title;
        private readonly VisualElement _setup;
        private readonly VisualElement _load;
        private readonly VisualElement _globeHint;
        private Button _continue;
        private Label _continueNote;
        private Button _musicToggle;
        private Label _musicLabel;
        private SaveSlot _latest;
        private VisualElement _loadList;
        private Label _loadStatus;

        private TextField _name;
        private Texture2D _previewTexture;
        private VisualElement _lockupPlate;
        private Image _lockup;
        private Texture2D _lockupTexture;
        private TextField _wordmark;
        private bool _wordmarkEdited;
        private string _tilesKey;
        private readonly List<(LogoLayout layout, Button button)> _layoutButtons = new List<(LogoLayout, Button)>();
        private readonly List<(LetterStyle style, Button button)> _styleButtons = new List<(LetterStyle, Button)>();
        private readonly List<(LetterSpacing spacing, Button button)> _spacingButtons = new List<(LetterSpacing, Button)>();
        private readonly List<(NameAccent accent, Button button)> _accentButtons = new List<(NameAccent, Button)>();
        private readonly List<(Rgb color, Button button)> _nameSwatches = new List<(Rgb, Button)>();
        private readonly List<(LogoShape shape, Button button, Image image, Texture2D texture)> _shapeTiles =
            new List<(LogoShape, Button, Image, Texture2D)>();
        private readonly List<(LogoSymbol symbol, Button button, Image image, Texture2D texture)> _symbolTiles =
            new List<(LogoSymbol, Button, Image, Texture2D)>();
        private readonly List<(Rgb color, Button button)> _backgroundSwatches = new List<(Rgb, Button)>();
        private readonly List<(Rgb color, Button button)> _foregroundSwatches = new List<(Rgb, Button)>();
        private Toggle _border;
        private Label _hqPlace, _hqDetail;
        private readonly List<(StartingCapital capital, Button button)> _capitalOptions = new List<(StartingCapital, Button)>();
        private Button _found;
        private Label _foundHint;

        private Label _setupTitle, _setupSubtitle;
        private Button _ownMode, _realMode;
        private VisualElement _custom, _presets;
        private readonly List<(CompanyPreset preset, Button button)> _presetButtons = new List<(CompanyPreset, Button)>();
        private VisualElement _presetDetails;
        private Image _presetLogo;
        private Texture2D _presetTexture;
        private readonly Dictionary<string, Texture2D> _presetIcons = new Dictionary<string, Texture2D>();
        private Label _presetName, _presetSummary, _presetHq, _presetSites, _presetRockets;
        private Label _presetCash, _presetDebt, _presetRevenue, _presetCosts, _presetValuation, _presetStake;
        private bool _presetMode;
        private CompanyPreset _preset;

        private LogoDesign _logo;
        private bool _logoDirty = true;
        private GeodeticPosition? _hq;
        private Country _hqCountry;
        private string _hqPlaceName;
        private StartingCapital _capital = StartingCapital.Standard;
        private CompanyFocus _focus = CompanyFocus.LaunchProvider;
        private GameEra _era = GameEra.Modern;
        private Button _modernEra, _spaceRaceEra;
        private Label _eraDetail;
        private GameEra? _eraShown;
        private readonly List<(CompanyFocus focus, Button button)> _focusButtons = new List<(CompanyFocus, Button)>();
        private Label _focusStrengths, _focusTech, _focusKit;
        private CompanyFocus? _focusShown;

        public StartMenu(PrototypeHud hud) : base(hud, Ui.Element("menu-layer"))
        {
            Root.pickingMode = PickingMode.Ignore;
            _logo = LogoDesign.Random(_random);

            _title = BuildTitle();
            Root.Add(_title);
            _setup = BuildSetup();
            Root.Add(_setup);
            _load = BuildLoad();
            Root.Add(_load);

            _globeHint = Ui.Element("panel", "globe-hint");
            _globeHint.Add(Ui.Label("Click anywhere on land to place your headquarters.", "globe-hint-text"));
            Root.Add(_globeHint);

            Game.GroundClicked += OnGroundClicked;
            ShowTitle();
        }

        private bool InSetup => Ui.IsShown(_setup);
        private bool InLoad => Ui.IsShown(_load);

        // ----- Title screen -----

        private VisualElement BuildTitle()
        {
            var title = Ui.Element("menu-title");
            title.pickingMode = PickingMode.Ignore; // the empty part still lets you drag the globe
            title.Add(Ui.Label("SPACE COMPANY", "game-title"));
            title.Add(Ui.Label("SIMULATOR", "game-subtitle"));
            title.Add(Ui.Label("Design rockets, win contracts and put your own satellites in orbit.", "tagline"));

            var buttons = Ui.Element("menu-buttons");
            buttons.Add(Ui.Button("New company", ShowSetup, "btn--primary", "btn--menu"));
            _continue = Ui.Button("Continue", ContinueLatest, "btn--menu");
            buttons.Add(_continue);
            _continueNote = Ui.Label("", "muted", "continue-note");
            buttons.Add(_continueNote);
            buttons.Add(Ui.Button("Load game", ShowLoad, "btn--menu"));
            buttons.Add(Ui.Button("Quit", Quit, "btn--menu"));
            _musicToggle = Ui.Button("", ToggleMusic, "btn--link", "menu-music");
            _musicToggle.Add(Ui.Icon(UiIcon.Music, "menu-music-icon"));
            _musicLabel = Ui.Label("", "menu-music-label");
            _musicLabel.pickingMode = PickingMode.Ignore;
            _musicToggle.Add(_musicLabel);
            buttons.Add(_musicToggle);
            title.Add(buttons);

            title.Add(Ui.Label("Prototype build. Earth imagery and terrain: Cesium ion and Bing Maps. Borders and cities: Natural Earth.",
                "menu-footer"));
            return title;
        }

        private void ToggleMusic()
        {
            var music = Game.Music;
            if (music != null) music.On = !music.On;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ShowTitle()
        {
            Ui.Show(_title, true);
            Ui.Show(_setup, false);
            Ui.Show(_load, false);
            Ui.Show(_globeHint, false);
            if (Game.GlobeCamera != null) Game.GlobeCamera.IdleSpinDegPerSecond = 2;
            RefreshContinue();
        }

        private void ShowSetup()
        {
            Ui.Show(_title, false);
            Ui.Show(_load, false);
            Ui.Show(_setup, true);
            if (Game.GlobeCamera != null) Game.GlobeCamera.IdleSpinDegPerSecond = 0;
            if (string.IsNullOrWhiteSpace(_name.value)) _name.SetValueWithoutNotify(CompanyNames.Random(_random));
        }

        /// <summary>Esc: from the setup or the load list back to the title screen.</summary>
        public void Back()
        {
            if (InSetup || InLoad) ShowTitle();
        }

        // ----- Saved games -----

        /// <summary>Continue picks up the newest save; the note under it says which game that is.</summary>
        private void RefreshContinue()
        {
            _latest = SaveStore.Latest();
            _continue.SetEnabled(_latest != null);
            Ui.SetText(_continueNote, _latest != null
                ? $"{_latest.Summary.CompanyName}, {_latest.Summary.GameDateUtc:d MMM yyyy}"
                : "No saved games yet.");
        }

        private void ContinueLatest()
        {
            if (_latest == null) return;
            string error = Game.LoadGame(_latest);
            if (error != null) Ui.SetText(_continueNote, error);
        }

        private VisualElement BuildLoad()
        {
            var panel = Ui.Element("panel", "setup", "load-page");
            Ui.Header(panel, "Load a saved game", ShowTitle);
            panel.Add(Ui.Label("Newest first. The game saves itself to Autosave every game month (at most every two minutes).", "subtitle"));
            _loadStatus = Ui.Label("", "warn");
            Ui.Show(_loadStatus, false);
            panel.Add(_loadStatus);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("save-list");
            _loadList = Ui.Element();
            scroll.Add(_loadList);
            panel.Add(scroll);
            return panel;
        }

        private void ShowLoad()
        {
            Ui.Show(_title, false);
            Ui.Show(_setup, false);
            Ui.Show(_load, true);
            Ui.Show(_loadStatus, false);
            FillLoadList();
        }

        private void FillLoadList() => SaveList.Fill(_loadList, SaveStore.List(), LoadSlot, FillLoadList);

        private void LoadSlot(SaveSlot slot)
        {
            string error = Game.LoadGame(slot);
            Ui.Show(_loadStatus, error != null);
            if (error != null) Ui.SetText(_loadStatus, error);
        }

        // ----- New company setup -----

        private VisualElement BuildSetup()
        {
            var panel = Ui.Element("panel", "setup");
            _setupTitle = Ui.Header(panel, "Found your company", ShowTitle);
            _setupSubtitle = Ui.Label("", "subtitle");
            panel.Add(_setupSubtitle);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("setup-scroll");
            panel.Add(scroll);

            // Start as: own start-up or a real company
            _custom = Ui.Element("setup-section");
            scroll.Add(Ui.Label("START AS", "section"));
            var modeRow = Ui.Row("option-row");
            _ownMode = Ui.Button("Your own start-up\nYour name, logo and headquarters", () => SetPresetMode(false), "option");
            _realMode = Ui.Button("A real company\nSpaceX, Rocket Lab, Blue Origin and more", () => SetPresetMode(true), "option");
            modeRow.Add(_ownMode);
            modeRow.Add(_realMode);
            scroll.Add(modeRow);

            scroll.Add(_custom);
            scroll.Add(BuildPresetSection());

            // Name
            _custom.Add(Ui.Label("COMPANY NAME", "section"));
            var nameRow = Ui.Row("field-row");
            _name = Ui.TextField(40);
            nameRow.Add(_name);
            nameRow.Add(Ui.Button("Suggest", () => _name.value = CompanyNames.Random(_random), "btn--small"));
            _custom.Add(nameRow);

            // Company type
            _custom.Add(Ui.Label("COMPANY TYPE", "section"));
            var focusGrid = Ui.Element("focus-grid");
            foreach (var info in CompanyFocusInfo.All)
            {
                var f = info.Focus;
                var card = Ui.Button("", () => _focus = f, "focus-card");
                var name = Ui.Label(info.Name, "focus-card-name");
                name.pickingMode = PickingMode.Ignore;
                card.Add(name);
                var tagline = Ui.Label(info.IsPlayable ? info.Tagline : "Coming later", "muted", "focus-card-tagline");
                tagline.pickingMode = PickingMode.Ignore;
                card.Add(tagline);
                card.SetEnabled(info.IsPlayable);
                _focusButtons.Add((f, card));
                focusGrid.Add(card);
            }
            _custom.Add(focusGrid);
            var focusDetail = Ui.Element("stage-card", "focus-detail");
            _focusStrengths = Ui.Label("", "wrap");
            focusDetail.Add(_focusStrengths);
            _focusTech = Ui.Label("", "muted", "focus-detail-line");
            focusDetail.Add(_focusTech);
            _focusKit = Ui.Label("", "muted", "focus-detail-line");
            focusDetail.Add(_focusKit);
            _custom.Add(focusDetail);

            // Logo: the badge (also the marker on the globe) and the name in a lettering style
            _custom.Add(Ui.Label("LOGO", "section"));
            _lockupPlate = Ui.Element("logo-plate");
            _lockup = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _lockup.AddToClassList("logo-lockup");
            _lockupPlate.Add(_lockup);
            _custom.Add(_lockupPlate);

            _custom.Add(Ui.Label("Layout", "field-caption"));
            _custom.Add(ChoiceRow(_layoutButtons, (LogoLayout[])System.Enum.GetValues(typeof(LogoLayout)),
                LetteringInfo.Label, l => SetLogo(_logo.With(layout: l))));

            _custom.Add(Ui.Label("Badge  \u00b7  also your marker on the globe", "field-caption"));
            var shapes = Ui.Element("tile-row");
            foreach (LogoShape shape in System.Enum.GetValues(typeof(LogoShape)))
            {
                var s = shape;
                var (button, image) = Tile(() => SetLogo(_logo.With(shape: s)));
                _shapeTiles.Add((shape, button, image, null));
                shapes.Add(button);
            }
            _custom.Add(shapes);

            _custom.Add(Ui.Label("Symbol", "field-caption"));
            var symbols = Ui.Element("tile-row");
            foreach (LogoSymbol symbol in System.Enum.GetValues(typeof(LogoSymbol)))
            {
                var s = symbol;
                var (button, image) = Tile(() => SetLogo(_logo.With(symbol: s)));
                _symbolTiles.Add((symbol, button, image, null));
                symbols.Add(button);
            }
            _custom.Add(symbols);

            _custom.Add(Ui.Label("Badge colour", "field-caption"));
            _custom.Add(SwatchRow(_backgroundSwatches, c => SetLogo(_logo.With(background: c))));
            _custom.Add(Ui.Label("Symbol colour", "field-caption"));
            _custom.Add(SwatchRow(_foregroundSwatches, c => SetLogo(_logo.With(foreground: c))));

            var logoActions = Ui.Row("actions");
            _border = Ui.Toggle("Inner ring", _logo.Border, e => SetLogo(_logo.With(border: e.newValue)));
            logoActions.Add(_border);
            logoActions.Add(Ui.Element("spacer"));
            logoActions.Add(Ui.Button("Surprise me", () => SetLogo(LogoDesign.Random(_random, _logo.Wordmark)), "btn--small"));
            _custom.Add(logoActions);

            _custom.Add(Ui.Label("Name on the logo", "field-caption"));
            var wordmarkRow = Ui.Row("field-row");
            _wordmark = Ui.TextField(32);
            _wordmark.RegisterValueChangedCallback(e =>
            {
                _wordmarkEdited = true;
                SetLogo(_logo.With(wordmark: e.newValue));
            });
            wordmarkRow.Add(_wordmark);
            wordmarkRow.Add(Ui.Button("Use company name", () =>
            {
                _wordmarkEdited = false;
                SyncWordmark();
            }, "btn--small"));
            _custom.Add(wordmarkRow);

            _custom.Add(Ui.Label("Lettering", "field-caption"));
            _custom.Add(ChoiceRow(_styleButtons, (LetterStyle[])System.Enum.GetValues(typeof(LetterStyle)),
                LetteringInfo.Label, l => SetLogo(_logo.With(lettering: l))));
            _custom.Add(Ui.Label("Letter spacing", "field-caption"));
            _custom.Add(ChoiceRow(_spacingButtons, (LetterSpacing[])System.Enum.GetValues(typeof(LetterSpacing)),
                LetteringInfo.Label, l => SetLogo(_logo.With(spacing: l))));
            _custom.Add(Ui.Label("Accent", "field-caption"));
            _custom.Add(ChoiceRow(_accentButtons, (NameAccent[])System.Enum.GetValues(typeof(NameAccent)),
                LetteringInfo.Label, a => SetLogo(_logo.With(accent: a))));
            _custom.Add(Ui.Label("Name colour", "field-caption"));
            _custom.Add(SwatchRow(_nameSwatches, c => SetLogo(_logo.With(nameColor: c))));

            // Headquarters
            _custom.Add(Ui.Label("HEADQUARTERS", "section"));
            _hqPlace = Ui.Label("Not placed yet", "hq-place");
            _custom.Add(_hqPlace);
            _hqDetail = Ui.Label("Click anywhere on land. Your home country will matter for contracts later.", "muted");
            _custom.Add(_hqDetail);
            var hqActions = Ui.Row("actions");
            hqActions.Add(Ui.Button("Pick a capital city for me", PickRandomCapital, "btn--small"));
            _custom.Add(hqActions);

            // Starting money
            _custom.Add(Ui.Label("STARTING MONEY", "section"));
            var capitalRow = Ui.Row("option-row");
            foreach (StartingCapital capital in System.Enum.GetValues(typeof(StartingCapital)))
            {
                var c = capital;
                var button = Ui.Button($"{Format.Money(StartingCapitalInfo.FundsMillions(c))}\n{StartingCapitalInfo.Describe(c)}",
                    () => _capital = c, "option");
                _capitalOptions.Add((capital, button));
                capitalRow.Add(button);
            }
            _custom.Add(capitalRow);

            // Era
            scroll.Add(Ui.Label("ERA", "section"));
            var eraRow = Ui.Row("option-row");
            _modernEra = Ui.Button("Modern day\nStarts January 2027", () => _era = GameEra.Modern, "option");
            _spaceRaceEra = Ui.Button("The space race\nStarts January 1961", () =>
            {
                _era = GameEra.SpaceRace;
                // Real companies start in the modern day only.
                if (_presetMode) SetPresetMode(false);
            }, "option");
            eraRow.Add(_modernEra);
            eraRow.Add(_spaceRaceEra);
            scroll.Add(eraRow);
            _eraDetail = Ui.Label("", "muted", "wrap", "focus-detail-line");
            scroll.Add(_eraDetail);

            // Footer
            var footer = Ui.Row("setup-footer");
            _foundHint = Ui.Label("", "muted", "found-hint");
            footer.Add(_foundHint);
            footer.Add(Ui.Element("spacer"));
            _found = Ui.Button("Found company", Found, "btn--primary", "btn--launch");
            footer.Add(_found);
            panel.Add(footer);
            return panel;
        }

        private VisualElement BuildPresetSection()
        {
            _presets = Ui.Element("setup-section");
            _presets.Add(Ui.Label("COMPANY", "section"));
            foreach (var preset in CompanyPresets.All)
            {
                var p = preset;
                var button = Ui.Button("", () => SelectPreset(p), "company-option");
                var icon = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                icon.AddToClassList("company-option-logo");
                var texture = LogoTextures.Render(preset.Logo, TileSize, null);
                _presetIcons[preset.Id] = texture;
                icon.image = texture;
                button.Add(icon);
                var text = Ui.Element("company-option-text");
                text.pickingMode = PickingMode.Ignore;
                var name = Ui.Label(preset.Name, "company-option-name");
                name.pickingMode = PickingMode.Ignore;
                text.Add(name);
                var difficulty = Ui.Label(preset.Difficulty, "muted", "company-option-detail");
                difficulty.pickingMode = PickingMode.Ignore;
                text.Add(difficulty);
                button.Add(text);
                _presetButtons.Add((preset, button));
                _presets.Add(button);
            }

            _presetDetails = Ui.Element("setup-section");
            var top = Ui.Row("logo-row");
            _presetLogo = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _presetLogo.AddToClassList("logo-preview");
            _presetLogo.AddToClassList("logo-preview--small");
            top.Add(_presetLogo);
            var intro = Ui.Element("logo-controls");
            _presetName = Ui.Label("", "hq-place");
            intro.Add(_presetName);
            _presetSummary = Ui.Label("", "muted", "wrap");
            intro.Add(_presetSummary);
            top.Add(intro);
            _presetDetails.Add(top);

            var facts = Ui.Element("stage-card");
            _presetHq = Ui.Stat(facts, "Headquarters");
            _presetSites = Ui.Stat(facts, "Launch sites");
            _presetRockets = Ui.Stat(facts, "Rockets");
            _presetDetails.Add(facts);

            _presetDetails.Add(Ui.Label("STARTING POSITION", "section"));
            var money = Ui.Element("stage-card");
            _presetCash = Ui.Stat(money, "Cash");
            _presetDebt = Ui.Stat(money, "Debt");
            _presetRevenue = Ui.Stat(money, "Revenue a month");
            _presetCosts = Ui.Stat(money, "Running costs a month");
            _presetValuation = Ui.Stat(money, "Valuation");
            _presetStake = Ui.Stat(money, "Your stake");
            _presetDetails.Add(money);
            _presetDetails.Add(Ui.Label("Names, rockets, launch sites and headquarters are real. Logos are generic stand-ins, and the money " +
                                        "figures are rough game estimates from public reporting, not real financial data.", "muted", "wrap", "preset-note"));
            _presets.Add(_presetDetails);
            return _presets;
        }

        private void SetPresetMode(bool on)
        {
            _presetMode = on;
            if (on)
            {
                if (_preset == null) SelectPreset(CompanyPresets.All[0]);
                else ShowPresetOnGlobe(_preset, flyTo: true);
            }
            else if (_hq.HasValue)
            {
                Game.PlaceHeadquarters(_hq.Value, _previewTexture, CompanyName);
            }
            else
            {
                Game.HideHeadquarters();
            }
        }

        private void SelectPreset(CompanyPreset preset)
        {
            _preset = preset;
            _presetMode = true;
            _presetTexture = LogoTextures.Render(preset.Logo, 256, _presetTexture);
            _presetLogo.image = _presetTexture;
            _presetName.text = preset.Name;
            _presetSummary.text = preset.Summary;
            _presetHq.text = $"{preset.HqPlace}, {preset.HqCountry}";
            var siteNames = new List<string>();
            foreach (var id in preset.HomeSiteIds)
            {
                foreach (var site in LaunchSiteCatalog.All) if (site.Id == id) siteNames.Add(site.Name);
            }
            _presetSites.text = string.Join(", ", siteNames);
            var rocketNames = new List<string>();
            foreach (var rocket in preset.CreateRockets()) rocketNames.Add(rocket.Name);
            _presetRockets.text = string.Join(", ", rocketNames);

            var start = preset.CreateFinances();
            var books = start.Create(Game.Clock.NowUtc);
            _presetCash.text = Format.Money(books.Cash);
            _presetDebt.text = books.Debt > 0 ? Format.Money(books.Debt) : "none";
            _presetRevenue.text = Format.Money(start.MonthlyRevenue);
            _presetCosts.text = Format.Money(start.MonthlyCosts);
            _presetValuation.text = Format.Money(books.Valuation);
            _presetStake.text = Format.Percent(books.PlayerStakePercent);

            ShowPresetOnGlobe(preset, flyTo: true);
        }

        private void ShowPresetOnGlobe(CompanyPreset preset, bool flyTo)
        {
            Game.PlaceHeadquarters(preset.Headquarters, _presetTexture, preset.Name);
            if (flyTo && Game.GlobeCamera != null)
            {
                Game.GlobeCamera.FlyTo(preset.Headquarters.LatitudeDeg, preset.Headquarters.LongitudeDeg,
                    System.Math.Min(Game.GlobeCamera.AltitudeM, 8_000_000));
            }
        }

        private static (Button, Image) Tile(System.Action onClick)
        {
            var button = Ui.Button("", onClick, "tile");
            var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("tile-image");
            button.Add(image);
            return (button, image);
        }

        private static VisualElement ChoiceRow<T>(List<(T, Button)> list, T[] values, System.Func<T, string> label, System.Action<T> onPick)
        {
            var row = Ui.Element("choice-row");
            foreach (var value in values)
            {
                var v = value;
                var button = Ui.Button(label(value), () => onPick(v), "btn--small", "choice");
                list.Add((value, button));
                row.Add(button);
            }
            return row;
        }

        /// <summary>Until the player writes their own, the name on the logo follows the company name.</summary>
        private void SyncWordmark()
        {
            if (_wordmarkEdited || _name == null) return;
            string name = _name.value ?? "";
            if (_logo.Wordmark != name) SetLogo(_logo.With(wordmark: name));
            if (_wordmark.value != name) _wordmark.SetValueWithoutNotify(name);
        }

        private static VisualElement SwatchRow(List<(Rgb, Button)> list, System.Action<Rgb> onPick)
        {
            var row = Ui.Element("swatch-row");
            foreach (var color in LogoPalette.Colors)
            {
                var c = color;
                var swatch = Ui.Button("", () => onPick(c), "swatch");
                swatch.style.backgroundColor = LogoTextures.ToColor(c);
                list.Add((c, swatch));
                row.Add(swatch);
            }
            return row;
        }

        private void SetLogo(LogoDesign design)
        {
            _logo = design;
            _logoDirty = true;
        }

        private void RenderLogo()
        {
            _logoDirty = false;
            _previewTexture = LogoTextures.Render(_logo, 256, _previewTexture);
            _lockupTexture = LogoTextures.RenderLockup(_logo, 120, _lockupTexture);
            _lockup.image = _lockupTexture;
            // Fit the logo into the plate: at most 84 tall and 440 wide.
            float aspect = _lockupTexture.width / (float)_lockupTexture.height;
            float height = Mathf.Min(84f, 440f / aspect);
            _lockup.style.height = height;
            _lockup.style.width = height * aspect;
            Ui.SetClass(_lockupPlate, "logo-plate--light", LogoTextures.NeedsLightPlate(_logo));

            foreach (var (layout, button) in _layoutButtons) Ui.SetClass(button, "btn--active", layout == _logo.Layout);
            foreach (var (style, button) in _styleButtons) Ui.SetClass(button, "btn--active", style == _logo.Lettering);
            foreach (var (spacing, button) in _spacingButtons) Ui.SetClass(button, "btn--active", spacing == _logo.Spacing);
            foreach (var (accent, button) in _accentButtons) Ui.SetClass(button, "btn--active", accent == _logo.Accent);
            foreach (var (color, button) in _nameSwatches) Ui.SetClass(button, "swatch--selected", color.Equals(_logo.NameColor));

            // The badge tiles only change with the badge (and, for the monogram, the initials and lettering).
            string tilesKey = $"{_logo.Shape}|{_logo.Symbol}|{_logo.Background}|{_logo.Foreground}|{_logo.Border}|{_logo.Initials}|{_logo.Lettering}";
            if (tilesKey != _tilesKey)
            {
                _tilesKey = tilesKey;
                RenderTiles();
            }

            // Keep the marker on the globe in step with the design.
            if (_hq.HasValue && !_presetMode) Game.PlaceHeadquarters(_hq.Value, _previewTexture, CompanyName);
        }

        private void RenderTiles()
        {
            for (int i = 0; i < _shapeTiles.Count; i++)
            {
                var t = _shapeTiles[i];
                var texture = LogoTextures.Render(_logo.With(shape: t.shape), TileSize, t.texture);
                t.image.image = texture;
                Ui.SetClass(t.button, "tile--selected", t.shape == _logo.Shape);
                _shapeTiles[i] = (t.shape, t.button, t.image, texture);
            }
            for (int i = 0; i < _symbolTiles.Count; i++)
            {
                var t = _symbolTiles[i];
                var texture = LogoTextures.Render(_logo.With(symbol: t.symbol), TileSize, t.texture);
                t.image.image = texture;
                Ui.SetClass(t.button, "tile--selected", t.symbol == _logo.Symbol);
                _symbolTiles[i] = (t.symbol, t.button, t.image, texture);
            }
            foreach (var (color, button) in _backgroundSwatches) Ui.SetClass(button, "swatch--selected", color.Equals(_logo.Background));
            foreach (var (color, button) in _foregroundSwatches) Ui.SetClass(button, "swatch--selected", color.Equals(_logo.Foreground));
            _border.SetValueWithoutNotify(_logo.Border);
        }

        private void ShowFocus(CompanyFocusInfo info)
        {
            _focusShown = info.Focus;
            _focusStrengths.text = info.Strengths;
            var tech = new List<string>();
            int year = Eras.StartUtc(_era).Year;
            foreach (var id in info.StartingTech)
            {
                if (_era == GameEra.SpaceRace && TechHistory.YearOf(id) > year) continue;
                tech.Add(TechTree.Get(id).Name);
            }
            _focusTech.text = "Starts knowing: " + string.Join(", ", tech) + ".";
            var kit = new List<string>();
            foreach (var rocket in info.CreateRockets()) kit.Add(rocket.Name + " rocket design");
            foreach (var asset in info.Assets) kit.Add(asset.Name.Substring(0, 1).ToLowerInvariant() + asset.Name.Substring(1));
            kit.Add(ResearchTeamInfo.Label(info.Team).ToLowerInvariant() + " of researchers");
            string kitText = string.Join(", ", kit);
            _focusKit.text = "Comes with " + kitText + "." +
                             (info.CreateRockets().Count == 0 ? " Buys launches on other companies' rockets to start with." : "");
        }

        private string CompanyName => string.IsNullOrWhiteSpace(_name.value) ? "Your company" : _name.value.Trim();

        private void OnGroundClicked(GeodeticPosition position)
        {
            if (Visible && InSetup && !_presetMode) SetHeadquarters(position, flyTo: false);
        }

        private void PickRandomCapital()
        {
            var cities = WorldAtlas.Cities;
            if (cities == null) return;
            var capitals = new List<City>();
            foreach (var city in cities.All) if (city.IsCapital && city.Population > 300_000) capitals.Add(city);
            if (capitals.Count == 0) return;
            var pick = capitals[_random.Next(capitals.Count)];
            SetHeadquarters(pick.Position, flyTo: true);
        }

        private void SetHeadquarters(GeodeticPosition position, bool flyTo)
        {
            var country = WorldAtlas.Countries?.Find(position);
            if (country == null)
            {
                Ui.SetText(_hqDetail, "That's open water. Pick a spot on land.");
                _hqDetail.AddToClassList("warn");
                return;
            }
            _hqDetail.RemoveFromClassList("warn");

            _hq = position;
            _hqCountry = country;
            var city = NearestCity(position, country);
            _hqPlaceName = city != null ? city.Name : position.ToString();
            Ui.SetText(_hqPlace, $"{_hqPlaceName}, {country.Name}");
            Ui.SetText(_hqDetail, $"{position}  \u00b7  {country.Continent}  \u00b7  population {country.Population / 1e6:N1} million");

            if (_previewTexture == null) RenderLogo();
            Game.PlaceHeadquarters(position, _previewTexture, CompanyName);
            if (flyTo && Game.GlobeCamera != null)
            {
                Game.GlobeCamera.FlyTo(position.LatitudeDeg, position.LongitudeDeg, System.Math.Min(Game.GlobeCamera.AltitudeM, 8_000_000));
            }
        }

        /// <summary>Nearest town in the same country if there is one close by, otherwise any nearby town.</summary>
        private static City NearestCity(GeodeticPosition position, Country country)
        {
            var cities = WorldAtlas.Cities;
            if (cities == null) return null;
            City best = null, bestAny = null;
            double bestDistance = NearestCityRangeM, bestAnyDistance = NearestCityRangeM;
            foreach (var city in cities.All)
            {
                double d = GreatCircle.DistanceM(position, city.Position);
                if (d < bestAnyDistance)
                {
                    bestAnyDistance = d;
                    bestAny = city;
                }
                if (d < bestDistance && (city.Country == country.Name || city.IsoA2 == country.IsoA2))
                {
                    bestDistance = d;
                    best = city;
                }
            }
            return best ?? bestAny;
        }

        private void Found()
        {
            if (_presetMode)
            {
                if (_preset != null) Game.TakeOver(_preset);
                return;
            }
            if (!_hq.HasValue || _hqCountry == null || string.IsNullOrWhiteSpace(_name.value)) return;
            var logo = string.IsNullOrWhiteSpace(_logo.Wordmark) ? _logo.With(wordmark: _name.value.Trim()) : _logo;
            var profile = new CompanyProfile(_name.value, logo, _hq.Value, _hqPlaceName, _hqCountry.Name, _hqCountry.IsoA3);
            Game.FoundCompany(profile, _capital, _focus, _era);
        }

        public override void Refresh()
        {
            if (!Visible) return;
            bool musicOn = Game.Music == null || Game.Music.On;
            Ui.SetText(_musicLabel, musicOn ? "Music on" : "Music off");
            Ui.SetClass(_musicToggle, "menu-music--off", !musicOn);
            if (InSetup) SyncWordmark();
            if (_logoDirty) RenderLogo();
            if (!InSetup) return;

            Ui.SetClass(_ownMode, "btn--active", !_presetMode);
            Ui.SetClass(_realMode, "btn--active", _presetMode);
            Ui.Show(_custom, !_presetMode);
            Ui.Show(_presets, _presetMode);
            Ui.Show(_presetDetails, _preset != null);
            foreach (var (preset, button) in _presetButtons) Ui.SetClass(button, "company-option--selected", preset == _preset);
            Ui.SetText(_setupTitle, _presetMode ? "Run a real company" : "Found your company");
            Ui.SetText(_setupSubtitle, _presetMode
                ? "Take over a real launch company with its rockets, launch sites and money."
                : "Choose a name and a logo, then click the globe to put your headquarters somewhere.");

            Ui.Show(_globeHint, !_presetMode && !_hq.HasValue);
            foreach (var (capital, button) in _capitalOptions) Ui.SetClass(button, "btn--active", capital == _capital);
            // Some businesses only exist today: in a 1961 game their cards are greyed out.
            if (CompanyFocusInfo.Get(_focus).EraProblem(_era) != null) _focus = CompanyFocus.LaunchProvider;
            foreach (var (focus, button) in _focusButtons)
            {
                Ui.SetClass(button, "focus-card--selected", focus == _focus);
                var info = CompanyFocusInfo.Get(focus);
                bool enabled = info.IsPlayable && info.EraProblem(_era) == null;
                if (button.enabledSelf != enabled) button.SetEnabled(enabled);
            }
            if (_focusShown != _focus || _eraShown != _era)
            {
                ShowFocus(CompanyFocusInfo.Get(_focus));
                _eraShown = _era;
                var modernOnly = CompanyFocusInfo.All.Where(i => i.EraProblem(GameEra.SpaceRace) != null).Select(i => i.Name.ToLowerInvariant()).ToList();
                Ui.SetText(_eraDetail, Eras.Describe(_era) + (_era == GameEra.SpaceRace
                    ? " Real companies can only be run in the modern day." +
                      (modernOnly.Count > 0 ? $" So can {string.Join(", ", modernOnly.Take(modernOnly.Count - 1))} and {modernOnly.Last()} companies: nobody paid for them in 1961." : "")
                    : ""));
            }
            Ui.SetClass(_modernEra, "btn--active", _era == GameEra.Modern);
            Ui.SetClass(_spaceRaceEra, "btn--active", _era == GameEra.SpaceRace);
            if (_realMode.enabledSelf != (_era == GameEra.Modern)) _realMode.SetEnabled(_era == GameEra.Modern);

            bool ready;
            if (_presetMode)
            {
                ready = _preset != null;
                Ui.SetText(_found, _preset != null ? $"Run {_preset.Name}" : "Run company");
                Ui.SetText(_foundHint, ready ? "" : "Pick a company.");
            }
            else
            {
                bool hasName = !string.IsNullOrWhiteSpace(_name.value);
                ready = hasName && _hq.HasValue;
                Ui.SetText(_found, "Found company");
                Ui.SetText(_foundHint, !hasName ? "Give your company a name." : !_hq.HasValue ? "Place your headquarters on the globe." : "");
            }
            if (_found.enabledSelf != ready) _found.SetEnabled(ready);
        }
    }
}
