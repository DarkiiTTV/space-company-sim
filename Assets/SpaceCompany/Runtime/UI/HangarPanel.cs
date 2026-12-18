using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Rocket designer: stack stages, pick engines, size the propellant tanks, and see delta-v,
    /// thrust-to-weight, cost and payload update as you go.
    /// </summary>
    public sealed class HangarPanel : HudPart
    {
        private readonly VisualElement _tabs;
        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly TextField _name;
        private readonly ScrollView _stageList;
        private readonly List<StageView> _stageViews = new List<StageView>();
        private readonly VisualElement _performance;
        private readonly Button _useForEstimates;
        private readonly Estimates _estimates = new Estimates();

        private int _selected;
        private RocketBlueprint _builtFor;
        private int _builtTabs = -1;
        private string _performanceKey;

        public HangarPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "hangar"))
        {
            Ui.Header(Root, "Hangar", () => Visible = false);
            Root.Add(Ui.Label("Stack stages, choose engines and size the tanks. Figures update as you go.", "subtitle"));

            _tabs = Ui.Row("tabs");
            Root.Add(_tabs);

            var nameRow = Ui.Field(Root, "Name");
            _name = Ui.TextField(40);
            _name.RegisterValueChangedCallback(e =>
            {
                if (!string.IsNullOrWhiteSpace(e.newValue)) Current.Name = e.newValue;
            });
            nameRow.Add(_name);

            _stageList = new ScrollView(ScrollViewMode.Vertical);
            _stageList.AddToClassList("stage-list");
            Root.Add(_stageList);

            Root.Add(Ui.Label("PERFORMANCE", "section"));
            _performance = Ui.Element("performance");
            Root.Add(_performance);

            var actions = Ui.Row("actions");
            _useForEstimates = Ui.Button("Use for site estimates", () => Game.ActiveBlueprint = Current);
            actions.Add(_useForEstimates);
            actions.Add(Ui.Element("spacer"));
            actions.Add(Ui.Button("Plan a launch with it", () =>
            {
                Game.ActiveBlueprint = Current;
                Hud.Launch.SelectRocket(Current);
                Hud.ShowLaunch(true);
            }, "btn--primary"));
            Root.Add(actions);

            Visible = false;
        }

        private RocketBlueprint Current
        {
            get
            {
                var designs = Game.Blueprints;
                _selected = Mathf.Clamp(_selected, 0, designs.Count - 1);
                return designs[_selected];
            }
        }

        public override void Refresh()
        {
            if (!Visible || Game.Blueprints.Count == 0) return;
            var bp = Current;

            if (_builtTabs != Game.Blueprints.Count) BuildTabs();
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                Ui.SetText(_tabButtons[i], Game.Blueprints[i].Name);
                Ui.SetClass(_tabButtons[i], "btn--active", i == _selected);
            }

            if (NeedsRebuild(bp)) BuildStages(bp);
            foreach (var view in _stageViews) view.Refresh();

            Ui.SetClass(_useForEstimates, "btn--active", Game.ActiveBlueprint == bp);
            Ui.SetText(_useForEstimates, Game.ActiveBlueprint == bp ? "Used for site estimates" : "Use for site estimates");
            RefreshPerformance(bp);
        }

        private void BuildTabs()
        {
            _tabs.Clear();
            _tabButtons.Clear();
            _builtTabs = Game.Blueprints.Count;
            for (int i = 0; i < Game.Blueprints.Count; i++)
            {
                int index = i;
                var tab = Ui.Button(Game.Blueprints[i].Name, () => _selected = index, "btn--tab");
                _tabButtons.Add(tab);
                _tabs.Add(tab);
            }
            _tabs.Add(Ui.Button("+ Copy", CopyDesign, "btn--small"));
        }

        private void CopyDesign()
        {
            var designs = Game.Blueprints;
            var copy = Current.Clone();
            copy.Name = Current.Name + " Mk" + (designs.Count + 1);
            designs.Add(copy);
            _selected = designs.Count - 1;
        }

        private bool NeedsRebuild(RocketBlueprint bp)
        {
            if (bp != _builtFor || _stageViews.Count != bp.Stages.Count) return true;
            for (int i = 0; i < _stageViews.Count; i++)
            {
                if (_stageViews[i].Stage != bp.Stages[i]) return true;
            }
            return false;
        }

        private void BuildStages(RocketBlueprint bp)
        {
            _builtFor = bp;
            _name.SetValueWithoutNotify(bp.Name);
            _stageList.Clear();
            _stageViews.Clear();

            bool roomForMore = bp.Stages.Count < RocketBlueprint.MaxStages;
            if (roomForMore)
            {
                _stageList.Add(Ui.Button("+ Add an upper stage on top",
                    () => bp.Stages.Add(new StageBlueprint("pip-v", 1, 5)), "btn--add"));
            }

            // Top of the rocket first, like it stands on the pad.
            for (int i = bp.Stages.Count - 1; i >= 0; i--)
            {
                var view = new StageView(bp, i, EngineCatalog.AvailableTo(Game.Company.PresetId));
                _stageViews.Insert(0, view);
                _stageList.Add(view.Card);
            }

            if (roomForMore)
            {
                _stageList.Add(Ui.Button("+ Add a booster stage underneath",
                    () => bp.Stages.Insert(0, new StageBlueprint("corvid", 3, 100)), "btn--add"));
            }
            _performanceKey = null;
        }

        private void RefreshPerformance(RocketBlueprint bp)
        {
            var site = Game.SelectedSite ?? Game.HomeSite ?? LaunchSiteCatalog.All[0];
            string key = Estimates.Signature(bp) + "|" + site.Id;
            if (key == _performanceKey) return;
            _performanceKey = key;

            _performance.Clear();
            var errors = bp.ValidationErrors().ToList();
            if (errors.Count > 0)
            {
                foreach (var error in errors) _performance.Add(Ui.Label(error, "warn"));
                return;
            }

            var report = RocketPerformance.Analyze(bp.ToDesign(), 0);
            for (int i = report.Stages.Count - 1; i >= 0; i--)
            {
                var s = report.Stages[i];
                Ui.Stat(_performance, $"Stage {i + 1}").text =
                    $"\u0394v {s.DeltaVMps:N0} m/s   TWR {s.IgnitionTwr:F2}   burn {Format.Duration(s.BurnTimeS)}";
            }

            Ui.Stat(_performance, "Total \u0394v (no payload)").text = $"{report.TotalDeltaVMps:N0} m/s";
            Ui.Stat(_performance, "Liftoff mass").text = Format.Tonnes(report.Stages[0].IgnitionMassKg);

            var twr = Ui.Stat(_performance, "Liftoff thrust-to-weight");
            bool twrOk = report.LiftoffTwr >= PayloadCalculator.MinimumLiftoffTwr;
            twr.text = twrOk ? $"{report.LiftoffTwr:F2}" : $"{report.LiftoffTwr:F2}  (needs {PayloadCalculator.MinimumLiftoffTwr:F2})";
            if (!twrOk) twr.AddToClassList("warn");

            Ui.Stat(_performance, "Cost per launch").text = Format.Money(bp.CostMillions);

            _estimates.Update(site, bp);
            var leo = Ui.Stat(_performance, $"Payload to {Estimates.LeoAltitudeM / 1000:N0} km from {site.Name}");
            leo.text = Format.Tonnes(_estimates.LeoPayloadKg);
            leo.AddToClassList(_estimates.LeoPayloadKg > 0 ? "good" : "warn");
            Ui.Stat(_performance, "Payload to sun-synchronous").text =
                _estimates.SsoReachable ? Format.Tonnes(_estimates.SsoPayloadKg) : "not reachable";
        }

        /// <summary>One stage card: engine, engine count, propellant, and mass and cost.</summary>
        private sealed class StageView
        {
            private readonly RocketBlueprint _rocket;
            private readonly List<EngineModel> _engines;
            private readonly List<string> _engineChoices;
            private readonly DropdownField _engine;
            private readonly Label _engineInfo;
            private readonly Label _count;
            private readonly Slider _propellant;
            private readonly Label _propellantValue;
            private readonly Label _masses;

            public StageView(RocketBlueprint rocket, int index, IReadOnlyList<EngineModel> available)
            {
                _rocket = rocket;
                Stage = rocket.Stages[index];
                // The company's own engines plus the generic ones, and whatever this stage already uses.
                _engines = available.ToList();
                if (!_engines.Contains(Stage.Engine)) _engines.Add(Stage.Engine);
                _engineChoices = _engines.Select(e => e.IsVacuumOnly ? e.Name + " (vacuum)" : e.Name).ToList();
                Card = Ui.Element("stage-card");

                var header = Ui.Element("header-row");
                header.Add(Ui.Label(index == 0 ? "Stage 1  \u00b7  lifts off" : $"Stage {index + 1}", "stage-title"));
                if (rocket.Stages.Count > 1)
                {
                    header.Add(Ui.Button("Remove", () => _rocket.Stages.Remove(Stage), "btn--small"));
                }
                Card.Add(header);

                var engineRow = Ui.Field(Card, "Engine");
                _engine = Ui.Dropdown(_engineChoices, EngineIndex(Stage.EngineId), e =>
                {
                    int i = _engineChoices.IndexOf(e.newValue);
                    if (i >= 0) Stage.EngineId = _engines[i].Id;
                });
                engineRow.Add(_engine);
                _engineInfo = Ui.Label("", "muted", "engine-info");
                Card.Add(_engineInfo);

                var countRow = Ui.Field(Card, "Engines");
                countRow.Add(Ui.Button("-", () => Stage.EngineCount--, "btn--small"));
                _count = Ui.Label("", "count");
                countRow.Add(_count);
                countRow.Add(Ui.Button("+", () => Stage.EngineCount++, "btn--small"));

                var propRow = Ui.Field(Card, "Propellant");
                _propellant = Ui.Slider(
                    Mathf.Log10((float)StageBlueprint.MinPropellantTonnes),
                    Mathf.Log10((float)StageBlueprint.MaxPropellantTonnes),
                    Mathf.Log10((float)Stage.PropellantTonnes),
                    e =>
                    {
                        double tonnes = System.Math.Pow(10, e.newValue);
                        Stage.PropellantTonnes = tonnes < 20 ? System.Math.Round(tonnes, 1) : System.Math.Round(tonnes);
                    });
                propRow.Add(_propellant);
                _propellantValue = Ui.Label("", "value-label");
                propRow.Add(_propellantValue);

                _masses = Ui.Label("", "muted");
                Card.Add(_masses);
            }

            public StageBlueprint Stage { get; }
            public VisualElement Card { get; }

            public void Refresh()
            {
                var engine = Stage.Engine;
                int engineIndex = EngineIndex(Stage.EngineId);
                if (_engine.value != _engineChoices[engineIndex]) _engine.SetValueWithoutNotify(_engineChoices[engineIndex]);
                Ui.SetText(_engineInfo, $"{engine.Description}  {EngineStats(engine)}");
                Ui.SetText(_count, Stage.EngineCount.ToString());
                Ui.SetText(_propellantValue, $"{Stage.PropellantTonnes:N1} t");
                Ui.SetText(_masses,
                    $"Dry {Format.Tonnes(Stage.DryMassKg)}   \u00b7   Full {Format.Tonnes(Stage.DryMassKg + Stage.PropellantKg)}   \u00b7   Cost {Format.Money(Stage.CostMillions)}");
            }

            private int EngineIndex(string id)
            {
                for (int i = 0; i < _engines.Count; i++)
                {
                    if (_engines[i].Id == id) return i;
                }
                return 0;
            }

            private static string EngineStats(EngineModel e) =>
                e.IsVacuumOnly
                    ? $"{e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspVacuumS:N0} s, {e.MassKg:N0} kg, {Format.Money(e.CostMillions)} each."
                    : $"{e.ThrustSeaLevelN / 1000:N0} to {e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspSeaLevelS:N0} to {e.IspVacuumS:N0} s, {e.MassKg:N0} kg, {Format.Money(e.CostMillions)} each.";
        }
    }
}
