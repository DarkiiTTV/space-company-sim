using System;
using System.Collections.Generic;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Launch planner: pick a rocket, a target orbit and a payload from the selected site,
    /// see if it can make it, then pay and launch.
    /// </summary>
    [RequireComponent(typeof(SpaceCompanyGame))]
    public sealed class LaunchWindow : MonoBehaviour
    {
        private const int WindowId = 41002;
        private const double MinAltitudeKm = 200;
        private const double MaxAltitudeKm = 2_000;

        private SpaceCompanyGame _game;
        private Rect _rect;
        private bool _rectInitialised;
        private readonly List<Action> _pending = new List<Action>();

        private int _rocketIndex;
        private double _altitudeKm = 400;
        private double _inclinationDeg;
        private double _payloadTonnes = 1;
        private string _payloadName = "Pathfinder Sat 1";
        private int _payloadCounter = 1;
        private LaunchSite _lastSite;

        private string _cacheKey;
        private LaunchPlan _plan;
        private double _maxPayloadKg;
        private string _status;

        public bool Visible { get; set; }

        private void Awake() => _game = GetComponent<SpaceCompanyGame>();

        public void SelectRocket(RocketBlueprint blueprint)
        {
            int i = _game.Blueprints.IndexOf(blueprint);
            if (i >= 0) _rocketIndex = i;
            _cacheKey = null;
        }

        private void OnGUI()
        {
            if (!Visible || _game == null) return;
            if (!_rectInitialised)
            {
                _rect = new Rect(Screen.width - 330 - 440, 64, 430, 560);
                _rectInitialised = true;
            }
            _rect = GUILayout.Window(WindowId, _rect, Draw, "Launch planner");
            HudRegistry.Register(_rect);
        }

        private void Draw(int id)
        {
            var site = _game.SelectedSite;
            if (site == null)
            {
                GUILayout.Label("Pick a launch site first: use the list on the left or click an orange dot.", HudStyles.Label);
                if (GUILayout.Button("Close")) Visible = false;
                GUI.DragWindow();
                return;
            }

            if (site != _lastSite)
            {
                _lastSite = site;
                _inclinationDeg = site.MinimumInclinationDeg;
                _cacheKey = null;
            }

            var designs = _game.Blueprints;
            _rocketIndex = Mathf.Clamp(_rocketIndex, 0, designs.Count - 1);
            var bp = designs[_rocketIndex];

            GUILayout.Label($"From {site.Name}, {site.Country}", HudStyles.Title);
            GUILayout.Label($"Lowest direct inclination here: {site.MinimumInclinationDeg:F1}°", HudStyles.Small);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Rocket", GUILayout.Width(80));
            if (GUILayout.Button("<", GUILayout.Width(26))) _pending.Add(() => _rocketIndex = (_rocketIndex - 1 + designs.Count) % designs.Count);
            GUILayout.Label(bp.Name, HudStyles.Label, GUILayout.Width(160));
            if (GUILayout.Button(">", GUILayout.Width(26))) _pending.Add(() => _rocketIndex = (_rocketIndex + 1) % designs.Count);
            GUILayout.Label(HudStyles.Money(bp.CostMillions), HudStyles.Small);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("Target orbit", HudStyles.Title);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Lowest")) _pending.Add(() => _inclinationDeg = site.MinimumInclinationDeg);
            if (GUILayout.Button("51.6°")) _pending.Add(() => _inclinationDeg = 51.6);
            if (GUILayout.Button("Polar")) _pending.Add(() => _inclinationDeg = 90);
            if (GUILayout.Button("Sun-sync"))
            {
                _pending.Add(() =>
                {
                    if (_altitudeKm < 500) _altitudeKm = 600;
                    _inclinationDeg = LaunchTarget.SunSynchronousInclinationDeg(_altitudeKm * 1000);
                });
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Altitude", GUILayout.Width(80));
            _altitudeKm = System.Math.Round(GUILayout.HorizontalSlider((float)_altitudeKm, (float)MinAltitudeKm, (float)MaxAltitudeKm, GUILayout.Width(220)) / 10) * 10;
            GUILayout.Label($"{_altitudeKm:N0} km", HudStyles.Label);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Inclination", GUILayout.Width(80));
            float minInc = (float)System.Math.Ceiling(site.MinimumInclinationDeg * 10) / 10f;
            _inclinationDeg = System.Math.Max(site.MinimumInclinationDeg,
                System.Math.Round(GUILayout.HorizontalSlider((float)_inclinationDeg, minInc, 180f, GUILayout.Width(220)), 1));
            GUILayout.Label($"{_inclinationDeg:F1}°", HudStyles.Label);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("Payload", HudStyles.Title);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(80));
            _payloadName = GUILayout.TextField(_payloadName, 40);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Mass", GUILayout.Width(80));
            float maxSlider = (float)System.Math.Max(0.1, _maxPayloadKg / 1000 * 1.25);
            _payloadTonnes = System.Math.Round(GUILayout.HorizontalSlider((float)_payloadTonnes, 0.01f, maxSlider, GUILayout.Width(220)), 2);
            GUILayout.Label($"{_payloadTonnes:N2} t", HudStyles.Label);
            GUILayout.EndHorizontal();
            GUILayout.Label($"Max for this rocket and orbit: {HudStyles.Tonnes(_maxPayloadKg)}", HudStyles.Small);

            if (Event.current.type == EventType.Layout) Recalculate(site, bp);
            DrawSummary(bp);

            GUILayout.BeginHorizontal();
            bool canLaunch = _plan != null && _plan.CanReachOrbit && _game.Company.CanAfford(bp.CostMillions)
                             && bp.IsValid && !string.IsNullOrWhiteSpace(_payloadName);
            GUI.enabled = canLaunch;
            if (GUILayout.Button("Launch", GUILayout.Height(30)))
            {
                var plan = _plan;
                string name = _payloadName.Trim();
                _pending.Add(() =>
                {
                    _game.Launch(plan, bp, name);
                    _payloadCounter++;
                    _payloadName = $"{bp.Name} Sat {_payloadCounter}";
                    _status = $"{name} is on its way: watch the climb on the globe.";
                });
            }
            GUI.enabled = true;
            if (GUILayout.Button("Close", GUILayout.Width(70), GUILayout.Height(30))) Visible = false;
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status, HudStyles.Good);

            GUI.DragWindow();

            if (_pending.Count > 0)
            {
                foreach (var action in _pending) action();
                _pending.Clear();
                _cacheKey = null;
            }
        }

        private void Recalculate(LaunchSite site, RocketBlueprint bp)
        {
            // Re-plan at most a few times a second; the launch time moves with the clock.
            string key = $"{site.Id}|{PrototypeHud.Signature(bp)}|{_altitudeKm}|{_inclinationDeg}|{_payloadTonnes}|{(int)(Time.unscaledTime * 4)}";
            if (key == _cacheKey) return;
            _cacheKey = key;

            if (!bp.IsValid)
            {
                _plan = null;
                _maxPayloadKg = 0;
                return;
            }

            var target = new LaunchTarget("Target", _altitudeKm * 1000, _inclinationDeg);
            _plan = _game.PlanLaunch(site, bp, _payloadTonnes * 1000, target);
            _maxPayloadKg = _plan.Ascent.Reachable ? PayloadCalculator.MaxPayloadKg(_plan.Rocket, _plan.Ascent.DeltaVMps) : 0;
        }

        private void DrawSummary(RocketBlueprint bp)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            if (!bp.IsValid)
            {
                foreach (var e in bp.ValidationErrors()) GUILayout.Label(e, HudStyles.Warning);
                GUILayout.Label("Fix the design in the Hangar.", HudStyles.Small);
            }
            else if (_plan != null)
            {
                if (_plan.Ascent.Reachable)
                {
                    GUILayout.Label($"Needs Δv {_plan.Ascent.DeltaVMps:N0} m/s (with ascent losses)  ·  Rocket has {_plan.Performance.TotalDeltaVMps:N0} m/s",
                        HudStyles.Label);
                    GUILayout.Label($"Launch heading {_plan.Ascent.LaunchAzimuthDeg:F0}°  ·  Climb to orbit {HudStyles.Duration(_plan.AscentDurationS)}  ·  " +
                                    $"Orbit period {HudStyles.Duration(_plan.Orbit.PeriodSeconds)}", HudStyles.Small);
                }
                GUILayout.Label($"Cost {HudStyles.Money(bp.CostMillions)}  ·  Funds after launch {HudStyles.Money(_game.Company.FundsMillions - bp.CostMillions)}",
                    _game.Company.CanAfford(bp.CostMillions) ? HudStyles.Label : HudStyles.Warning);
                if (_plan.CanReachOrbit)
                {
                    GUILayout.Label($"Ready: {_plan.DeltaVMarginMps:N0} m/s to spare.", HudStyles.Good);
                }
                else
                {
                    GUILayout.Label(_plan.Problem, HudStyles.Warning);
                }
            }
            GUILayout.EndVertical();
        }
    }
}
