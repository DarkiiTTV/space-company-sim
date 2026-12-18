using System.Collections.Generic;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Title screen, then the new-company setup: name, logo, headquarters (picked on the globe),
    /// starting money and era.
    /// </summary>
    public sealed class StartMenu : HudPart
    {
        private const int TileSize = 64;
        private const double NearestCityRangeM = 150_000;

        private readonly System.Random _random = new System.Random();
        private readonly VisualElement _title;
        private readonly VisualElement _setup;
        private readonly VisualElement _globeHint;

        private TextField _name;
        private Image _preview;
        private Texture2D _previewTexture;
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

        private LogoDesign _logo;
        private bool _logoDirty = true;
        private GeodeticPosition? _hq;
        private Country _hqCountry;
        private string _hqPlaceName;
        private StartingCapital _capital = StartingCapital.Standard;

        public StartMenu(PrototypeHud hud) : base(hud, Ui.Element("menu-layer"))
        {
            Root.pickingMode = PickingMode.Ignore;
            _logo = LogoDesign.Random(_random);

            _title = BuildTitle();
            Root.Add(_title);
            _setup = BuildSetup();
            Root.Add(_setup);

            _globeHint = Ui.Element("panel", "globe-hint");
            _globeHint.Add(Ui.Label("Click anywhere on land to place your headquarters.", "globe-hint-text"));
            Root.Add(_globeHint);

            Game.GroundClicked += OnGroundClicked;
            ShowTitle();
        }

        private bool InSetup => Ui.IsShown(_setup);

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
            var resume = Ui.Button("Continue", null, "btn--menu");
            resume.SetEnabled(false);
            buttons.Add(resume);
            buttons.Add(Ui.Label("Saved games are coming in a later build.", "muted", "menu-note"));
            buttons.Add(Ui.Button("Quit", Quit, "btn--menu"));
            title.Add(buttons);

            title.Add(Ui.Label("Prototype build. Earth imagery and terrain: Cesium ion and Bing Maps. Borders and cities: Natural Earth.",
                "menu-footer"));
            return title;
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
            Ui.Show(_globeHint, false);
            if (Game.GlobeCamera != null) Game.GlobeCamera.IdleSpinDegPerSecond = 2;
        }

        private void ShowSetup()
        {
            Ui.Show(_title, false);
            Ui.Show(_setup, true);
            if (Game.GlobeCamera != null) Game.GlobeCamera.IdleSpinDegPerSecond = 0;
            if (string.IsNullOrWhiteSpace(_name.value)) _name.SetValueWithoutNotify(CompanyNames.Random(_random));
        }

        /// <summary>Esc: from the setup back to the title screen.</summary>
        public void Back()
        {
            if (InSetup) ShowTitle();
        }

        // ----- New company setup -----

        private VisualElement BuildSetup()
        {
            var panel = Ui.Element("panel", "setup");
            Ui.Header(panel, "Found your company", ShowTitle);
            panel.Add(Ui.Label("Choose a name and a logo, then click the globe to put your headquarters somewhere.", "subtitle"));

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("setup-scroll");
            panel.Add(scroll);

            // Name
            scroll.Add(Ui.Label("COMPANY NAME", "section"));
            var nameRow = Ui.Row("field-row");
            _name = Ui.TextField(40);
            nameRow.Add(_name);
            nameRow.Add(Ui.Button("Suggest", () => _name.value = CompanyNames.Random(_random), "btn--small"));
            scroll.Add(nameRow);

            // Logo
            scroll.Add(Ui.Label("LOGO", "section"));
            var logoRow = Ui.Row("logo-row");
            _preview = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _preview.AddToClassList("logo-preview");
            logoRow.Add(_preview);
            var logoControls = Ui.Element("logo-controls");
            logoControls.Add(Ui.Label("Badge", "field-caption"));
            var shapes = Ui.Element("tile-row");
            foreach (LogoShape shape in System.Enum.GetValues(typeof(LogoShape)))
            {
                var s = shape;
                var (button, image) = Tile(() => SetLogo(_logo.With(shape: s)));
                _shapeTiles.Add((shape, button, image, null));
                shapes.Add(button);
            }
            logoControls.Add(shapes);
            logoRow.Add(logoControls);
            scroll.Add(logoRow);

            scroll.Add(Ui.Label("Symbol", "field-caption"));
            var symbols = Ui.Element("tile-row");
            foreach (LogoSymbol symbol in System.Enum.GetValues(typeof(LogoSymbol)))
            {
                var s = symbol;
                var (button, image) = Tile(() => SetLogo(_logo.With(symbol: s)));
                _symbolTiles.Add((symbol, button, image, null));
                symbols.Add(button);
            }
            scroll.Add(symbols);

            scroll.Add(Ui.Label("Badge colour", "field-caption"));
            scroll.Add(SwatchRow(_backgroundSwatches, c => SetLogo(_logo.With(background: c))));
            scroll.Add(Ui.Label("Symbol colour", "field-caption"));
            scroll.Add(SwatchRow(_foregroundSwatches, c => SetLogo(_logo.With(foreground: c))));

            var logoActions = Ui.Row("actions");
            _border = Ui.Toggle("Inner ring", _logo.Border, e => SetLogo(_logo.With(border: e.newValue)));
            logoActions.Add(_border);
            logoActions.Add(Ui.Element("spacer"));
            logoActions.Add(Ui.Button("Surprise me", () => SetLogo(LogoDesign.Random(_random)), "btn--small"));
            scroll.Add(logoActions);

            // Headquarters
            scroll.Add(Ui.Label("HEADQUARTERS", "section"));
            _hqPlace = Ui.Label("Not placed yet", "hq-place");
            scroll.Add(_hqPlace);
            _hqDetail = Ui.Label("Click anywhere on land. Your home country will matter for contracts later.", "muted");
            scroll.Add(_hqDetail);
            var hqActions = Ui.Row("actions");
            hqActions.Add(Ui.Button("Pick a capital city for me", PickRandomCapital, "btn--small"));
            scroll.Add(hqActions);

            // Starting money
            scroll.Add(Ui.Label("STARTING MONEY", "section"));
            var capitalRow = Ui.Row("option-row");
            foreach (StartingCapital capital in System.Enum.GetValues(typeof(StartingCapital)))
            {
                var c = capital;
                var button = Ui.Button($"{Format.Money(StartingCapitalInfo.FundsMillions(c))}\n{StartingCapitalInfo.Describe(c)}",
                    () => _capital = c, "option");
                _capitalOptions.Add((capital, button));
                capitalRow.Add(button);
            }
            scroll.Add(capitalRow);

            // Era
            scroll.Add(Ui.Label("ERA", "section"));
            var eraRow = Ui.Row("option-row");
            eraRow.Add(Ui.Button("Modern day\nStarts January 2027", null, "option", "btn--active"));
            var historical = Ui.Button("Space race\nComing later", null, "option");
            historical.SetEnabled(false);
            eraRow.Add(historical);
            scroll.Add(eraRow);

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

        private static (Button, Image) Tile(System.Action onClick)
        {
            var button = Ui.Button("", onClick, "tile");
            var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("tile-image");
            button.Add(image);
            return (button, image);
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
            _preview.image = _previewTexture;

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

            // Keep the marker on the globe in step with the design.
            if (_hq.HasValue) Game.PlaceHeadquarters(_hq.Value, _previewTexture, CompanyName);
        }

        private string CompanyName => string.IsNullOrWhiteSpace(_name.value) ? "Your company" : _name.value.Trim();

        private void OnGroundClicked(GeodeticPosition position)
        {
            if (Visible && InSetup) SetHeadquarters(position, flyTo: false);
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
            if (!_hq.HasValue || _hqCountry == null || string.IsNullOrWhiteSpace(_name.value)) return;
            var profile = new CompanyProfile(_name.value, _logo, _hq.Value, _hqPlaceName, _hqCountry.Name, _hqCountry.IsoA3);
            Game.FoundCompany(profile, _capital);
        }

        public override void Refresh()
        {
            if (!Visible) return;
            if (_logoDirty) RenderLogo();
            if (!InSetup) return;

            Ui.Show(_globeHint, !_hq.HasValue);
            foreach (var (capital, button) in _capitalOptions) Ui.SetClass(button, "btn--active", capital == _capital);

            bool hasName = !string.IsNullOrWhiteSpace(_name.value);
            bool ready = hasName && _hq.HasValue;
            if (_found.enabledSelf != ready) _found.SetEnabled(ready);
            Ui.SetText(_foundHint, !hasName ? "Give your company a name." : !_hq.HasValue ? "Place your headquarters on the globe." : "");
        }
    }
}
