using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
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
    /// of the design does. Satellites already in orbit keep the parts they were built with.
    /// </summary>
    public sealed class SatelliteDesignerPanel : HudPart
    {
        /// <summary>Altitudes the figures are shown for: a typical low orbit and a typical medium orbit.</summary>
        private const double LowKm = 550, MediumKm = 8_000;

        private const int BatchExample = 20;

        private readonly VisualElement _tabs, _empty, _editor, _slots, _stats;
        private readonly Label _emptyText;
        private readonly TextField _name;
        private readonly Slider _mass;
        private readonly Label _massValue, _massHint, _kindLabel;
        private readonly Button _delete;
        private readonly List<Button> _tabButtons = new List<Button>();

        private SatelliteDesign _selected;
        private string _tabsKey, _slotsKey, _statsKey;
        private bool _confirmDelete;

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

            var massRow = Ui.Field(_editor, "Mass");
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
            _editor.Add(_massHint);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("sat-scroll");
            _slots = Ui.Element("sat-slots");
            scroll.Add(_slots);
            _editor.Add(scroll);

            _editor.Add(Ui.Label("WHAT ONE SATELLITE DOES", "section"));
            _stats = Ui.Element("stage-card", "summary", "sat-stats");
            _editor.Add(_stats);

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

            string slotsKey = $"{design.GetHashCode()}|{string.Join(",", design.Parts.Select(p => p.Id))}|{company.Research.Version}";
            if (slotsKey != _slotsKey)
            {
                _slotsKey = slotsKey;
                BuildSlots(company, design);
            }

            string statsKey = $"{slotsKey}|{design.MassKg}|{company.Facilities.Version}";
            if (statsKey != _statsKey)
            {
                _statsKey = statsKey;
                BuildStats(company, design);
            }

            Ui.SetText(_delete, _confirmDelete ? "Click again to delete" : "Delete design");
            Ui.SetClass(_delete, "btn--danger", _confirmDelete);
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
            if (_selected == null) return;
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

        private void BuildSlots(Core.Business.Company company, SatelliteDesign design)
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
                    var button = Ui.Button(p.Name, () => design.SetPart(slot, p.Id), "btn--small", "sat-option");
                    Ui.SetClass(button, "btn--active", p == chosen);
                    Ui.SetClass(button, "sat-option--locked", !known);
                    button.SetEnabled(known);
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
            Ui.SetText(Ui.Stat(_stats, "Build cost"), $"{Format.Money(one)} alone, {Format.Money(batch)} each in a batch of {BatchExample}");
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
    }
}
