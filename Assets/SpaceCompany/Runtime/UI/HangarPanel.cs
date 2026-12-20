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
        private readonly VisualElement _editor;
        private readonly VisualElement _empty;
        private readonly Label _emptyText;
        private readonly Button _newDesign;
        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly TextField _name;
        private readonly ScrollView _stageList;
        private readonly List<StageView> _stageViews = new List<StageView>();
        private readonly VisualElement _performance;
        private readonly VisualElement _recovery;
        private readonly Toggle _recover;
        private readonly Label _recoveryNote;
        private readonly Button _useForEstimates;
        private readonly Estimates _estimates = new Estimates();

        private int _selected;
        private RocketBlueprint _builtFor;
        private int _builtTabs = -1;
        private string _performanceKey;

        public HangarPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "hangar"))
        {
            Ui.Header(Root, "Hangar", () => Visible = false, Core.Graphics.UiIcon.Hangar);
            Root.Add(SatelliteDesignerPanel.ModeTabs(hud, rockets: true));
            Root.Add(Ui.Label("Stack stages, choose engines and size the tanks. Figures update as you go.", "subtitle"));

            _tabs = Ui.Row("tabs");
            Root.Add(_tabs);

            _empty = Ui.Element("hangar-empty");
            _emptyText = Ui.Label("", "muted");
            _empty.Add(_emptyText);
            var emptyActions = Ui.Row("actions");
            _newDesign = Ui.Button("Start a new design", NewDesign, "btn--primary");
            emptyActions.Add(_newDesign);
            emptyActions.Add(Ui.Button("Open research", () => Hud.ShowResearch(true)));
            _empty.Add(emptyActions);
            Root.Add(_empty);

            _editor = Ui.Element("hangar-editor");
            Root.Add(_editor);

            var nameRow = Ui.Field(_editor, "Name");
            _name = Ui.TextField(40);
            _name.RegisterValueChangedCallback(e =>
            {
                if (!string.IsNullOrWhiteSpace(e.newValue)) Current.Name = e.newValue;
            });
            nameRow.Add(_name);

            _stageList = new ScrollView(ScrollViewMode.Vertical);
            _stageList.AddToClassList("stage-list");
            _editor.Add(_stageList);

            // Reuse: land the first stage and fly it again.
            _recovery = Ui.Row("recovery-row");
            _recover = Ui.Toggle("Land the first stage and fly it again", false, e =>
            {
                Current.RecoverFirstStage = e.newValue;
                _performanceKey = null;
            });
            _recovery.Add(_recover);
            _recoveryNote = Ui.Label("", "muted", "wrap", "recovery-note");
            _recovery.Add(_recoveryNote);
            _editor.Add(_recovery);

            _editor.Add(Ui.Label("PERFORMANCE", "section"));
            _performance = Ui.Element("performance");
            _editor.Add(_performance);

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
            _editor.Add(actions);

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
            if (!Visible) return;
            if (_builtTabs != Game.Blueprints.Count) BuildTabs();
            bool empty = Game.Blueprints.Count == 0;
            Ui.Show(_empty, empty);
            Ui.Show(_editor, !empty);
            if (empty)
            {
                RefreshEmpty();
                return;
            }
            var bp = Current;

            for (int i = 0; i < _tabButtons.Count; i++)
            {
                Ui.SetText(_tabButtons[i], Game.Blueprints[i].Name);
                Ui.SetClass(_tabButtons[i], "btn--active", i == _selected);
            }

            if (NeedsRebuild(bp)) BuildStages(bp);
            foreach (var view in _stageViews) view.Refresh();

            RefreshRecovery(bp);
            Ui.SetClass(_useForEstimates, "btn--active", Game.ActiveBlueprint == bp);
            Ui.SetText(_useForEstimates, Game.ActiveBlueprint == bp ? "Used for site estimates" : "Use for site estimates");
            RefreshPerformance(bp);
        }

        /// <summary>The recovery switch: shown once the company can land boosters (or the design already lands one).</summary>
        private void RefreshRecovery(RocketBlueprint bp)
        {
            var company = Game.Company;
            bool can = company.CanRecoverBoosters;
            Ui.Show(_recovery, (can || bp.RecoverFirstStage) && !bp.IsHired);
            if (_recover.value != bp.RecoverFirstStage) _recover.SetValueWithoutNotify(bp.RecoverFirstStage);
            _recover.SetEnabled(can || bp.RecoverFirstStage);
            string note;
            if (!can) note = "Research Booster landing legs to land boosters.";
            else if (!bp.RecoverFirstStage)
                note = $"Keeps {RocketBlueprint.RecoveryReserveShare:P0} of the first stage's propellant for the landing and adds legs and fins: " +
                       "less payload, but a landed booster flies again for a fraction of its cost.";
            else
            {
                var fleet = company.FlyableBoosters(bp.Name).ToList();
                string boosters = fleet.Count == 0
                    ? "No boosters yet: the next flight builds one."
                    : $"Boosters ready: {string.Join(", ", fleet.Take(6).Select(b => $"{b.Name} ({b.Flights} flight{(b.Flights == 1 ? "" : "s")})"))}" +
                      (fleet.Count > 6 ? $" and {fleet.Count - 6} more" : "") + ".";
                note = $"{boosters} Each lasts {company.BoosterLife} flights. Landing success {(1 - company.LandingFailureChance) * 100:0}%.";
            }
            Ui.SetText(_recoveryNote, note);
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
            if (Game.Blueprints.Count > 0) _tabs.Add(Ui.Button("+ Copy", CopyDesign, "btn--small"));
            Ui.Show(_tabs, Game.Blueprints.Count > 0);
        }

        private void RefreshEmpty()
        {
            var company = Game.Company;
            bool hasEngines = company.AvailableEngines.Count > 0;
            string text = hasEngines
                ? "No rocket designs yet. Start one here with engines bought from Corvane Propulsion, or research your own; " +
                  "it can fly once your company knows Telemetry and range safety."
                : "Your company doesn't know how to build rocket engines yet. Hired rockets in the Launch window " +
                  "carry your satellites until then, or research Small kerosene engines to start building your own.";
            if (hasEngines && company.CanFlyOwnRockets) text = "No rocket designs yet. Start one here.";
            Ui.SetText(_emptyText, text);
            Ui.Show(_newDesign, hasEngines);
        }

        private void NewDesign()
        {
            var engines = Game.Company.AvailableEngines;
            if (engines.Count == 0) return;
            var booster = engines.FirstOrDefault(e => !e.IsVacuumOnly) ?? engines[0];
            var upper = engines.FirstOrDefault(e => e.IsVacuumOnly) ?? booster;
            var stages = new List<StageBlueprint> { new StageBlueprint(booster.Id, 9, 22) };
            if (Game.Company.MaxStages > 1) stages.Add(new StageBlueprint(upper.Id, 1, 4));
            Game.AddBlueprint(new RocketBlueprint("New rocket", stages));
            _selected = Game.Blueprints.Count - 1;
        }

        private void CopyDesign()
        {
            var designs = Game.Blueprints;
            var copy = Current.Clone();
            copy.Name = Current.Name + " Mk" + (designs.Count + 1);
            Game.AddBlueprint(copy);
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

            var engines = Game.Company.AvailableEngines;
            int maxStages = Game.Company.MaxStages;
            bool roomForMore = bp.Stages.Count < maxStages && engines.Count > 0;
            var upper = engines.FirstOrDefault(e => e.IsVacuumOnly) ?? engines.FirstOrDefault();
            var booster = engines.LastOrDefault(e => !e.IsVacuumOnly) ?? engines.FirstOrDefault();
            if (roomForMore)
            {
                _stageList.Add(Ui.Button("+ Add an upper stage on top",
                    () => bp.Stages.Add(new StageBlueprint(upper.Id, 1, 5)), "btn--add"));
            }

            // Top of the rocket first, like it stands on the pad.
            for (int i = bp.Stages.Count - 1; i >= 0; i--)
            {
                var view = new StageView(bp, i, engines);
                _stageViews.Insert(0, view);
                _stageList.Add(view.Card);
            }

            if (roomForMore)
            {
                _stageList.Add(Ui.Button("+ Add a booster stage underneath",
                    () => bp.Stages.Insert(0, new StageBlueprint(booster.Id, 3, 100)), "btn--add"));
            }
            else if (bp.Stages.Count >= maxStages && maxStages < RocketBlueprint.MaxStages)
            {
                _stageList.Add(Ui.Label($"Research Fairings and staging to stack more than {maxStages} stages.", "muted", "hint"));
            }
            _performanceKey = null;
        }

        private void RefreshPerformance(RocketBlueprint bp)
        {
            var site = Game.SelectedSite ?? Game.HomeSite ?? LaunchSiteCatalog.All[0];
            bp.Tech = Game.Company.RocketTech;
            string key = Estimates.Signature(bp) + "|" + site.Id + "|" + Game.Company.MaxStages + "|" + Game.Company.Facilities.Version + "|" +
                         Game.Company.Launches.Count + "|" + Game.Company.Research.Version + "|" + bp.RecoverFirstStage;
            if (key == _performanceKey) return;
            _performanceKey = key;

            _performance.Clear();
            var errors = bp.ValidationErrors().ToList();
            if (bp.Stages.Count > Game.Company.MaxStages)
            {
                errors.Add($"Your company can only stack {Game.Company.MaxStages} stages until it researches Fairings and staging.");
            }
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
            AddPadFit(report.Stages[0].IgnitionMassKg);

            var twr = Ui.Stat(_performance, "Liftoff thrust-to-weight");
            bool twrOk = report.LiftoffTwr >= PayloadCalculator.MinimumLiftoffTwr;
            twr.text = twrOk ? $"{report.LiftoffTwr:F2}" : $"{report.LiftoffTwr:F2}  (needs {PayloadCalculator.MinimumLiftoffTwr:F2})";
            if (!twrOk) twr.AddToClassList("warn");

            var company = Game.Company;
            if (bp.RecoverFirstStage && !bp.IsHired)
            {
                Ui.Stat(_performance, "Cost per launch").text =
                    $"{Format.Money(company.ReflightCostMillions(bp))} with a landed booster, {Format.Money(company.NewBoosterFlightCostMillions(bp))} with a new one";
            }
            else
            {
                Ui.Stat(_performance, "Cost per launch").text = Format.Money(bp.CostMillions);
            }
            AddReliability(bp);

            _estimates.Update(site, bp, Game.AscentLossesFor(bp));
            var leo = Ui.Stat(_performance, $"Payload to {Estimates.LeoAltitudeM / 1000:N0} km from {site.Name}");
            leo.text = Format.Tonnes(_estimates.LeoPayloadKg);
            leo.AddToClassList(_estimates.LeoPayloadKg > 0 ? "good" : "warn");
            Ui.Stat(_performance, "Payload to sun-synchronous").text =
                _estimates.SsoReachable ? Format.Tonnes(_estimates.SsoPayloadKg) : "not reachable";
        }

        /// <summary>Chance of reaching orbit: low for a new design, better with every flight and with quality work.</summary>
        private void AddReliability(RocketBlueprint bp)
        {
            var company = Game.Company;
            int flights = company.FlightsOf(bp);
            double reliability = company.Reliability(bp);
            var stat = Ui.Stat(_performance, "Reliability");
            string record = flights == 0 ? "new design" : flights == 1 ? "1 flight" : $"{flights:N0} flights";
            stat.text = $"{reliability * 100:0.0}%  ({record})";
            if (reliability >= 0.97) stat.AddToClassList("good");
            else if (reliability < 0.92) stat.AddToClassList("warn");
            if (flights < Core.Rockets.LaunchReliability.FlightsToMature)
            {
                _performance.Add(Ui.Label("Every flight makes a design safer. A quality lab and a flight dynamics team help too.", "muted", "stat-note"));
            }
        }

        /// <summary>Which of the company's pads can take the rocket (empty, before any payload).</summary>
        private void AddPadFit(double liftoffKg)
        {
            var facilities = Game.Company.Facilities;
            var sites = facilities.PadSites().ToList();
            var stat = Ui.Stat(_performance, "Your launch pads");
            if (sites.Count == 0)
            {
                stat.text = "none yet: build one in Facilities";
                stat.AddToClassList("warn");
                return;
            }
            var fits = sites.Where(s => liftoffKg / 1000 <= facilities.PadCapacityTonnes(s)).Select(s => s.Name).ToList();
            if (fits.Count > 0)
            {
                stat.text = "fits " + string.Join(", ", fits);
                stat.AddToClassList("good");
                return;
            }
            double biggest = sites.Max(s => facilities.PadCapacityTonnes(s));
            stat.text = $"too heavy: your biggest pad takes {biggest:N0} t. Upgrade a pad in Facilities";
            stat.AddToClassList("warn");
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
                _engineChoices = _engines.Select(e => (e.IsVacuumOnly ? e.Name + " (vacuum)" : e.Name) +
                                                     (e.SoldToAll && !rocket.Tech.MakesOwnEngines(e.Maker) ? " (bought)" : "")).ToList();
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
                string made = engine.SoldToAll && _rocket.Tech.MakesOwnEngines(engine.Maker)
                    ? "  You own its maker, so you build it in-house at cost."
                    : "";
                Ui.SetText(_engineInfo, $"{engine.Description}{made}  {EngineStats(engine, _rocket.Tech)}");
                Ui.SetText(_count, Stage.EngineCount.ToString());
                Ui.SetText(_propellantValue, $"{Stage.PropellantTonnes:N1} t");
                Ui.SetText(_masses,
                    $"Dry {Format.Tonnes(Stage.DryMass(_rocket.Tech))}   \u00b7   Full {Format.Tonnes(Stage.DryMass(_rocket.Tech) + Stage.PropellantKg)}   \u00b7   Cost {Format.Money(Stage.Cost(_rocket.Tech))}");
            }

            private int EngineIndex(string id)
            {
                for (int i = 0; i < _engines.Count; i++)
                {
                    if (_engines[i].Id == id) return i;
                }
                return 0;
            }

            private static string EngineStats(EngineModel e, RocketTech tech)
            {
                string cost = Format.Money(e.CostMillions * tech.EngineCostShare(e));
                double isp = tech.IspMultiplier;
                return e.IsVacuumOnly
                    ? $"{e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspVacuumS * isp:N0} s, {e.MassKg:N0} kg, {cost} each."
                    : $"{e.ThrustSeaLevelN / 1000:N0} to {e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspSeaLevelS * isp:N0} to {e.IspVacuumS * isp:N0} s, {e.MassKg:N0} kg, {cost} each.";
            }
        }
    }
}
