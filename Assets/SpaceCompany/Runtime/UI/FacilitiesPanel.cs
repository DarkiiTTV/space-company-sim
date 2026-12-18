using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.World;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The company's buildings: the factories, lab and mission control at headquarters, and launch pads at launch sites.
    /// Build, upgrade, repair, and switch maintenance on or off.
    /// </summary>
    public sealed class FacilitiesPanel : HudPart
    {
        private readonly Label _subtitle;
        private readonly ScrollView _content;
        private string _builtKey;
        private LaunchSite _newPadSite;

        public FacilitiesPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "facilities"))
        {
            Ui.Header(Root, "Facilities", () => Visible = false);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("facilities-content");
            Root.Add(_content);
            Visible = false;
        }

        private Facilities Facilities => Game.Company.Facilities;

        /// <summary>Opens the panel with a site picked for a new pad.</summary>
        public void ShowFor(LaunchSite site)
        {
            if (site != null && Facilities.PadAt(site.Id) == null) _newPadSite = site;
            _builtKey = null;
            Hud.ShowFacilities(true);
        }

        public override void Refresh()
        {
            if (!Visible) return;
            var f = Facilities;
            Ui.SetText(_subtitle, $"Upkeep {Format.Money(f.MonthlyUpkeepMillions)} a month. Buildings wear out over time, and pads with every launch. " +
                                  "Below 60% a building works one level lower (a pad takes twice as long between launches); below 30% it stops. " +
                                  "Repair in time, and keep maintenance on.");

            var now = Game.Clock.NowUtc;
            string key = $"{Game.Session}|{f.Version}|{now:yyyyMMdd}|{Math.Floor(Game.Company.FundsMillions)}|{_newPadSite?.Id}";
            if (key == _builtKey) return;
            _builtKey = key;
            _content.Clear();

            var profile = Game.Company.Profile;
            _content.Add(Ui.Label(profile != null ? $"HEADQUARTERS  \u00b7  {profile.HqPlace.ToUpperInvariant()}" : "HEADQUARTERS", "section"));
            var grid = Ui.Element("facility-grid");
            foreach (var facility in f.Headquarters) grid.Add(Card(facility));
            _content.Add(grid);

            _content.Add(Ui.Label("LAUNCH PADS", "section"));
            var pads = Ui.Element("facility-grid");
            foreach (var pad in f.Pads) pads.Add(Card(pad));
            _content.Add(pads);
            if (!f.Pads.Any())
            {
                _content.Add(Ui.Label("No launch pads yet. Your own rockets need one at the site they fly from; hired launches don't.", "muted"));
            }
            _content.Add(NewPadRow());
        }

        private VisualElement Card(Facility facility)
        {
            var f = Facilities;
            var card = Ui.Element("facility-card");

            var head = Ui.Row("facility-head");
            head.Add(Ui.Label(facility.Kind == FacilityKind.LaunchPad ? facility.Site?.Name ?? facility.SiteId : facility.Name, "facility-name"));
            head.Add(Ui.Element("spacer"));
            head.Add(StatusChip(facility));
            card.Add(head);

            string detail = facility.Kind == FacilityKind.LaunchPad
                ? $"Launch pad  \u00b7  {facility.Site?.Country}"
                : FacilityCatalog.Purpose(facility.Kind);
            card.Add(Ui.Label(detail, "muted", "facility-detail"));

            var levelRow = Ui.Row("facility-level");
            for (int l = 1; l <= FacilityCatalog.MaxLevel; l++)
            {
                var pip = Ui.Element("level-pip");
                Ui.SetClass(pip, "level-pip--on", l <= facility.Level);
                Ui.SetClass(pip, "level-pip--building", l == facility.UpgradingTo);
                levelRow.Add(pip);
            }
            levelRow.Add(Ui.Label(facility.Level > 0 ? $"Level {facility.Level}" : "Not built", "facility-level-text"));
            levelRow.Add(Ui.Element("spacer"));
            if (facility.Level > 0) levelRow.Add(Ui.Label($"Upkeep {Format.Money(facility.UpkeepMillions)}/month", "muted"));
            card.Add(levelRow);

            if (facility.Level > 0)
            {
                var conditionRow = Ui.Row("facility-condition");
                var track = Ui.Element("condition-track");
                var fill = Ui.Element("condition-fill");
                fill.style.width = Length.Percent((float)facility.Condition);
                Ui.SetClass(fill, "condition-fill--worn", facility.Status == FacilityStatus.Worn);
                Ui.SetClass(fill, "condition-fill--out", facility.Status == FacilityStatus.OutOfService);
                track.Add(fill);
                conditionRow.Add(track);
                conditionRow.Add(Ui.Label($"{facility.Condition:0}%", "condition-value"));
                card.Add(conditionRow);
            }

            card.Add(Ui.Label("Now: " + FacilityCatalog.Effect(facility.Kind, facility.WorkingLevel), "facility-effect"));
            if (facility.IsUpgrading)
            {
                card.Add(Ui.Label($"Building level {facility.UpgradingTo}, ready {facility.UpgradeDoneUtc:d MMM yyyy}: " +
                                  FacilityCatalog.Effect(facility.Kind, facility.UpgradingTo), "good", "facility-effect"));
            }
            else if (facility.Level < FacilityCatalog.MaxLevel)
            {
                card.Add(Ui.Label($"Level {facility.Level + 1}: " + FacilityCatalog.Effect(facility.Kind, facility.Level + 1), "muted", "facility-effect"));
            }

            if (facility.Kind == FacilityKind.LaunchPad && facility.LastLaunchUtc is DateTime last)
            {
                var ready = facility.ReadyUtc;
                string when = ready.HasValue && ready.Value > Game.Clock.NowUtc ? $", free again {ready.Value:d MMM yyyy}" : ", ready";
                card.Add(Ui.Label($"Last launch {last:d MMM yyyy}{when}.", "muted", "facility-effect"));
            }

            var actions = Ui.Row("facility-actions");
            if (!facility.IsUpgrading && facility.Level < FacilityCatalog.MaxLevel)
            {
                int next = facility.Level + 1;
                var upgrade = Ui.Button($"{(facility.Level == 0 ? "Build" : "Upgrade")}  {Format.Money(f.UpgradeCostMillions(facility))}  \u00b7  " +
                                        $"{FacilityCatalog.BuildMonths(facility.Kind, next)} months",
                    () => Try(() => f.StartUpgrade(facility, Game.Clock.NowUtc)), "btn--small");
                upgrade.SetEnabled(f.UpgradeProblem(facility) == null);
                actions.Add(upgrade);
            }
            if (facility.Level > 0 && facility.Condition < 99.5)
            {
                var repair = Ui.Button($"Repair  {Format.Money(f.RepairCostMillions(facility))}", () => Try(() => f.Repair(facility)), "btn--small");
                repair.SetEnabled(f.RepairProblem(facility) == null);
                actions.Add(repair);
            }
            actions.Add(Ui.Element("spacer"));
            if (facility.Level > 0)
            {
                actions.Add(Ui.Toggle("Maintenance", facility.MaintenanceOn, e => f.SetMaintenance(facility, e.newValue)));
            }
            if (facility.Kind == FacilityKind.LaunchPad && facility.Site != null)
            {
                actions.Add(Ui.Button("Show", () => Game.SelectSite(facility.Site, flyTo: true), "btn--small"));
            }
            card.Add(actions);
            return card;
        }

        private static Label StatusChip(Facility facility)
        {
            string text;
            string style;
            switch (facility.Status)
            {
                case FacilityStatus.UnderConstruction: text = "Under construction"; style = "chip--building"; break;
                case FacilityStatus.Good: text = facility.IsUpgrading ? "Upgrading" : "Good"; style = facility.IsUpgrading ? "chip--building" : "chip--good"; break;
                case FacilityStatus.Worn: text = "Worn"; style = "chip--worn"; break;
                case FacilityStatus.OutOfService: text = "Out of service"; style = "chip--out"; break;
                default: text = "Not built"; style = "chip--none"; break;
            }
            return Ui.Label(text, "chip", style);
        }

        private VisualElement NewPadRow()
        {
            var f = Facilities;
            var free = LaunchSiteCatalog.All.Where(s => f.PadAt(s.Id) == null).ToList();
            var row = Ui.Row("facility-newpad");
            if (free.Count == 0) return row;
            if (_newPadSite == null || !free.Contains(_newPadSite)) _newPadSite = free[0];

            row.Add(Ui.Label("New pad at", "stat-name", "newpad-label"));
            var names = free.Select(s => $"{s.Name}, {s.Country}").ToList();
            var dropdown = Ui.Dropdown(names, free.IndexOf(_newPadSite), e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i >= 0) _newPadSite = free[i];
                _builtKey = null;
            });
            dropdown.AddToClassList("newpad-dropdown");
            row.Add(dropdown);
            var site = _newPadSite;
            var build = Ui.Button($"Build  {Format.Money(f.NewPadCostMillions(site))}  \u00b7  {FacilityCatalog.BuildMonths(FacilityKind.LaunchPad, 1)} months",
                () => Try(() => f.StartPad(site, Game.Clock.NowUtc)), "btn--primary");
            build.SetEnabled(f.NewPadProblem(site) == null);
            row.Add(build);
            row.Add(Ui.Label($"Includes land and permits ({Format.Money(0.1 * site.LandCostMillions)}). Lowest inclination there {site.MinimumInclinationDeg:F1}\u00b0.",
                "muted", "newpad-note"));
            return row;
        }

        private void Try(Action action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException e)
            {
                Hud.Status.Toast(e.Message);
            }
            _builtKey = null;
        }
    }
}
