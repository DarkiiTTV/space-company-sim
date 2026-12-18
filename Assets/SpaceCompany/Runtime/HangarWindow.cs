using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Rocket designer: stack stages, pick engines, size propellant tanks, and see delta-v,
    /// thrust-to-weight, cost and payload update live.
    /// </summary>
    [RequireComponent(typeof(SpaceCompanyGame))]
    public sealed class HangarWindow : MonoBehaviour
    {
        private const int WindowId = 41001;
        private const double LeoAltitudeM = 400_000;
        private const double SsoAltitudeM = 600_000;

        private SpaceCompanyGame _game;
        private Rect _rect = new Rect(330, 64, 560, 640);
        private Vector2 _scroll;
        private int _selected;
        private readonly List<Action> _pending = new List<Action>();

        private string _cacheKey;
        private string[] _errors = new string[0];
        private RocketPerformanceReport _report;
        private double _leoPayloadKg, _ssoPayloadKg;
        private bool _ssoReachable;
        private LaunchSite _referenceSite;

        public bool Visible { get; set; }

        private void Awake() => _game = GetComponent<SpaceCompanyGame>();

        private void OnGUI()
        {
            if (!Visible || _game == null || _game.Blueprints.Count == 0) return;
            _rect = GUILayout.Window(WindowId, _rect, Draw, "Hangar: rocket designer");
            HudRegistry.Register(_rect);
        }

        private void Draw(int id)
        {
            var designs = _game.Blueprints;
            _selected = Mathf.Clamp(_selected, 0, designs.Count - 1);
            var bp = designs[_selected];

            GUILayout.BeginHorizontal();
            for (int i = 0; i < designs.Count; i++)
            {
                int index = i;
                if (GUILayout.Toggle(i == _selected, designs[i].Name, GUI.skin.button) && i != _selected)
                {
                    _pending.Add(() => _selected = index);
                }
            }
            if (GUILayout.Button("Copy design", GUILayout.Width(100)))
            {
                _pending.Add(() =>
                {
                    var copy = bp.Clone();
                    copy.Name = bp.Name + " Mk" + (designs.Count + 1);
                    designs.Add(copy);
                    _selected = designs.Count - 1;
                });
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(50));
            bp.Name = GUILayout.TextField(bp.Name, 40);
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(330));
            if (bp.Stages.Count < RocketBlueprint.MaxStages && GUILayout.Button("+ Add upper stage on top"))
            {
                _pending.Add(() => bp.Stages.Add(new StageBlueprint("pip-v", 1, 5)));
            }
            for (int i = bp.Stages.Count - 1; i >= 0; i--) DrawStage(bp, i);
            if (bp.Stages.Count < RocketBlueprint.MaxStages && GUILayout.Button("+ Add booster stage underneath"))
            {
                _pending.Add(() => bp.Stages.Insert(0, new StageBlueprint("corvid", 3, 100)));
            }
            GUILayout.EndScrollView();

            if (Event.current.type == EventType.Layout) Recalculate(bp);
            DrawPerformance(bp);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Use for site estimates")) _game.ActiveBlueprint = bp;
            if (GUILayout.Button("Plan a launch with it"))
            {
                _pending.Add(() =>
                {
                    _game.ActiveBlueprint = bp;
                    var launch = GetComponent<LaunchWindow>();
                    if (launch != null)
                    {
                        launch.SelectRocket(bp);
                        launch.Visible = true;
                    }
                });
            }
            if (GUILayout.Button("Close", GUILayout.Width(70))) Visible = false;
            GUILayout.EndHorizontal();

            GUI.DragWindow();

            // Structural changes are applied after drawing so IMGUI's layout stays consistent this pass.
            if (_pending.Count > 0)
            {
                foreach (var action in _pending) action();
                _pending.Clear();
                _cacheKey = null;
            }
        }

        private void DrawStage(RocketBlueprint bp, int index)
        {
            var stage = bp.Stages[index];
            var engine = stage.Engine;

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Stage {index + 1}" + (index == 0 ? "  (lifts off)" : ""), HudStyles.Title);
            GUILayout.FlexibleSpace();
            if (bp.Stages.Count > 1 && GUILayout.Button("Remove", GUILayout.Width(70)))
            {
                _pending.Add(() => bp.Stages.RemoveAt(index));
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Engine", GUILayout.Width(70));
            if (GUILayout.Button("<", GUILayout.Width(26))) _pending.Add(() => stage.EngineId = CycleEngine(stage.EngineId, -1));
            GUILayout.Label(engine.Name + (engine.IsVacuumOnly ? " (vacuum)" : ""), HudStyles.Label, GUILayout.Width(150));
            if (GUILayout.Button(">", GUILayout.Width(26))) _pending.Add(() => stage.EngineId = CycleEngine(stage.EngineId, +1));
            GUILayout.Label(engine.Propellant.ToString(), HudStyles.Small);
            GUILayout.EndHorizontal();
            GUILayout.Label(engine.Description + "  " + EngineStats(engine), HudStyles.Small);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Engines", GUILayout.Width(70));
            if (GUILayout.Button("-", GUILayout.Width(26))) stage.EngineCount--;
            GUILayout.Label(stage.EngineCount.ToString(), HudStyles.Label, GUILayout.Width(30));
            if (GUILayout.Button("+", GUILayout.Width(26))) stage.EngineCount++;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Propellant", GUILayout.Width(70));
            float min = Mathf.Log10((float)StageBlueprint.MinPropellantTonnes);
            float max = Mathf.Log10((float)StageBlueprint.MaxPropellantTonnes);
            float current = Mathf.Log10((float)stage.PropellantTonnes);
            float next = GUILayout.HorizontalSlider(current, min, max, GUILayout.Width(260));
            if (!Mathf.Approximately(next, current))
            {
                double tonnes = System.Math.Pow(10, next);
                stage.PropellantTonnes = tonnes < 20 ? System.Math.Round(tonnes, 1) : System.Math.Round(tonnes);
            }
            GUILayout.Label($"{stage.PropellantTonnes:N1} t", HudStyles.Label);
            GUILayout.EndHorizontal();

            GUILayout.Label($"Dry {HudStyles.Tonnes(stage.DryMassKg)}  ·  Full {HudStyles.Tonnes(stage.DryMassKg + stage.PropellantKg)}  ·  " +
                            $"Cost {HudStyles.Money(stage.CostMillions)}", HudStyles.Small);
            GUILayout.EndVertical();
        }

        private static string EngineStats(EngineModel e) =>
            e.IsVacuumOnly
                ? $"{e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspVacuumS:N0} s, {e.MassKg:N0} kg, {HudStyles.Money(e.CostMillions)}"
                : $"{e.ThrustSeaLevelN / 1000:N0}/{e.ThrustVacuumN / 1000:N0} kN, Isp {e.IspSeaLevelS:N0}/{e.IspVacuumS:N0} s, {e.MassKg:N0} kg, {HudStyles.Money(e.CostMillions)}";

        private static string CycleEngine(string id, int direction)
        {
            var all = EngineCatalog.All;
            int i = 0;
            for (int k = 0; k < all.Count; k++) if (all[k].Id == id) i = k;
            i = (i + direction + all.Count) % all.Count;
            return all[i].Id;
        }

        private void Recalculate(RocketBlueprint bp)
        {
            _referenceSite = _game.SelectedSite ?? LaunchSiteCatalog.All[0];
            string key = PrototypeHud.Signature(bp) + "|" + _referenceSite.Id;
            if (key == _cacheKey) return;
            _cacheKey = key;

            _errors = bp.ValidationErrors().ToArray();
            if (_errors.Length > 0)
            {
                _report = null;
                return;
            }

            var rocket = bp.ToDesign();
            _report = RocketPerformance.Analyze(rocket, 0);
            double lat = _referenceSite.Position.LatitudeDeg;
            var leo = LaunchBudget.ToCircularOrbit(lat, LeoAltitudeM, _referenceSite.MinimumInclinationDeg);
            _leoPayloadKg = PayloadCalculator.MaxPayloadKg(rocket, leo.DeltaVMps);
            var sso = LaunchBudget.ToCircularOrbit(lat, SsoAltitudeM, LaunchTarget.SunSynchronousInclinationDeg(SsoAltitudeM));
            _ssoReachable = sso.Reachable;
            _ssoPayloadKg = sso.Reachable ? PayloadCalculator.MaxPayloadKg(rocket, sso.DeltaVMps) : 0;
        }

        private void DrawPerformance(RocketBlueprint bp)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("Performance", HudStyles.Title);
            if (_report == null)
            {
                foreach (var e in _errors) GUILayout.Label(e, HudStyles.Warning);
                GUILayout.EndVertical();
                return;
            }

            for (int i = _report.Stages.Count - 1; i >= 0; i--)
            {
                var s = _report.Stages[i];
                GUILayout.Label($"Stage {i + 1}:  Δv {s.DeltaVMps:N0} m/s  ·  TWR {s.IgnitionTwr:F2}  ·  burns {HudStyles.Duration(s.BurnTimeS)}",
                    HudStyles.Label);
            }
            GUILayout.Label($"Total Δv without payload: {_report.TotalDeltaVMps:N0} m/s  ·  Liftoff mass {HudStyles.Tonnes(_report.Stages[0].IgnitionMassKg)}",
                HudStyles.Label);
            GUILayout.Label(_report.LiftoffTwr >= PayloadCalculator.MinimumLiftoffTwr
                    ? $"Liftoff thrust-to-weight {_report.LiftoffTwr:F2}"
                    : $"Liftoff thrust-to-weight {_report.LiftoffTwr:F2}: too low, needs {PayloadCalculator.MinimumLiftoffTwr:F2}",
                _report.LiftoffTwr >= PayloadCalculator.MinimumLiftoffTwr ? HudStyles.Label : HudStyles.Warning);
            GUILayout.Label($"Cost per launch: {HudStyles.Money(bp.CostMillions)}", HudStyles.Label);
            GUILayout.Label($"From {_referenceSite.Name}:  {LeoAltitudeM / 1000:N0} km low orbit {HudStyles.Tonnes(_leoPayloadKg)}  ·  " +
                            (_ssoReachable ? $"sun-synchronous {HudStyles.Tonnes(_ssoPayloadKg)}" : "sun-synchronous not reachable"),
                _leoPayloadKg > 0 ? HudStyles.Good : HudStyles.Warning);
            GUILayout.EndVertical();
        }
    }
}
