using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Launch planner: pick a rocket, a target orbit and a payload from the selected site,
    /// see whether it can make it, then pay and launch. A won launch contract can be picked as the payload:
    /// the client's satellite, orbit and mass are then fixed by the contract.
    /// </summary>
    public sealed class LaunchPanel : HudPart
    {
        private const float MinAltitudeKm = 200;
        /// <summary>Medium orbits reach up to here; geostationary slots are not offered yet.</summary>
        private const float MaxAltitudeKm = 20_000;
        private const int MaxBatch = 60;

        private readonly Label _subtitle;
        private readonly VisualElement _noSite;
        private readonly VisualElement _form;
        private readonly DropdownField _rocket;
        private readonly Label _rocketCost, _rocketHint;
        private readonly DropdownField _payloadKind;
        private readonly Slider _altitude, _inclination, _mass, _countSlider;
        private readonly Label _altitudeValue, _inclinationValue, _massValue, _maxPayload, _countValue, _countHint, _orbitHint, _coverage;
        private readonly VisualElement _countRow;
        private readonly TextField _payloadName;
        private readonly Label _deltaV, _heading, _climb, _period, _satellite, _cost, _odds, _verdict;
        private readonly Button _launch;
        private readonly VisualElement _presets, _altitudePresets;
        private readonly Label _contractNote;
        private readonly Label _orbitSection, _crewNote;
        private readonly VisualElement _altitudeRow, _inclinationRow;
        private readonly Toggle _crewTestToggle;

        private const string TestMassLabel = "Test mass";

        private RocketBlueprint _selected;
        private SatelliteDesign _design;
        private Button _buildMore;
        private bool _payloadChosen;
        private string _coverageKey;
        private float _altitudeKm = 400;
        private float _inclinationDeg;
        private float _payloadTonnes = 1;
        private int _count = 1;
        private int _payloadCounter = 1;
        private string _autoName = "";
        private LaunchSite _lastSite;
        private string _rocketChoicesKey;
        private string _kindChoicesKey;
        private ClientContract _contract;
        private readonly List<ClientContract> _contractChoices = new List<ClientContract>();
        /// <summary>A crewed flight (or a test flight of its capsule) instead of a satellite.</summary>
        private CrewMission? _crew;
        private bool _crewTest;
        /// <summary>One of the company's servicers, built and waiting for a rocket.</summary>
        private Servicer _servicer;

        private string _planKey;
        private LaunchPlan _plan;
        private double _maxPayloadKg;

        public LaunchPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "launch"))
        {
            Ui.Header(Root, "Launch", () => Visible = false, Core.Graphics.UiIcon.Launch);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);

            _noSite = Ui.Element("no-site");
            _noSite.Add(Ui.Label("Pick a launch site first: open the list, or click an orange dot on the globe.", "muted"));
            var pick = Ui.Row("actions");
            pick.Add(Ui.Button("Show launch sites", () => Hud.Sites.Visible = true, "btn--primary"));
            _noSite.Add(pick);
            Root.Add(_noSite);

            _form = Ui.Element("launch-form");
            Root.Add(_form);

            var rocketRow = Ui.Field(_form, "Rocket");
            _rocket = Ui.Dropdown(new List<string> { "-" }, 0, e =>
            {
                var match = Game.LaunchVehicles.FirstOrDefault(b => b.Name == e.newValue);
                if (match != null) _selected = match;
            });
            rocketRow.Add(_rocket);
            _rocketCost = Ui.Label("", "value-label");
            rocketRow.Add(_rocketCost);
            _rocketHint = Ui.Label("", "muted", "hint");
            _form.Add(_rocketHint);

            _orbitSection = Ui.Label("TARGET ORBIT", "section");
            _form.Add(_orbitSection);
            var presets = Ui.Row("presets");
            _presets = presets;
            presets.Add(Ui.Button("Lowest", () => _inclinationDeg = MinInclination, "btn--small"));
            presets.Add(Ui.Button("51.6\u00b0", () => _inclinationDeg = 51.6f, "btn--small"));
            presets.Add(Ui.Button("Polar", () => _inclinationDeg = 90f, "btn--small"));
            presets.Add(Ui.Button("Sun-synchronous", () =>
            {
                if (_altitudeKm < 500) _altitudeKm = 600;
                _inclinationDeg = (float)LaunchTarget.SunSynchronousInclinationDeg(_altitudeKm * 1000);
            }, "btn--small"));
            _form.Add(presets);

            var altitudeRow = Ui.Field(_form, "Altitude");
            _altitudeRow = altitudeRow;
            // A log scale: low orbits get most of the track, and medium orbits still fit.
            _altitude = Ui.Slider(Mathf.Log10(MinAltitudeKm), Mathf.Log10(MaxAltitudeKm), Mathf.Log10(_altitudeKm),
                e => _altitudeKm = NiceAltitude(Mathf.Pow(10, e.newValue)));
            altitudeRow.Add(_altitude);
            _altitudeValue = Ui.Label("", "value-label");
            altitudeRow.Add(_altitudeValue);

            var altitudePresets = Ui.Row("presets");
            _altitudePresets = altitudePresets;
            altitudePresets.Add(Ui.Button("400 km", () => _altitudeKm = 400, "btn--small"));
            altitudePresets.Add(Ui.Button("550 km", () => _altitudeKm = 550, "btn--small"));
            altitudePresets.Add(Ui.Button("1,200 km", () => _altitudeKm = 1_200, "btn--small"));
            altitudePresets.Add(Ui.Button("Medium 8,000 km", () => _altitudeKm = 8_000, "btn--small"));
            _form.Add(altitudePresets);
            _orbitHint = Ui.Label("", "muted", "hint");
            _form.Add(_orbitHint);
            _coverage = Ui.Label("", "hint", "launch-coverage");
            _form.Add(_coverage);

            var inclinationRow = Ui.Field(_form, "Inclination");
            _inclinationRow = inclinationRow;
            _inclination = Ui.Slider(0, 180, 0, e => _inclinationDeg = Mathf.Round(e.newValue * 10) / 10);
            inclinationRow.Add(_inclination);
            _inclinationValue = Ui.Label("", "value-label");
            inclinationRow.Add(_inclinationValue);

            _form.Add(Ui.Label("PAYLOAD", "section"));
            var kindRow = Ui.Field(_form, "Type");
            _payloadKind = Ui.Dropdown(new List<string> { TestMassLabel }, 0, e =>
            {
                if (e.newValue == TestMassLabel)
                {
                    _design = null;
                    _payloadChosen = true;
                    SelectContract(null);
                    SelectCrew(null);
                    SelectServicer(null);
                }
                foreach (var servicer in ReadyServicers)
                {
                    if (ServicerLabel(servicer) == e.newValue) SelectServicer(servicer);
                }
                foreach (var info in CrewMissions.All)
                {
                    if (CrewLabel(info) == e.newValue) SelectCrew(info.Mission);
                }
                foreach (var design in Game.Company.SatelliteDesigns)
                {
                    if (DesignLabel(design) == e.newValue) SelectDesign(design);
                }
                foreach (var contract in _contractChoices)
                {
                    if (ContractLabel(contract) == e.newValue) SelectContract(contract);
                }
            });
            kindRow.Add(_payloadKind);
            _contractNote = Ui.Label("", "muted", "hint");
            _form.Add(_contractNote);
            _crewNote = Ui.Label("", "hint", "crew-note");
            _form.Add(_crewNote);
            _crewTestToggle = Ui.Toggle("Test flight: ballast instead of passengers (counts toward human-rating the rocket)", false, e =>
            {
                _crewTest = e.newValue;
                _planKey = null;
            });
            _form.Add(_crewTestToggle);

            var nameRow = Ui.Field(_form, "Name");
            _payloadName = Ui.TextField(40);
            nameRow.Add(_payloadName);

            _countRow = Ui.Field(_form, "How many");
            _countSlider = Ui.Slider(1, MaxBatch, _count, e => _count = Mathf.Clamp(Mathf.RoundToInt(e.newValue), 1, MaxBatch));
            _countRow.Add(_countSlider);
            _countValue = Ui.Label("", "value-label");
            _countRow.Add(_countValue);
            _countHint = Ui.Label("", "muted", "hint");
            _form.Add(_countHint);

            var massRow = Ui.Field(_form, "Mass each");
            _mass = Ui.Slider(0.01f, 10f, _payloadTonnes, e => _payloadTonnes = Mathf.Round(e.newValue * 100) / 100);
            massRow.Add(_mass);
            _massValue = Ui.Label("", "value-label");
            massRow.Add(_massValue);
            _maxPayload = Ui.Label("", "muted", "hint");
            _form.Add(_maxPayload);

            var summary = Ui.Element("stage-card", "summary");
            _deltaV = Ui.Stat(summary, "\u0394v needed / rocket has");
            _heading = Ui.Stat(summary, "Launch heading");
            _climb = Ui.Stat(summary, "Climb to orbit");
            _period = Ui.Stat(summary, "Orbit period");
            _satellite = Ui.Stat(summary, "Payload / income");
            _cost = Ui.Stat(summary, "Cost now / cash after");
            _odds = Ui.Stat(summary, "Chance of reaching orbit");
            _verdict = Ui.Label("", "verdict");
            summary.Add(_verdict);
            _form.Add(summary);

            var actions = Ui.Row("actions");
            _buildMore = Ui.Button("Build or buy satellites", () =>
            {
                if (_design == null) return;
                Hud.SatelliteDesigner.ShowBuild(_design, Mathf.Max(1, _count - Game.Company.StoredCount(_design)));
                Hud.ShowSatelliteDesigner(true);
            }, "btn--small");
            actions.Add(_buildMore);
            actions.Add(Ui.Element("spacer"));
            _launch = Ui.Button("Launch", DoLaunch, "btn--primary", "btn--launch");
            actions.Add(_launch);
            _form.Add(actions);

            Visible = false;
        }

        /// <summary>Rounds a slider altitude to steps that read well: 10 km low down, 100 km in medium orbits.</summary>
        private static float NiceAltitude(float km)
        {
            float step = km < 1_000 ? 10 : km < 5_000 ? 50 : 100;
            return Mathf.Clamp(Mathf.Round(km / step) * step, MinAltitudeKm, MaxAltitudeKm);
        }

        /// <summary>Several satellites can share a flight; test masses and clients' satellites fly alone.</summary>
        private bool BatchAllowed => _contract == null && _design != null;

        private int CountNow => BatchAllowed ? _count : 1;

        private float MinInclination => _lastSite == null ? 0 : Mathf.Ceil((float)_lastSite.MinimumInclinationDeg * 10) / 10;

        /// <summary>Flies satellites of one of the company's designs.</summary>
        public void SelectDesign(SatelliteDesign design)
        {
            _payloadChosen = true;
            if (_contract != null) SelectContract(null);
            _crew = null;
            _servicer = null;
            _design = design;
            _planKey = null;
        }

        private string DesignLabel(SatelliteDesign design) =>
            $"{design.Name} ({(design.Kind == PayloadKind.Communications ? "communications" : "imaging")}, {Game.Company.StoredCount(design)} ready)";

        public void SelectRocket(RocketBlueprint blueprint)
        {
            _selected = blueprint;
            _planKey = null;
        }

        /// <summary>Plans the launch for a contract the player won: its payload, orbit and mass.</summary>
        public void SelectContract(ClientContract contract)
        {
            if (contract != null && (!contract.WonByPlayer || contract.Status != ContractStatus.Awarded || contract.Type != ContractType.Launch)) contract = null;
            if (contract == _contract) return;
            if (contract == null && _contract != null) _payloadName.SetValueWithoutNotify(_autoName);
            _contract = contract;
            _planKey = null;
            if (contract == null) return;
            _crew = null;
            _servicer = null;
            _altitudeKm = (float)contract.AltitudeKm;
            _inclinationDeg = (float)contract.InclinationDeg;
            _payloadTonnes = (float)(contract.PayloadKg / 1000.0);
            _payloadName.SetValueWithoutNotify(contract.PayloadName);
        }

        private static string ContractLabel(ClientContract contract) => $"Contract: {contract.PayloadName} for {contract.ClientName}";

        /// <summary>Plans a crewed flight: the capsule's mass and the mission's orbit (or hop) are fixed. Null goes back to a test mass.</summary>
        public void SelectCrew(CrewMission? mission)
        {
            if (mission == _crew) return;
            _planKey = null;
            if (mission == null)
            {
                if (_crew != null) _payloadName.SetValueWithoutNotify(_autoName);
                _crew = null;
                return;
            }
            if (_contract != null) SelectContract(null);
            _design = null;
            _servicer = null;
            _payloadChosen = true;
            _crew = mission;
            _crewTest = Game.Market != null && Game.Market.CrewFlightProblem(mission.Value, CurrentRocket(), test: false) != null &&
                        Game.Market.CrewFlightProblem(mission.Value, CurrentRocket(), test: true) == null &&
                        Game.Market.HumanRatingProblem(CurrentRocket()) != null;
            _crewTestToggle.SetValueWithoutNotify(_crewTest);
        }

        private static string CrewLabel(CrewMissionInfo info) => $"Crew: {info.Name} ({info.Seats} seats)";

        /// <summary>
        /// Launches one of the company's servicers. A low-orbit one goes to the plane of <paramref name="job"/> if given (it can
        /// only work near the plane it is launched into); a geostationary one goes to geostationary orbit. Null goes back to a test mass.
        /// </summary>
        public void SelectServicer(Servicer servicer, ServiceJob job = null)
        {
            if (servicer == null)
            {
                if (_servicer != null) _payloadName.SetValueWithoutNotify(_autoName);
                _servicer = null;
                _planKey = null;
                return;
            }
            if (_contract != null) SelectContract(null);
            _crew = null;
            _design = null;
            _payloadChosen = true;
            _servicer = servicer;
            _planKey = null;
            if (servicer.Info.Geostationary)
            {
                _altitudeKm = (float)Core.Network.Coverage.GeostationaryAltitudeKm;
                _inclinationDeg = MinInclination;
            }
            else if (job != null && !job.Geostationary)
            {
                _altitudeKm = (float)job.AltitudeKm;
                _inclinationDeg = (float)job.InclinationDeg;
            }
            else if (_altitudeKm > Core.Network.Coverage.LowOrbitMaxKm)
            {
                _altitudeKm = (float)servicer.Info.DefaultAltitudeKm;
            }
        }

        private IEnumerable<Servicer> ReadyServicers =>
            Game.Market?.PlayerServicers.Where(s => s.Status == ServicerStatus.Ready) ?? Enumerable.Empty<Servicer>();

        private static string ServicerLabel(Servicer servicer) => $"Servicer: {servicer.Name} ({servicer.Info.Name.ToLowerInvariant()})";

        /// <summary>For a servicer: the open jobs it could work on from the chosen plane, and where the others are.</summary>
        private string ServicerNote()
        {
            var market = Game.Market;
            if (_servicer == null || market == null) return "";
            var jobs = market.OpenServiceJobs.Where(j => j.NeededType == _servicer.Type).ToList();
            if (_servicer.Info.Geostationary)
            {
                return $"Already paid for. In geostationary orbit it can serve any client on the belt: {jobs.Count} open " +
                       $"job{(jobs.Count == 1 ? "" : "s")} for it now (see Servicing).";
            }
            int here = jobs.Count(j => System.Math.Abs(j.InclinationDeg - _inclinationDeg) <= ContractMarket.PlaneToleranceDeg);
            var planes = jobs.GroupBy(j => System.Math.Round(j.InclinationDeg, 1)).OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key:0.#}\u00b0 ({g.Count()})").ToList();
            string where = planes.Count == 0 ? "No open jobs for it yet; most work is in sun-synchronous orbits near 98\u00b0."
                : $"Open jobs for it by plane: {string.Join(", ", planes)}.";
            return $"Already paid for. It can only work within {ContractMarket.PlaneToleranceDeg:0}\u00b0 of the plane it is launched into: " +
                   $"{here} open job{(here == 1 ? "" : "s")} in this one. {where}";
        }

        private CrewMissionInfo CrewInfo => _crew.HasValue ? CrewMissions.Get(_crew.Value) : null;

        private string CrewPayloadName(CrewMissionInfo info)
        {
            if (_crewTest) return $"{info.Name} test flight";
            int aboard = Game.Market?.PassengersForNextFlight(info.Mission) ?? 0;
            return $"{info.Name}, {aboard} aboard";
        }

        private PayloadKind PayloadKindNow => _contract != null ? PayloadKind.Customer : _design?.Kind ?? PayloadKind.TestMass;

        /// <summary>The rocket picked in the list, or the site estimate rocket if that one can't fly.</summary>
        private RocketBlueprint CurrentRocket()
        {
            var vehicles = Game.LaunchVehicles;
            if (_selected == null || !vehicles.Contains(_selected)) _selected = Game.ActiveBlueprint;
            return _selected;
        }

        /// <summary>Until the player picks, offer the first satellite design the company can build, communications first.</summary>
        private void DefaultPayload()
        {
            var company = Game.Company;
            if (_design != null && !company.SatelliteDesigns.Contains(_design)) _design = null;
            if (_payloadChosen || _design != null) return;
            _design = company.SatelliteDesigns.OrderBy(d => d.Kind == PayloadKind.Communications ? 0 : 1)
                .FirstOrDefault(d => company.DesignProblem(d, d.MassKg) == null);
        }

        private string AutoName()
        {
            if (_design != null) return $"{_design.Name} {_payloadCounter}";
            return $"{Game.Company.Name.Split(' ')[0]} Test Mass {_payloadCounter}";
        }

        public override void Refresh()
        {
            if (!Visible) return;

            var site = Game.SelectedSite;
            Ui.Show(_noSite, site == null);
            Ui.Show(_form, site != null);
            if (site == null)
            {
                Ui.SetText(_subtitle, "No launch site selected.");
                return;
            }

            if (site != _lastSite)
            {
                _lastSite = site;
                _inclinationDeg = MinInclination;
                _inclination.lowValue = MinInclination;
                _planKey = null;
            }
            Ui.SetText(_subtitle, $"From {site.Name}, {site.Country}. Lowest direct inclination here {site.MinimumInclinationDeg:F1}\u00b0.");

            var bp = CurrentRocket();
            if (bp == null) return;
            RefreshRocketChoices(bp);
            Ui.SetText(_rocketCost, Format.Money(Game.Company.FlightCostMillions(bp)));
            string hint = bp.IsHired ? $"A launch bought from {bp.Provider}." : "";
            if (!bp.IsHired && bp.RecoverFirstStage)
            {
                var booster = Game.Company.NextBooster(bp);
                hint = booster != null
                    ? $"Flies booster {booster.Name} again (flight {booster.Flights + 1} of {Game.Company.BoosterLife}); it lands after staging."
                    : "Builds a new booster, which lands after staging and can fly again.";
            }
            if (!Game.Company.CanFlyOwnRockets && Game.Blueprints.Count > 0)
            {
                hint = (hint + " Your own designs can fly once you research Telemetry and range safety.").Trim();
            }
            Ui.SetText(_rocketHint, hint);
            Ui.Show(_rocketHint, hint.Length > 0);

            RefreshPayloadChoices();
            if (_contract != null)
            {
                _altitudeKm = (float)_contract.AltitudeKm;
                _inclinationDeg = (float)_contract.InclinationDeg;
                _payloadTonnes = (float)(_contract.PayloadKg / 1000.0);
            }
            var crew = CrewInfo;
            if (crew != null && (Game.Market == null || !Game.Market.CanSellCrew(crew.Mission))) SelectCrew(null);
            crew = CrewInfo;
            if (_servicer != null && _servicer.Status != ServicerStatus.Ready) SelectServicer(null);
            if (crew == null && _servicer == null) DefaultPayload();
            if (_contract == null && _design != null) _payloadTonnes = (float)(_design.MassKg / 1000.0);
            if (_servicer != null)
            {
                _payloadTonnes = (float)(_servicer.Info.MassKg / 1000.0);
                if (_servicer.Info.Geostationary) _altitudeKm = (float)Core.Network.Coverage.GeostationaryAltitudeKm;
                string servicerName = $"{_servicer.Info.Name} {_servicer.Name}";
                if (_payloadName.value != servicerName) _payloadName.SetValueWithoutNotify(servicerName);
            }
            if (crew != null)
            {
                _altitudeKm = (float)crew.AltitudeKm;
                _inclinationDeg = (float)SpaceCompanyGame.CrewTarget(site, crew).InclinationDeg;
                _payloadTonnes = (float)(crew.CapsuleKg / 1000.0);
                string crewName = CrewPayloadName(crew);
                if (_payloadName.value != crewName) _payloadName.SetValueWithoutNotify(crewName);
            }
            string kindLabel = _contract != null ? ContractLabel(_contract) : crew != null ? CrewLabel(crew) : _servicer != null ? ServicerLabel(_servicer)
                : _design != null ? DesignLabel(_design) : TestMassLabel;
            if (_payloadKind.value != kindLabel) _payloadKind.SetValueWithoutNotify(kindLabel);

            // Keep the suggested payload name in step with the payload type until the player types their own.
            string autoName = AutoName();
            if (_contract == null && crew == null && _servicer == null && _payloadName.value == _autoName && autoName != _autoName) _payloadName.SetValueWithoutNotify(autoName);
            _autoName = autoName;

            // A contract or a crewed flight fixes the orbit and the mass; otherwise the player sets them.
            bool free = _contract == null && crew == null;
            // A hop has no orbit to set.
            bool orbital = crew == null || !crew.IsSuborbital;
            Ui.Show(_orbitSection, orbital);
            Ui.Show(_altitudeRow, orbital);
            Ui.Show(_inclinationRow, orbital);
            Ui.Show(_presets, orbital);
            Ui.Show(_altitudePresets, orbital);
            RefreshCrewNote(crew);
            // A geostationary servicer's altitude is fixed; a servicer keeps its own name.
            bool altitudeFree = free && (_servicer == null || !_servicer.Info.Geostationary);
            bool nameFree = free && _servicer == null;
            if (_altitude.enabledSelf != altitudeFree)
            {
                _altitude.SetEnabled(altitudeFree);
                _altitudePresets.SetEnabled(altitudeFree);
            }
            if (_inclination.enabledSelf != free)
            {
                _inclination.SetEnabled(free);
                _presets.SetEnabled(free);
            }
            if (_payloadName.enabledSelf != nameFree) _payloadName.SetEnabled(nameFree);
            // A design or a servicer fixes each satellite's mass (change a design in the satellite designer); a test mass can be anything.
            bool freeMass = free && _design == null && _servicer == null;
            if (_mass.enabledSelf != freeMass) _mass.SetEnabled(freeMass);
            if (_contract != null)
            {
                Ui.SetText(_contractNote, $"{_contract.ClientName} pays {Format.Money(_contract.PriceMillions - _contract.AdvanceMillions)} once it's in orbit. " +
                                          $"Launch by {_contract.LaunchByUtc:d MMM yyyy}. You pay only for the rocket.");
            }
            else if (_servicer != null)
            {
                Ui.SetText(_contractNote, ServicerNote());
            }
            Ui.Show(_contractNote, _contract != null || _servicer != null);

            if (free) _inclinationDeg = Mathf.Clamp(_inclinationDeg, MinInclination, 180);
            _altitude.SetValueWithoutNotify(Mathf.Log10(Mathf.Clamp(_altitudeKm, MinAltitudeKm, MaxAltitudeKm)));
            _inclination.SetValueWithoutNotify(_inclinationDeg);
            Ui.SetText(_altitudeValue, $"{_altitudeKm:N0} km");
            Ui.SetText(_inclinationValue, $"{_inclinationDeg:F1}\u00b0");
            RefreshOrbitHint();
            RefreshCoverage();

            bool batch = BatchAllowed;
            Ui.Show(_countRow, batch);
            Ui.Show(_countHint, batch);
            if (batch)
            {
                // Only satellites already built can fly.
                int ready = Game.Company.StoredCount(_design);
                float top = Mathf.Clamp(ready, 2, MaxBatch);
                if (!Mathf.Approximately(_countSlider.highValue, top)) _countSlider.highValue = top;
                if (_count > Mathf.Max(1, ready)) _count = Mathf.Max(1, ready);
            }
            Ui.Show(_buildMore, batch);
            int count = CountNow;
            _countSlider.SetValueWithoutNotify(_count);
            Ui.SetText(_countValue, count.ToString());

            Recalculate(site, bp);

            // The mass slider is for each satellite; together they must fit on the rocket.
            float massMax = Mathf.Max(0.01f, (float)(_maxPayloadKg / 1000 * 1.25 / count));
            // A contract or a design fixes the mass: the slider just shows it, even if it's more than the rocket can lift.
            if (_contract == null && _design == null && _servicer == null) _payloadTonnes = Mathf.Clamp(_payloadTonnes, 0.01f, massMax);
            else massMax = Mathf.Max(massMax, _payloadTonnes);
            if (!Mathf.Approximately(_mass.highValue, massMax)) _mass.highValue = massMax;
            _mass.SetValueWithoutNotify(_payloadTonnes);
            Ui.SetText(_massValue, count > 1 ? $"{_payloadTonnes:N2} t  ({_payloadTonnes * count:N1} t in all)" : $"{_payloadTonnes:N2} t");
            Ui.SetText(_maxPayload, crew != null && crew.IsSuborbital
                ? $"This rocket can lift up to {Format.Tonnes(_maxPayloadKg)} to {crew.AltitudeKm:N0} km and back. The capsule weighs {Format.Tonnes(crew.CapsuleKg)}."
                : $"This rocket can lift up to {Format.Tonnes(_maxPayloadKg)} to this orbit.");
            if (batch) RefreshCountHint(count);

            RefreshSummary(bp);
        }

        /// <summary>A test mass, the company's satellite designs, and one entry for each won contract waiting to fly.</summary>
        private void RefreshPayloadChoices()
        {
            if (_contract != null && (!_contract.WonByPlayer || _contract.Status != ContractStatus.Awarded)) SelectContract(null);
            _contractChoices.Clear();
            if (Game.Market != null) _contractChoices.AddRange(Game.Market.PlayerLaunchesDueNext.OrderBy(c => c.LaunchByUtc));
            var designs = Game.Company.SatelliteDesigns;
            var crew = CrewMissions.All.Where(m => Game.Market != null && Game.Market.CanSellCrew(m.Mission)).ToList();
            var servicers = ReadyServicers.ToList();
            string key = string.Join("|", _contractChoices.Select(c => c.Id)) + "#" + string.Join("|", designs.Select(DesignLabel)) +
                         "#" + string.Join("|", crew.Select(m => m.Mission)) + "#" + string.Join("|", servicers.Select(sv => sv.Id));
            if (key == _kindChoicesKey) return;
            _kindChoicesKey = key;
            _payloadKind.choices = new[] { TestMassLabel }.Concat(designs.Select(DesignLabel)).Concat(crew.Select(CrewLabel))
                .Concat(servicers.Select(ServicerLabel)).Concat(_contractChoices.Select(ContractLabel)).ToList();
        }

        private void RefreshRocketChoices(RocketBlueprint selected)
        {
            var names = Game.LaunchVehicles.Select(b => b.Name).ToList();
            string key = string.Join("|", names);
            if (key != _rocketChoicesKey)
            {
                _rocketChoicesKey = key;
                _rocket.choices = names;
            }
            if (_rocket.value != selected.Name) _rocket.SetValueWithoutNotify(selected.Name);
        }

        private void Recalculate(LaunchSite site, RocketBlueprint bp)
        {
            // Re-plan a few times a second: the orbit's orientation moves with the clock.
            string key = $"{site.Id}|{Estimates.Signature(bp)}|{_altitudeKm}|{_inclinationDeg}|{_payloadTonnes}|{CountNow}|{_crew}|{_crewTest}|{_servicer?.Id}|{(int)(Time.unscaledTime * 4)}";
            if (key == _planKey) return;
            _planKey = key;

            if (!bp.IsValid)
            {
                _plan = null;
                _maxPayloadKg = 0;
                return;
            }

            if (_contract != null && !Reaches(site, _inclinationDeg))
            {
                _plan = null;
                _maxPayloadKg = 0;
                return;
            }

            var crew = CrewInfo;
            if (crew != null)
            {
                _plan = Game.PlanCrewFlight(site, bp, crew);
                _maxPayloadKg = _plan.Ascent.Reachable ? PayloadCalculator.MaxPayloadKg(_plan.Rocket, _plan.Ascent.DeltaVMps) : 0;
                return;
            }
            var target = new LaunchTarget("Target", _altitudeKm * 1000.0, _inclinationDeg);
            _plan = Game.PlanLaunch(site, bp, _payloadTonnes * 1000.0 * CountNow, target);
            _maxPayloadKg = _plan.Ascent.Reachable ? PayloadCalculator.MaxPayloadKg(_plan.Rocket, _plan.Ascent.DeltaVMps) : 0;
        }

        /// <summary>Factory and pad checks for the company's own rocket at the selected site.</summary>
        private string OwnLaunchProblem(RocketBlueprint bp) =>
            _plan == null ? null : Game.Company.RecoveryProblem(bp) ??
                                   Game.Company.OwnLaunchProblem(_plan.Site, _plan.Rocket.WetMassKg + _plan.PayloadKg, Game.Clock.NowUtc);

        /// <summary>A site can launch straight into inclinations between its latitude and 180 minus its latitude.</summary>
        private static bool Reaches(LaunchSite site, double inclinationDeg) =>
            inclinationDeg >= site.MinimumInclinationDeg - 0.05 && inclinationDeg <= 180 - site.MinimumInclinationDeg + 0.05;

        private void RefreshSummary(RocketBlueprint bp)
        {
            var company = Game.Company;
            var kind = PayloadKindNow;
            int count = CountNow;
            double eachKg = _payloadTonnes * 1000.0;
            var crew = CrewInfo;
            // Satellites of a design were paid for when they were ordered: a launch takes them from storage.
            int ready = _design != null ? company.StoredCount(_design) : 0;
            double payloadCost = crew != null ? Game.Company.CrewOperationsMillions(crew, _crewTest)
                : _design != null || _servicer != null ? 0 : company.PayloadCostMillions(kind, eachKg * count, count);
            double total = company.FlightCostMillions(bp) + payloadCost;
            bool affordable = company.CanAfford(total);
            string payloadProblem = crew != null ? Game.Market?.CrewFlightProblem(crew.Mission, bp, _crewTest)
                : _servicer != null ? Game.Market?.ServicerLaunchProblem(_servicer, _altitudeKm)
                : _design != null ? company.DesignProblem(_design, eachKg) ?? StorageProblem(company, count)
                : company.PayloadProblem(kind, eachKg);
            double income = _design != null && kind == PayloadKind.EarthImaging ? company.DesignIncomeMillions(_design) * count : 0;
            if (crew != null)
            {
                var sales = Game.Market?.CrewSalesFor(crew.Mission);
                int aboard = _crewTest || sales == null ? 0 : Game.Market.PassengersForNextFlight(crew.Mission);
                string tickets = _crewTest ? "no tickets on a test flight" : $"{aboard} × {Format.Money(sales?.TicketMillions ?? 0)} = {Format.Money(aboard * (sales?.TicketMillions ?? 0))}";
                Ui.SetText(_satellite, $"capsule and crew {Format.Price(payloadCost)} / {tickets}");
            }
            else if (_contract != null)
            {
                Ui.SetText(_satellite, $"client's / {Format.Money(_contract.PriceMillions - _contract.AdvanceMillions)} on arrival");
            }
            else if (_servicer != null)
            {
                Ui.SetText(_satellite, $"built, already paid ({Format.Money(_servicer.ValueMillions)}) / paid per job (see Servicing)");
            }
            else
            {
                string build;
                if (_design != null)
                {
                    var stored = company.Stored.FirstOrDefault(s => s.Design == _design);
                    build = ready >= count && stored != null
                        ? $"{count} from storage, already paid ({Format.Money(stored.ValueMillions * count / stored.Count)})"
                        : $"only {ready} built";
                }
                else build = Format.Money(payloadCost);
                string earns = kind == PayloadKind.Communications ? "sells through your Network"
                    : income > 0 ? $"{Format.Money(income)} a month" : "no income";
                Ui.SetText(_satellite, $"{build} / {earns}");
            }
            Ui.SetText(_cost, $"{Format.Money(total)} / {Format.Money(Game.Company.FundsMillions - total)}");
            Ui.SetClass(_cost, "warn", !affordable);

            // A failure loses the rocket and the payload; a client's payload also costs the rest of its price and reputation.
            double odds = company.Reliability(bp);
            int flights = bp.IsHired ? -1 : company.FlightsOf(bp);
            string record = bp.IsHired ? "proven rocket" : flights == 0 ? "first flight" : flights == 1 ? "1 flight so far" : $"{flights:N0} flights so far";
            string escape = crew != null && !_crewTest && Game.Market != null
                ? $"; launch escape saves the crew {Game.Market.CrewAbortSurvival * 100:0}% of the time" : "";
            Ui.SetText(_odds, $"{odds * 100:0.0}%  ({record}{escape})");
            Ui.SetClass(_odds, "good", odds >= 0.97);
            Ui.SetClass(_odds, "warn", odds < 0.92);

            string verdict;
            bool good = false;
            if (!bp.IsValid)
            {
                verdict = string.Join(" ", bp.ValidationErrors()) + " Fix the design in the Hangar.";
                SetPlanStats(null);
            }
            else if (_contract != null && bp.IsHired)
            {
                verdict = "Launch contracts fly on your own rockets. Pick one of your designs.";
                SetPlanStats(_plan);
            }
            else if (crew != null && bp.IsHired)
            {
                verdict = "Crews and capsules fly on your own rockets. Pick one of your designs.";
                SetPlanStats(_plan);
            }
            else if (_contract != null && !Reaches(Game.SelectedSite, _inclinationDeg))
            {
                verdict = $"This contract needs {_inclinationDeg:F1}\u00b0, but {Game.SelectedSite.Name} can't launch below " +
                          $"{Game.SelectedSite.MinimumInclinationDeg:F1}\u00b0. Pick a site closer to the equator.";
                SetPlanStats(null);
            }
            else if (_plan == null)
            {
                verdict = "";
                SetPlanStats(null);
            }
            else
            {
                SetPlanStats(_plan);
                if (!_plan.CanReachOrbit) verdict = _plan.Problem;
                else if (!bp.IsHired && bp.Stages.Count > company.MaxStages)
                    verdict = $"Your company can only stack {company.MaxStages} stages until it researches Fairings and staging.";
                else if (Game.Market?.GroundingProblem(bp) is string grounded) verdict = grounded;
                else if (!bp.IsHired && OwnLaunchProblem(bp) is string padProblem) verdict = padProblem;
                else if (payloadProblem != null) verdict = payloadProblem;
                else if (!affordable) verdict = "Not enough cash for this launch. Borrow or raise money in Finances.";
                else
                {
                    verdict = $"Ready to go, with {_plan.DeltaVMarginMps:N0} m/s to spare.";
                    good = true;
                }
            }

            Ui.SetText(_verdict, verdict);
            Ui.SetClass(_verdict, "good", good);
            Ui.SetClass(_verdict, "warn", !good);

            bool canLaunch = good && !string.IsNullOrWhiteSpace(_payloadName.value);
            if (_launch.enabledSelf != canLaunch) _launch.SetEnabled(canLaunch);
        }

        /// <summary>What the chosen altitude means for a network: how wide each satellite sees, and how fast it answers.</summary>
        private void RefreshOrbitHint()
        {
            string hint = "";
            if (_contract == null && _design != null && _design.Kind == PayloadKind.Communications)
            {
                double relief = Game.Company.DesignPerformance(_design, _altitudeKm).ElevationReliefDeg;
                double reach = Coverage.FootprintDeg(_altitudeKm, NetworkProduct.Broadband, relief) * 111;
                string orbit = _altitudeKm <= Coverage.LowOrbitMaxKm ? "Low orbit: fast answers, but each satellite sees a small patch"
                    : "Medium orbit: each satellite sees far, answers a little slower";
                hint = $"{orbit}, about {reach:N0} km around it. Higher orbits cost more \u0394v. " +
                       $"Inclination sets how far north and south it reaches: up to {Mathf.Min(_inclinationDeg, 180 - _inclinationDeg):0}\u00b0 plus its reach.";
            }
            Ui.SetText(_orbitHint, hint);
            Ui.Show(_orbitHint, hint.Length > 0);
        }

        /// <summary>
        /// For a communications launch: how the coverage of each region the company sells in changes with these satellites
        /// added, so it's clear before launch whether the orbit reaches the customers.
        /// </summary>
        private void RefreshCoverage()
        {
            var market = Game.Market;
            if (_contract != null || _design == null || _design.Kind != PayloadKind.Communications || market == null)
            {
                Ui.Show(_coverage, false);
                _coverageKey = null;
                return;
            }
            var company = Game.Company;
            var now = Game.Clock.NowUtc;
            var network = market.Network;
            string key = $"{_altitudeKm}|{_inclinationDeg}|{CountNow}|{_design.Name}|{_design.Version}|{company.Satellites.Count}|{network.Version}|{now:yyyyMM}";
            if (key == _coverageKey) return;
            _coverageKey = key;

            var perf = Game.Company.DesignPerformance(_design, _altitudeKm);
            var before = company.NetworkShells(now).ToList();
            var after = new List<Shell>(before)
            {
                new Shell(_altitudeKm, _inclinationDeg, CountNow, _design.MassKg, 0, perf.CapacityFactor, perf.ElevationReliefDeg, perf.LatencyBonus),
            };
            var open = network.Player.Offers.Where(o => o.Open).Select(o => o.Region).ToList();
            string text;
            if (open.Count > 0)
            {
                var parts = new List<string>();
                foreach (var region in open)
                {
                    double was = Coverage.InRegion(before, region, NetworkProduct.Broadband).Availability;
                    double will = Coverage.InRegion(after, region, NetworkProduct.Broadband).Availability;
                    string change = will - was >= 0.005 ? $"{was * 100:0}% \u2192 {will * 100:0}%" : $"{will * 100:0}%, no change";
                    parts.Add($"{region.Name} {change}{(will < 0.5 ? " (too patchy for broadband)" : "")}");
                }
                text = "Coverage of your regions with these satellites: " + string.Join("; ", parts) + ".";
            }
            else
            {
                var best = NetworkRegions.All
                    .Select(r => (r, a: Coverage.InRegion(after, r, NetworkProduct.Broadband).Availability))
                    .Where(x => x.a >= 0.05).OrderByDescending(x => x.a).Take(4)
                    .Select(x => $"{x.r.Name} {x.a * 100:0}%").ToList();
                text = best.Count > 0
                    ? $"You sell in no region yet. With these satellites your network would cover: {string.Join(", ", best)}. Open regions in Network."
                    : "These satellites alone cover too little to sell anywhere. Launch more, or a higher orbit.";
            }
            Ui.SetText(_coverage, text);
            Ui.Show(_coverage, true);
        }

        private void RefreshCountHint(int count)
        {
            var company = Game.Company;
            if (_design == null) return;
            int ready = company.StoredCount(_design);
            int coming = company.Orders.Where(o => o.Design == _design).Sum(o => o.Remaining);
            string stock = ready == 0 ? $"No {_design.Name} satellites built yet." : $"{ready} {_design.Name} ready in storage.";
            if (coming > 0) stock += $" {coming} more being built or on the way.";
            string what = _design.Kind == PayloadKind.Communications
                ? " More satellites in a shell give better coverage and more capacity for your network."
                : " Each imaging satellite sells pictures and data on its own.";
            Ui.SetText(_countHint, stock + what);
        }

        /// <summary>Why the satellites can't fly yet: not enough of them built.</summary>
        private static string StorageProblem(Core.Business.Company company, SatelliteDesign design, int count)
        {
            int ready = company.StoredCount(design);
            if (ready >= count) return null;
            return ready == 0
                ? $"No {design.Name} satellites built yet. Build them in your factory or buy them from a maker first (Build or buy satellites)."
                : $"Only {ready} {design.Name} built. Fly {ready}, or build or buy more first.";
        }

        private string StorageProblem(Core.Business.Company company, int count) => StorageProblem(company, _design, count);

        private void SetPlanStats(LaunchPlan plan)
        {
            if (plan == null || !plan.Ascent.Reachable)
            {
                Ui.SetText(_deltaV, plan == null ? "-" : "not reachable");
                Ui.SetText(_heading, "-");
                Ui.SetText(_climb, "-");
                Ui.SetText(_period, "-");
                return;
            }
            Ui.SetText(_deltaV, $"{plan.Ascent.DeltaVMps:N0} / {plan.Performance.TotalDeltaVMps:N0} m/s");
            if (plan.IsSuborbital)
            {
                Ui.SetText(_heading, "straight up");
                Ui.SetText(_climb, $"{Format.Duration(plan.AscentDurationS)} up and back");
                Ui.SetText(_period, "no orbit");
                return;
            }
            Ui.SetText(_heading, $"{plan.Ascent.LaunchAzimuthDeg:F0}\u00b0");
            Ui.SetText(_climb, Format.Duration(plan.AscentDurationS));
            Ui.SetText(_period, Format.Duration(plan.Orbit.PeriodSeconds));
        }

        private void LaunchCrew(RocketBlueprint bp)
        {
            var crew = CrewInfo;
            var company = Game.Company;
            if (bp == null || crew == null || Game.Market == null) return;
            if (Game.Market.CrewFlightProblem(crew.Mission, bp, _crewTest) != null) return;
            if (!bp.IsHired && bp.Stages.Count > company.MaxStages) return;
            if (OwnLaunchProblem(bp) != null) return;
            if (!company.CanAfford(company.FlightCostMillions(bp) + Game.Company.CrewOperationsMillions(crew, _crewTest))) return;
            try
            {
                Game.LaunchCrew(_plan.Site, bp, crew.Mission, _crewTest);
            }
            catch (System.InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
                return;
            }
            _planKey = null;
            Visible = false;
        }

        private void LaunchServicer(RocketBlueprint bp)
        {
            var company = Game.Company;
            if (bp == null || _servicer == null || Game.Market == null) return;
            if (Game.Market.ServicerLaunchProblem(_servicer, _altitudeKm) != null) return;
            if (!bp.IsHired && bp.Stages.Count > company.MaxStages) return;
            if (!bp.IsHired && OwnLaunchProblem(bp) != null) return;
            if (Game.Market.GroundingProblem(bp) != null) return;
            if (!company.CanAfford(company.FlightCostMillions(bp))) return;
            try
            {
                Game.LaunchServicer(_plan, bp, _servicer);
            }
            catch (System.InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
                return;
            }
            _servicer = null;
            _payloadName.SetValueWithoutNotify(_autoName);
            _planKey = null;
            Visible = false;
        }

        /// <summary>What the crewed flight sells, who is waiting, and whether the rocket may carry people.</summary>
        private void RefreshCrewNote(CrewMissionInfo crew)
        {
            Ui.Show(_crewNote, crew != null);
            Ui.Show(_crewTestToggle, crew != null);
            if (crew == null || Game.Market == null) return;
            var market = Game.Market;
            var sales = market.CrewSalesFor(crew.Mission);
            var bp = CurrentRocket();
            string rating = bp == null ? "" : market.HumanRatingProblem(bp) ?? $"{bp.Name} is human-rated.";
            string where = crew.IsSuborbital ? $"Up to {crew.AltitudeKm:N0} km and back." :
                crew.InclinationDeg.HasValue ? $"To {crew.AltitudeKm:N0} km at {crew.InclinationDeg:0.#}\u00b0, {crew.MissionDays:0} days." :
                $"To {crew.AltitudeKm:N0} km, {crew.MissionDays:0} days.";
            string waiting = sales.Ready == 1 ? "1 person is waiting" : $"{sales.Ready} people are waiting";
            Ui.SetText(_crewNote, $"{where} {waiting} at {Format.Price(sales.TicketMillions)} a seat (set prices in Crew). {rating}" +
                                  (market.CrewGrounded ? $" Grounded until {market.CrewGroundedUntilUtc.Value:MMMM yyyy}." : ""));
            if (_crewTestToggle.value != _crewTest) _crewTestToggle.SetValueWithoutNotify(_crewTest);
        }

        private void DoLaunch()
        {
            if (_plan == null || !_plan.CanReachOrbit) return;
            var bp = CurrentRocket();
            var company = Game.Company;
            if (_crew != null)
            {
                LaunchCrew(bp);
                return;
            }
            if (_servicer != null)
            {
                LaunchServicer(bp);
                return;
            }
            var kind = PayloadKindNow;
            int count = CountNow;
            var design = _contract == null ? _design : null;
            if (bp == null) return;
            if (design != null ? company.DesignProblem(design, _plan.PayloadKg / count) != null : company.PayloadProblem(kind, _plan.PayloadKg / count) != null) return;
            if (!bp.IsHired && bp.Stages.Count > company.MaxStages) return;
            if (!bp.IsHired && OwnLaunchProblem(bp) != null) return;
            if (_contract != null && bp.IsHired) return;
            if (Game.Market?.GroundingProblem(bp) != null) return;
            if (design != null && company.StoredCount(design) < count) return;
            double payloadCost = design != null ? 0 : company.PayloadCostMillions(kind, _plan.PayloadKg, count);
            if (!company.CanAfford(company.FlightCostMillions(bp) + payloadCost)) return;
            string name = _payloadName.value.Trim();
            if (name.Length == 0) return;

            var contract = _contract;
            Game.Launch(_plan, bp, name, kind, contract, count, design);
            if (contract == null) _payloadCounter++;
            _contract = null;
            _autoName = AutoName();
            _payloadName.SetValueWithoutNotify(_autoName);
            _planKey = null;

            // Get out of the way so the climb is visible; the status notice shows its progress.
            Visible = false;
        }
    }
}
