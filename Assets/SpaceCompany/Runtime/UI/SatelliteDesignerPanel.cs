using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Spacecraft;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Satellite designer, next to the rocket Hangar: pick a size and a part for each slot (antennas or camera, power,
    /// propulsion, electronics, links, processing). Research unlocks better parts; the figures show what a satellite
    /// of the design does. Satellites already in orbit keep the parts they were built with. The Build tab builds
    /// satellites of the design in the company's own factory or buys them from a maker, and shows what each costs.
    /// </summary>
    public sealed class SatelliteDesignerPanel : HudPart
    {
        /// <summary>Altitudes the figures are shown for: a typical low orbit and a typical medium orbit.</summary>
        private const double LowKm = 550, MediumKm = 8_000;

        private const int BatchExample = 20;

        private readonly VisualElement _tabs, _empty, _editor, _slots, _stats, _designView, _buildView, _stock, _ownCard, _makerCard;
        private readonly Label _emptyText;
        private readonly TextField _name;
        private readonly Slider _mass, _buildSlider;
        private readonly Label _massValue, _massHint, _kindLabel, _lockNote, _buildValue, _saving;
        private readonly Button _delete, _designTab, _buildTab;
        private readonly List<Button> _tabButtons = new List<Button>();

        private SatelliteDesign _selected;
        private string _tabsKey, _slotsKey, _statsKey, _buildKey;
        private bool _confirmDelete, _showBuild;
        private int _buildCount = 4;

        public SatelliteDesignerPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "sat-designer"))
        {
            Ui.Header(Root, "Satellites", () => Visible = false, Core.Graphics.UiIcon.Satellites);
            Root.Add(ModeTabs(hud, rockets: false));
            Root.Add(Ui.Label("Choose a size and a part for each slot. Research unlocks better parts. Satellites already in orbit keep the parts " +
                              "they were built with.", "subtitle", "wrap"));

            _tabs = Ui.Row("tabs");
            Root.Add(_tabs);

            _empty = Ui.Element("hangar-empty");
            _emptyText = Ui.Label("", "muted", "wrap");
            _empty.Add(_emptyText);
            var emptyActions = Ui.Row("actions");
            emptyActions.Add(Ui.Button("Open research", () => Hud.ShowResearch(true), "btn--primary"));
            _empty.Add(emptyActions);
            Root.Add(_empty);

            _editor = Ui.Element("sat-editor");
            Root.Add(_editor);

            var nameRow = Ui.Field(_editor, "Name");
            _name = Ui.TextField(40);
            _name.RegisterValueChangedCallback(e =>
            {
                if (_selected != null && !string.IsNullOrWhiteSpace(e.newValue)) _selected.Name = e.newValue.Trim();
            });
            nameRow.Add(_name);
            _kindLabel = Ui.Label("", "value-label", "sat-kind");
            nameRow.Add(_kindLabel);

            var viewTabs = Ui.Row("tabs", "sat-view-tabs");
            _designTab = Ui.Button("Design", () => _showBuild = false, "btn--tab");
            _buildTab = Ui.Button("Build and buy", () => _showBuild = true, "btn--tab");
            viewTabs.Add(_designTab);
            viewTabs.Add(_buildTab);
            _editor.Add(viewTabs);

            _designView = Ui.Element("sat-design-view");
            _editor.Add(_designView);
            _buildView = Ui.Element("sat-build-view");
            _editor.Add(_buildView);

            var massRow = Ui.Field(_designView, "Mass");
            // A log scale: a 20 kg CubeSat and an 8 tonne satellite both get room on the track.
            _mass = Ui.Slider(1, 4, 2.5f, e =>
            {
                if (_selected == null) return;
                double max = Math.Max(10, Game.Company.MaxSatelliteKg);
                double kg = Math.Min(max, NiceMass(Math.Pow(10, e.newValue)));
                if (Math.Abs(kg - _selected.MassKg) > 0.01) _selected.SetMass(kg);
            });
            massRow.Add(_mass);
            _massValue = Ui.Label("", "value-label");
            massRow.Add(_massValue);
            _massHint = Ui.Label("", "muted", "hint");
            _designView.Add(_massHint);
            _lockNote = Ui.Label("", "hint", "wrap", "sat-lock");
            _designView.Add(_lockNote);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("sat-scroll");
            _slots = Ui.Element("sat-slots");
            scroll.Add(_slots);
            _designView.Add(scroll);

            _designView.Add(Ui.Label("WHAT ONE SATELLITE DOES", "section"));
            _stats = Ui.Element("stage-card", "summary", "sat-stats");
            _designView.Add(_stats);

            // Build and buy: satellites have to be built before they can fly.
            _buildView.Add(Ui.Label("Satellites are built before they fly. Order them from your own factory (cheaper, if you have one) or buy " +
                                    "them from a satellite maker. You pay when you order; finished satellites wait in storage, and a launch then " +
                                    "costs only the rocket.", "muted", "wrap", "hint"));
            _stock = Ui.Element("stage-card", "sat-stock");
            _buildView.Add(_stock);
            var countRow = Ui.Field(_buildView, "How many");
            _buildSlider = Ui.Slider(1, 60, _buildCount, e => _buildCount = Mathf.Clamp(Mathf.RoundToInt(e.newValue), 1, 60));
            countRow.Add(_buildSlider);
            _buildValue = Ui.Label("", "value-label");
            countRow.Add(_buildValue);
            _saving = Ui.Label("", "wrap", "sat-saving");
            _buildView.Add(_saving);
            var columns = Ui.Row("sat-build-columns");
            _ownCard = Ui.Element("stage-card", "sat-build-card");
            _makerCard = Ui.Element("stage-card", "sat-build-card");
            columns.Add(_ownCard);
            columns.Add(_makerCard);
            _buildView.Add(columns);

            var actions = Ui.Row("actions");
            _delete = Ui.Button("Delete design", DeleteClicked, "btn--small");
            actions.Add(_delete);
            actions.Add(Ui.Element("spacer"));
            actions.Add(Ui.Button("Plan a launch with it", () =>
            {
                if (_selected == null) return;
                Hud.Launch.SelectDesign(_selected);
                Hud.ShowLaunch(true);
            }, "btn--primary"));
            _editor.Add(actions);

            Visible = false;
        }

        /// <summary>The Rockets / Satellites switch at the top of the Hangar and of this designer.</summary>
        public static VisualElement ModeTabs(PrototypeHud hud, bool rockets)
        {
            var row = Ui.Row("mode-tabs");
            var r = Ui.Button("Rockets", () => hud.ShowHangar(true), "btn--tab", "mode-tab");
            var s = Ui.Button("Satellites", () => hud.ShowSatelliteDesigner(true), "btn--tab", "mode-tab");
            Ui.SetClass(rockets ? r : s, "btn--active", true);
            row.Add(r);
            row.Add(s);
            return row;
        }

        private static double NiceMass(double kg)
        {
            double step = kg < 100 ? 1 : kg < 1_000 ? 10 : 50;
            return Math.Max(1, Math.Round(kg / step) * step);
        }

        public override bool Visible
        {
            get => base.Visible;
            set
            {
                if (!value) _confirmDelete = false;
                if (value && !base.Visible)
                {
                    _tabsKey = _slotsKey = _statsKey = null;
                }
                base.Visible = value;
            }
        }

        /// <summary>Opens the designer on a design.</summary>
        public void Select(SatelliteDesign design)
        {
            _selected = design;
            _confirmDelete = false;
        }

        /// <summary>Opens the designer on a design's Build tab, ready to order <paramref name="count"/> of them.</summary>
        public void ShowBuild(SatelliteDesign design, int count)
        {
            Select(design);
            _showBuild = true;
            _buildCount = Mathf.Clamp(count, 1, 60);
            _buildKey = null;
        }

        public override void Refresh()
        {
            if (!Visible || Game.Company == null) return;
            var company = Game.Company;
            var designs = company.SatelliteDesigns;
            if (_selected == null || !designs.Contains(_selected)) _selected = designs.FirstOrDefault();

            string tabsKey = string.Join("|", designs.Select(d => d.Name)) + "#" + company.SatelliteDesignsVersion + "#" + company.Research.Version;
            if (tabsKey != _tabsKey) BuildTabs(company);
            for (int i = 0; i < _tabButtons.Count && i < designs.Count; i++) Ui.SetClass(_tabButtons[i], "btn--active", designs[i] == _selected);

            bool empty = _selected == null;
            Ui.Show(_empty, empty);
            Ui.Show(_editor, !empty);
            if (empty)
            {
                Ui.SetText(_emptyText, CanDesign(company, PayloadKind.Communications) || CanDesign(company, PayloadKind.EarthImaging)
                    ? "No satellite designs yet. Start one with the buttons above."
                    : "Your company can't build satellites yet. Research CubeSats and a small satellite bus, then Communications payloads " +
                      "or Imaging and weather payloads.");
                return;
            }

            var design = _selected;
            if (_name.focusController?.focusedElement != _name && _name.value != design.Name) _name.SetValueWithoutNotify(design.Name);
            Ui.SetText(_kindLabel, design.Kind == PayloadKind.Communications ? "Communications" : "Earth imaging");

            int ready = company.StoredCount(design);
            Ui.SetText(_buildTab, ready > 0 ? $"Build and buy ({ready} ready)" : "Build and buy");
            Ui.SetClass(_designTab, "btn--active", !_showBuild);
            Ui.SetClass(_buildTab, "btn--active", _showBuild);
            Ui.Show(_designView, !_showBuild);
            Ui.Show(_buildView, _showBuild);
            Ui.SetText(_delete, _confirmDelete ? "Click again to delete" : "Delete design");
            Ui.SetClass(_delete, "btn--danger", _confirmDelete);
            if (_showBuild)
            {
                RefreshBuild(company, design);
                return;
            }

            // Satellites built or on order are built to this design: it can't change under them.
            int tied = company.SatellitesTiedTo(design);
            bool locked = tied > 0;
            _mass.SetEnabled(!locked);
            _delete.SetEnabled(!locked);
            Ui.Show(_lockNote, locked);
            if (locked)
            {
                Ui.SetText(_lockNote, $"{tied} {design.Name} satellite{(tied == 1 ? " is" : "s are")} built or on order to this design, so it can't " +
                                      "change until they fly. Copy it to make a new version.");
            }

            double max = Math.Max(10, company.MaxSatelliteKg);
            _mass.highValue = (float)Math.Log10(max);
            _mass.lowValue = 1;
            _mass.SetValueWithoutNotify((float)Math.Log10(Math.Max(10, design.MassKg)));
            Ui.SetText(_massValue, design.MassKg >= 1_000 ? $"{design.MassKg / 1000:0.00} t" : $"{design.MassKg:N0} kg");
            string massHint = design.MassKg > company.MaxSatelliteKg
                ? $"Too heavy: your satellite bus tops out at {company.MaxSatelliteKg:N0} kg. Research a bigger bus."
                : $"Bigger satellites carry more capacity, and need a bigger rocket. Your bus goes up to {company.MaxSatelliteKg:N0} kg.";
            Ui.SetText(_massHint, massHint);
            Ui.SetClass(_massHint, "warn", design.MassKg > company.MaxSatelliteKg);

            string slotsKey = $"{design.GetHashCode()}|{string.Join(",", design.Parts.Select(p => p.Id))}|{company.Research.Version}|{locked}";
            if (slotsKey != _slotsKey)
            {
                _slotsKey = slotsKey;
                BuildSlots(company, design, locked);
            }

            string statsKey = $"{slotsKey}|{design.MassKg}|{company.Facilities.Version}|{Game.Clock.NowUtc:yyyyMM}";
            if (statsKey != _statsKey)
            {
                _statsKey = statsKey;
                BuildStats(company, design);
            }
        }

        private static bool CanDesign(Core.Business.Company company, PayloadKind kind) => company.PayloadProblem(kind, 1) == null;

        private void BuildTabs(Core.Business.Company company)
        {
            var designs = company.SatelliteDesigns;
            _tabsKey = string.Join("|", designs.Select(d => d.Name)) + "#" + company.SatelliteDesignsVersion + "#" + company.Research.Version;
            _tabs.Clear();
            _tabButtons.Clear();
            foreach (var design in designs)
            {
                var d = design;
                var tab = Ui.Button(d.Name, () => Select(d), "btn--tab");
                _tabButtons.Add(tab);
                _tabs.Add(tab);
            }
            if (CanDesign(company, PayloadKind.Communications)) _tabs.Add(Ui.Button("+ Communications", () => NewDesign(PayloadKind.Communications), "btn--small"));
            if (CanDesign(company, PayloadKind.EarthImaging)) _tabs.Add(Ui.Button("+ Imaging", () => NewDesign(PayloadKind.EarthImaging), "btn--small"));
            if (designs.Count > 0) _tabs.Add(Ui.Button("Copy", CopyDesign, "btn--small"));
        }

        private void NewDesign(PayloadKind kind)
        {
            var company = Game.Company;
            int n = company.SatelliteDesigns.Count(d => d.Kind == kind) + 1;
            string name = $"{(kind == PayloadKind.Communications ? "Comsat" : "Imager")} {n}";
            double kg = Math.Min(company.MaxSatelliteKg, kind == PayloadKind.Communications ? 300 : 200);
            var design = new SatelliteDesign(name, kind, kg);
            // Start from the best parts the company knows: a new design is usually meant to use new research.
            foreach (var slot in SatellitePartCatalog.SlotsFor(kind))
            {
                var best = SatellitePartCatalog.For(slot, kind).LastOrDefault(p => p.Requires == null || company.Research.Knows(p.Requires));
                if (best != null) design.SetPart(slot, best.Id);
            }
            company.AddSatelliteDesign(design);
            Select(design);
        }

        private void CopyDesign()
        {
            if (_selected == null) return;
            var copy = _selected.Copy(_selected.Name + " Mk" + (Game.Company.SatelliteDesigns.Count(d => d.Kind == _selected.Kind) + 1));
            Game.Company.AddSatelliteDesign(copy);
            Select(copy);
        }

        private void DeleteClicked()
        {
            if (_selected == null || Game.Company.SatellitesTiedTo(_selected) > 0) return;
            if (!_confirmDelete)
            {
                _confirmDelete = true;
                return;
            }
            Game.Company.RemoveSatelliteDesign(_selected);
            _selected = null;
            _confirmDelete = false;
        }

        // ----- Slots ------------------------------------------------------------------------------------

        private void BuildSlots(Core.Business.Company company, SatelliteDesign design, bool locked)
        {
            _slots.Clear();
            foreach (var slot in SatellitePartCatalog.SlotsFor(design.Kind))
            {
                var card = Ui.Element("sat-slot");
                card.Add(Ui.Label(SatellitePartCatalog.SlotName(slot).ToUpperInvariant(), "sat-slot-name"));
                var options = Ui.Row("sat-options");
                var chosen = design.Part(slot);
                foreach (var part in SatellitePartCatalog.For(slot, design.Kind))
                {
                    var p = part;
                    bool known = p.Requires == null || company.Research.Knows(p.Requires);
                    var button = Ui.Button(p.Name, () =>
                    {
                        if (Game.Company.SatellitesTiedTo(design) == 0) design.SetPart(slot, p.Id);
                    }, "btn--small", "sat-option");
                    Ui.SetClass(button, "btn--active", p == chosen);
                    Ui.SetClass(button, "sat-option--locked", !known);
                    button.SetEnabled(known && !locked);
                    button.tooltip = known ? p.Effect : $"Research {TechTree.Get(p.Requires).Name} to unlock. {p.Effect}";
                    options.Add(button);
                }
                card.Add(options);
                card.Add(Ui.Label(chosen.Effect, "muted", "wrap", "sat-effect"));
                if (chosen.Requires != null && !company.Research.Knows(chosen.Requires))
                    card.Add(Ui.Label($"Needs {TechTree.Get(chosen.Requires).Name}: research it before building this design.", "warn"));
                var next = SatellitePartCatalog.For(slot, design.Kind).FirstOrDefault(p => p.Requires != null && !company.Research.Knows(p.Requires));
                if (next != null) card.Add(Ui.Label($"Next: {next.Name}, from {TechTree.Get(next.Requires).Name}.", "muted", "sat-next"));
                _slots.Add(card);
            }
        }

        // ----- Figures ----------------------------------------------------------------------------------

        private void BuildStats(Core.Business.Company company, SatelliteDesign design)
        {
            _stats.Clear();
            var low = company.DesignPerformance(design, LowKm);
            var medium = company.DesignPerformance(design, MediumKm);
            double one = company.DesignUnitCostMillions(design);
            double batch = company.DesignCostMillions(design, BatchExample) / BatchExample;
            var quote = Game.Market?.SatelliteQuotes(design, BatchExample).FirstOrDefault();
            string makers = quote == null ? "no maker builds it" : $"makers charge from {Format.Money(quote.PriceMillions / BatchExample)}";
            Ui.SetText(Ui.Stat(_stats, "Build cost"), company.CanBuildSatellites
                ? $"{Format.Money(batch)} each in your factory, in a batch of {BatchExample}; {makers}"
                : $"no factory of your own: {makers} each in a batch of {BatchExample} (your own factory: about {Format.Money(batch)})");
            Ui.SetText(Ui.Stat(_stats, "Lifespan"), Math.Abs(low.LifeYears - medium.LifeYears) < 0.05
                ? $"{low.LifeYears:0.#} years"
                : $"{low.LifeYears:0.#} years in low orbit, {medium.LifeYears:0.#} in medium orbit");

            if (design.Kind == PayloadKind.Communications)
            {
                var shellLow = new Shell(LowKm, 53, 1, design.MassKg, 0, low.CapacityFactor, low.ElevationReliefDeg, low.LatencyBonus);
                var shellMedium = new Shell(MediumKm, 53, 1, design.MassKg, 0, medium.CapacityFactor, medium.ElevationReliefDeg, medium.LatencyBonus);
                Ui.SetText(Ui.Stat(_stats, "Capacity"),
                    $"{Format.Count(Coverage.CapacityUnits(shellLow))} homes at {LowKm:N0} km, {Format.Count(Coverage.CapacityUnits(shellMedium))} at {MediumKm:N0} km  (\u00d7{low.CapacityFactor:0.00})");
                double elevation = Coverage.MinElevationDeg(NetworkProduct.Broadband, shellLow);
                Ui.SetText(Ui.Stat(_stats, "Coverage"),
                    $"dishes work from {elevation:0}\u00b0 up; each satellite reaches {Coverage.FootprintDeg(shellLow, NetworkProduct.Broadband) * 111:N0} km around it at {LowKm:N0} km, " +
                    $"{Coverage.FootprintDeg(shellMedium, NetworkProduct.Broadband) * 111:N0} km at {MediumKm:N0} km");
                Ui.SetText(Ui.Stat(_stats, "Connection quality"),
                    $"{Coverage.LatencyFactor(shellLow) * 100:0}% in low orbit, {Coverage.LatencyFactor(shellMedium) * 100:0}% in medium orbit (100% = quickest)");
            }
            else
            {
                double income = company.DesignIncomeMillions(design);
                Ui.SetText(Ui.Stat(_stats, "Income"), income > 0 ? $"{Format.Money(income)} a month (\u00d7{low.IncomeFactor:0.00} for its parts)" : "none yet");
                if (income > 0)
                {
                    double life = low.LifeYears * 12 * income;
                    Ui.SetText(Ui.Stat(_stats, "Over its life"), $"about {Format.Money(life)} earned for {Format.Money(one)} to build, before launch");
                }
            }
            int clients = 1 + (int)Math.Floor(design.MassKg / 1000 * 3 * low.CapacityFactor + 1e-9);
            Ui.SetText(Ui.Stat(_stats, "Service contracts"), $"{clients} client{(clients == 1 ? "" : "s")} at a time");
            string problem = company.DesignProblem(design, design.MassKg);
            if (problem != null) _stats.Add(Ui.Label(problem, "warn", "wrap"));
        }
    
        // ----- Build and buy ----------------------------------------------------------------------------

        private void RefreshBuild(Company company, SatelliteDesign design)
        {
            int count = _buildCount;
            _buildSlider.SetValueWithoutNotify(count);
            Ui.SetText(_buildValue, count.ToString());
            var now = Game.Clock.NowUtc;
            string key = $"{design.GetHashCode()}|{design.Version}|{count}|{company.ProductionVersion}|{company.Facilities.Version}|" +
                         $"{company.Research.Version}|{company.FreeProductionLines}|{now:yyyyMMdd}|{Math.Floor(company.FundsMillions)}";
            if (key == _buildKey) return;
            _buildKey = key;

            BuildStock(company, design, now);

            var quotes = Game.Market?.SatelliteQuotes(design, count).ToList() ?? new List<SatelliteQuote>();
            double own = company.DesignCostMillions(design, count);
            double list = company.DesignListCostMillions(design, count);
            var cheapest = quotes.FirstOrDefault();
            string saving;
            bool good = false;
            if (cheapest == null)
                saving = "No satellite maker builds this design (it's too big or of a kind they don't make): only your own factory can.";
            else if (company.CanBuildSatellites)
            {
                double saved = cheapest.PriceMillions - own;
                good = saved > 0;
                saving = saved > 0
                    ? $"Building these {count} yourself costs {Format.Money(own)}; {cheapest.Maker.Name} charges {Format.Money(cheapest.PriceMillions)}. " +
                      $"You save {Format.Money(saved)} ({saved / cheapest.PriceMillions * 100:0}%)."
                    : $"{cheapest.Maker.Name} builds these {count} for {Format.Money(cheapest.PriceMillions)}, less than your factory's {Format.Money(own)}.";
            }
            else
            {
                double saved = cheapest.PriceMillions - own;
                saving = $"Without a factory you pay the makers' margin: {Format.Money(cheapest.PriceMillions)} from {cheapest.Maker.Name}. " +
                         $"With your own factory these {count} would cost about {Format.Money(own)}, {Format.Money(saved)} ({saved / cheapest.PriceMillions * 100:0}%) less.";
            }
            Ui.SetText(_saving, saving);
            Ui.SetClass(_saving, "good", good);

            BuildOwnCard(company, design, count, own, list);
            BuildMakerCard(company, design, count, quotes, now);
        }

        /// <summary>What's ready, and what's being built or is on its way.</summary>
        private void BuildStock(Company company, SatelliteDesign design, DateTime now)
        {
            _stock.Clear();
            int ready = company.StoredCount(design);
            var stored = company.Stored.FirstOrDefault(s => s.Design == design);
            Ui.SetText(Ui.Stat(_stock, "Ready to launch"), ready == 0 ? "none yet"
                : $"{ready}  (built for {Format.Money(stored.ValueMillions)}, already paid)");
            var orders = company.Orders.Where(o => o.Design == design).ToList();
            if (orders.Count == 0)
            {
                _stock.Add(Ui.Label(ready == 0 ? "Nothing on order. Order some below to fly this design." : "Nothing more on order.", "muted", "wrap"));
            }
            foreach (var order in orders)
            {
                var o = order;
                var row = Ui.Row("sat-order");
                string text;
                if (o.Bought)
                    text = $"{o.Count} from {o.MakerName}, arriving {o.DeliveryUtc:d MMM yyyy}";
                else
                {
                    double left = company.MonthsLeft(o, now);
                    string when = double.IsInfinity(left) ? "waiting for a free production line" : $"all ready in about {MonthsText(left)}";
                    text = $"Building {o.Count} in your factory: {o.Built} done, {when}";
                }
                row.Add(Ui.Label(text, "wrap", "sat-order-text"));
                if (!o.Bought)
                {
                    row.Add(Ui.Element("spacer"));
                    var cancel = Ui.Button("Cancel", () => Game.Company.CancelOrder(o), "btn--small");
                    cancel.tooltip = $"Stop the order. Finished satellites stay in storage; the {o.Remaining} not yet finished are refunded " +
                                     $"({Format.Money(o.UnitCostMillions * o.Remaining)}).";
                    row.Add(cancel);
                }
                _stock.Add(row);
            }
            int others = company.Orders.Count(o => !o.Bought && o.Design != design);
            if (others > 0) _stock.Add(Ui.Label($"Your factory also has {others} order{(others == 1 ? "" : "s")} for other designs; it works through them oldest first.", "muted", "wrap"));
        }

        private void BuildOwnCard(Company company, SatelliteDesign design, int count, double own, double list)
        {
            _ownCard.Clear();
            _ownCard.Add(Ui.Label("YOUR FACTORY", "section"));
            var discounts = company.SatelliteDiscounts().ToList();
            string why = discounts.Count == 0 ? "no discounts yet: factory modules and research bring the price down"
                : string.Join(", ", discounts.Select(d => $"−{(1 - d.Factor) * 100:0}% {d.Name.ToLowerInvariant()}"));
            Ui.SetText(Ui.Stat(_ownCard, "Price"), $"{Format.Money(own)}  ({Format.Money(own / count)} each)");
            _ownCard.Add(Ui.Label($"List price {Format.Money(list / count)} each; {why}.", "muted", "wrap", "hint"));

            if (!company.CanBuildSatellites)
            {
                var factory = company.Facilities.Get(FacilityKind.SatelliteFactory);
                string text = factory.Level > 0
                    ? "Your satellite factory is out of service. Repair it in Facilities to build again."
                    : $"You have no satellite factory. One costs {Format.Money(FacilityCatalog.BuildCostMillions(FacilityKind.SatelliteFactory, 1))} " +
                      $"and {FacilityCatalog.BuildMonths(FacilityKind.SatelliteFactory, 1)} months to build, then " +
                      $"{Format.Money(FacilityCatalog.UpkeepMillions(FacilityKind.SatelliteFactory, 1))} a month to run. Each clean room adds a production line.";
                _ownCard.Add(Ui.Label(text, "warn", "wrap"));
                _ownCard.Add(Ui.Button("Open Facilities", () => Hud.ShowFacilities(true), "btn--small"));
                return;
            }

            int lines = company.ProductionLines, free = company.FreeProductionLines;
            string lineText = $"{lines} production line{(lines == 1 ? "" : "s")}";
            if (free < lines) lineText += $", {lines - free} busy with clients' satellites";
            double months = company.MonthsToBuild(design, count);
            Ui.SetText(Ui.Stat(_ownCard, "Ready in"), double.IsInfinity(months) ? "when a line is free" : $"about {MonthsText(months)}");
            double first = Company.FirstUnitMonths(design.MassKg), repeat = company.RepeatUnitMonths(design.MassKg) * Company.SeriesLearning(count);
            string repeats = count > 1 ? $", each repeat in this order {repeat:0.0#}" : "";
            _ownCard.Add(Ui.Label($"{lineText}. The first one takes {first:0.#} months on a line{repeats}; free lines work together. " +
                                  "Clean rooms add lines; a series production line speeds up repeats.", "muted", "wrap", "hint"));

            string problem = company.BuildProblem(design, count);
            if (problem != null) _ownCard.Add(Ui.Label(problem, "warn", "wrap"));
            var build = Ui.Button($"Build {count} in your factory", () => Order(design, count), "btn--primary");
            build.SetEnabled(problem == null);
            _ownCard.Add(build);
        }

        private void BuildMakerCard(Company company, SatelliteDesign design, int count, List<SatelliteQuote> quotes, DateTime now)
        {
            _makerCard.Clear();
            _makerCard.Add(Ui.Label("BUY FROM A MAKER", "section"));
            if (quotes.Count == 0)
            {
                _makerCard.Add(Ui.Label("No maker can build this design: it's too heavy for them, or a kind they don't make.", "muted", "wrap"));
                return;
            }
            foreach (var quote in quotes)
            {
                var q = quote;
                var row = Ui.Row("sat-quote");
                row.Add(Ui.Label($"{q.Maker.Name}: {Format.Money(q.PriceMillions)} ({Format.Money(q.PriceMillions / count)} each), arrives {now.AddMonths(q.Months):MMM yyyy}",
                    "wrap", "sat-order-text"));
                row.Add(Ui.Element("spacer"));
                string problem = Game.Market.BuySatellitesProblem(design, count, q);
                var buy = Ui.Button("Buy", () => Buy(design, count, q), "btn--small");
                buy.SetEnabled(problem == null);
                buy.tooltip = problem ?? $"Pay {Format.Money(q.PriceMillions)} now; {q.Maker.Name} delivers all {count} in {q.Months} months.";
                row.Add(buy);
                _makerCard.Add(row);
            }
            _makerCard.Add(Ui.Label("Makers charge about 30% over the list price for their margin, and build to your design.", "muted", "wrap", "hint"));
        }

        private static string MonthsText(double months) =>
            months < 1.05 ? "a month" : months < 1.5 ? "1 month" : $"{Math.Round(months):0} months";

        private void Order(SatelliteDesign design, int count)
        {
            try
            {
                Game.Company.OrderSatellites(design, count, Game.Clock.NowUtc);
                Hud.Status.Toast($"Your factory is building {count} {design.Name}.", 4f);
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
            _buildKey = null;
        }

        private void Buy(SatelliteDesign design, int count, SatelliteQuote quote)
        {
            if (Game.Market == null) return;
            try
            {
                Game.Market.BuySatellites(design, count, quote, Game.Clock.NowUtc);
                Hud.Status.Toast($"{quote.Maker.Name} is building {count} {design.Name} for you, delivered in {quote.Months} months.", 5f);
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
            _buildKey = null;
        }
    }
}
