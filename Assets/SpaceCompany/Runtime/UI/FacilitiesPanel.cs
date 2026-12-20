using System;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.World;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The company's buildings. A list on the left (the four buildings at headquarters, then the launch pads) and the
    /// picked building on the right: its condition and upkeep, what it does now, and the modules that can be added to
    /// it. Launch pads grow in levels instead.
    /// </summary>
    public sealed class FacilitiesPanel : HudPart
    {
        private const string PadsKey = "pads";

        private readonly Label _subtitle;
        private readonly VisualElement _nav;
        private readonly ScrollView _detail;
        private string _builtKey;
        private string _selected = FacilityKind.RocketFactory.ToString();
        private LaunchSite _newPadSite;

        public FacilitiesPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "facilities"))
        {
            Ui.Header(Root, "Facilities", () => Visible = false, Core.Graphics.UiIcon.Facilities);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);
            var layout = Ui.Row("fac-layout");
            _nav = Ui.Element("fac-nav");
            _detail = new ScrollView(ScrollViewMode.Vertical);
            _detail.AddToClassList("fac-detail");
            layout.Add(_nav);
            layout.Add(_detail);
            Root.Add(layout);
            Visible = false;
        }

        private Facilities Facilities => Game.Company.Facilities;

        /// <summary>Opens the panel on the launch pads, with a site picked for a new pad.</summary>
        public void ShowFor(LaunchSite site)
        {
            if (site != null && Facilities.PadAt(site.Id) == null) _newPadSite = site;
            _selected = PadsKey;
            _builtKey = null;
            Hud.ShowFacilities(true);
        }

        public override void Refresh()
        {
            if (!Visible) return;
            var f = Facilities;
            Ui.SetText(_subtitle, $"Upkeep {Format.Money(f.MonthlyUpkeepMillions)} a month. Buildings wear out over time, pads also with every launch. " +
                                  "Below 60% a building's modules work at half strength; below 30% it stops until it's repaired.");

            var now = Game.Clock.NowUtc;
            string key = $"{Game.Session}|{f.Version}|{now:yyyyMMdd}|{Math.Floor(Game.Company.FundsMillions)}|{_newPadSite?.Id}|{_selected}|" +
                         Game.Company.Research.Version;
            if (key == _builtKey) return;
            _builtKey = key;
            BuildNav();
            _detail.Clear();
            if (_selected == PadsKey) BuildPads();
            else BuildBuilding(f.Get((FacilityKind)Enum.Parse(typeof(FacilityKind), _selected)));
        }

        // ----- The list on the left ---------------------------------------------------------------------

        private void BuildNav()
        {
            _nav.Clear();
            var profile = Game.Company.Profile;
            _nav.Add(Ui.Label(profile != null ? $"HEADQUARTERS \u00b7 {profile.HqPlace.ToUpperInvariant()}" : "HEADQUARTERS", "section", "fac-nav-section"));
            foreach (var facility in Facilities.Headquarters)
            {
                string meta = facility.IsBuilt
                    ? (facility.Modules.Count == 0 ? "Main building" : $"{facility.Modules.Count} module{(facility.Modules.Count == 1 ? "" : "s")}")
                    : facility.IsUpgrading ? $"Ready {facility.UpgradeDoneUtc:d MMM}" : "Not built";
                _nav.Add(NavItem(facility.Kind.ToString(), facility.Name, meta, facility));
            }

            _nav.Add(Ui.Label("LAUNCH SITES", "section", "fac-nav-section"));
            var pads = Facilities.Pads.ToList();
            string padMeta = pads.Count == 0 ? "None yet" : $"{pads.Count} pad{(pads.Count == 1 ? "" : "s")}";
            var worst = pads.Where(p => p.IsBuilt).OrderBy(p => p.Condition).FirstOrDefault();
            _nav.Add(NavItem(PadsKey, "Launch pads", padMeta, worst));
        }

        private VisualElement NavItem(string key, string title, string meta, Facility condition)
        {
            var item = Ui.Element("fac-nav-item");
            Ui.SetClass(item, "fac-nav-item--active", key == _selected);
            var top = Ui.Row("fac-nav-top");
            top.Add(Ui.Label(title, "fac-nav-title"));
            top.Add(Ui.Element("spacer"));
            if (condition != null) top.Add(StatusDot(condition));
            item.Add(top);
            item.Add(Ui.Label(meta, "fac-nav-meta"));
            if (condition != null && condition.IsBuilt) item.Add(ConditionBar(condition, slim: true));
            item.RegisterCallback<ClickEvent>(_ =>
            {
                _selected = key;
                _builtKey = null;
            });
            return item;
        }

        private static VisualElement StatusDot(Facility f)
        {
            var dot = Ui.Element("status-dot");
            Ui.SetClass(dot, "status-dot--good", f.Status == FacilityStatus.Good);
            Ui.SetClass(dot, "status-dot--worn", f.Status == FacilityStatus.Worn);
            Ui.SetClass(dot, "status-dot--out", f.Status == FacilityStatus.OutOfService);
            Ui.SetClass(dot, "status-dot--building", f.IsUpgrading);
            return dot;
        }

        // ----- A building at headquarters ---------------------------------------------------------------

        private void BuildBuilding(Facility facility)
        {
            var f = Facilities;
            var head = Ui.Row("fac-detail-head");
            head.Add(Ui.Label(facility.Name, "fac-detail-title"));
            head.Add(Ui.Element("spacer"));
            head.Add(StatusChip(facility));
            _detail.Add(head);
            _detail.Add(Ui.Label(FacilityCatalog.Purpose(facility.Kind), "muted", "fac-purpose"));

            // What it does now.
            var now = Ui.Element("fac-now");
            now.Add(Ui.Label("NOW", "fac-now-caption"));
            now.Add(Ui.Label(f.Effect(facility), "fac-now-text"));
            _detail.Add(now);

            if (!facility.IsBuilt)
            {
                BuildMainBuilding(facility);
                return;
            }

            _detail.Add(ConditionBlock(facility));
            if (facility.AddingModule != null) _detail.Add(ConstructionNote(facility, $"Adding the {facility.AddingModule.Name.ToLowerInvariant()}"));

            _detail.Add(Ui.Label("MODULES", "section"));
            var grid = Ui.Element("module-grid");
            foreach (var spec in ModuleCatalog.For(facility.Kind)) grid.Add(ModuleTile(facility, spec));
            _detail.Add(grid);
        }

        /// <summary>A headquarters building that isn't built yet: what the main building costs, or how long until it's done.</summary>
        private void BuildMainBuilding(Facility facility)
        {
            var f = Facilities;
            var box = Ui.Element("fac-build-box");
            string main = FacilityCatalog.MainBuildingName(facility.Kind);
            if (facility.IsUpgrading)
            {
                box.Add(ConstructionNote(facility, $"Building the {main.ToLowerInvariant()}"));
            }
            else
            {
                box.Add(Ui.Label($"Start with the {main.ToLowerInvariant()}: {FacilityCatalog.MainEffect(facility.Kind, true)} Then add modules to it.", "fac-build-text"));
                var build = Ui.Button($"Build the {main.ToLowerInvariant()}  \u00b7  {Format.Money(f.UpgradeCostMillions(facility))}  \u00b7  {f.UpgradeMonths(facility)} months",
                    () => Try(() => f.StartUpgrade(facility, Game.Clock.NowUtc)), "btn--primary");
                string why = f.UpgradeProblem(facility);
                build.SetEnabled(why == null);
                box.Add(build);
                if (why != null) box.Add(Ui.Label(why, "warn", "module-why"));
                box.Add(Ui.Label($"Upkeep {Format.Money(FacilityCatalog.UpkeepMillions(facility.Kind, 1))} a month once built.", "muted", "fac-build-note"));
            }
            _detail.Add(box);

            _detail.Add(Ui.Label("MODULES YOU CAN ADD LATER", "section"));
            var grid = Ui.Element("module-grid");
            foreach (var spec in ModuleCatalog.For(facility.Kind)) grid.Add(ModuleTile(facility, spec));
            _detail.Add(grid);
        }

        private VisualElement ModuleTile(Facility facility, ModuleSpec spec)
        {
            var f = Facilities;
            int count = facility.Count(spec.Id);
            bool adding = facility.AddingModule == spec;
            var tile = Ui.Element("module-tile");
            Ui.SetClass(tile, "module-tile--owned", count > 0);
            Ui.SetClass(tile, "module-tile--adding", adding);

            var top = Ui.Row("module-top");
            top.Add(Ui.Label(spec.Name, "module-name"));
            top.Add(Ui.Element("spacer"));
            var pips = Ui.Row("module-pips");
            for (int i = 0; i < spec.MaxCount; i++)
            {
                var pip = Ui.Element("level-pip", "module-pip");
                Ui.SetClass(pip, "level-pip--on", i < count);
                Ui.SetClass(pip, "level-pip--building", adding && i == count);
                pips.Add(pip);
            }
            top.Add(pips);
            tile.Add(top);
            tile.Add(Ui.Label(spec.Effect, "module-effect"));

            string costs = $"{Format.Money(spec.CostMillions)}  \u00b7  {spec.Months} month{(spec.Months == 1 ? "" : "s")}  \u00b7  " +
                           $"{Format.Money(spec.UpkeepMillions)}/month";
            var bottom = Ui.Row("module-bottom");
            bottom.Add(Ui.Label(costs, "module-meta"));
            bottom.Add(Ui.Element("spacer"));
            if (adding)
            {
                bottom.Add(Ui.Label($"Ready {facility.UpgradeDoneUtc:d MMM yyyy}", "chip", "chip--building"));
            }
            else if (count < spec.MaxCount)
            {
                string why = f.ModuleProblem(facility, spec);
                var add = Ui.Button(count == 0 ? "Add" : "Add another", () => Try(() => f.StartModule(facility, spec, Game.Clock.NowUtc)), "btn--small", "module-add");
                add.SetEnabled(why == null);
                bottom.Add(add);
                tile.Add(bottom);
                // Say why only when it's something to do, not just a busy building or a short purse.
                if (why != null && !facility.IsUpgrading && facility.IsBuilt) tile.Add(Ui.Label(why, "module-why"));
                return tile;
            }
            else
            {
                bottom.Add(Ui.Label(spec.MaxCount == 1 ? "Built" : "All built", "chip", "chip--good"));
            }
            tile.Add(bottom);
            return tile;
        }

        // ----- Launch pads ------------------------------------------------------------------------------

        private void BuildPads()
        {
            var head = Ui.Row("fac-detail-head");
            head.Add(Ui.Label("Launch pads", "fac-detail-title"));
            _detail.Add(head);
            _detail.Add(Ui.Label(FacilityCatalog.Purpose(FacilityKind.LaunchPad) + " Hired launches don't need one.", "muted", "fac-purpose"));

            var pads = Facilities.Pads.ToList();
            if (pads.Count == 0) _detail.Add(Ui.Label("No launch pads yet.", "empty-note"));
            foreach (var pad in pads) _detail.Add(PadCard(pad));
            _detail.Add(Ui.Label("NEW PAD", "section"));
            _detail.Add(NewPadRow());
        }

        private VisualElement PadCard(Facility pad)
        {
            var f = Facilities;
            var card = Ui.Element("facility-card");

            var headRow = Ui.Row("facility-head");
            headRow.Add(Ui.Label(pad.Site?.Name ?? pad.SiteId, "facility-name"));
            headRow.Add(Ui.Label($"  {pad.Site?.Country}", "muted"));
            headRow.Add(Ui.Element("spacer"));
            headRow.Add(StatusChip(pad));
            card.Add(headRow);

            var levelRow = Ui.Row("facility-level");
            for (int l = 1; l <= FacilityCatalog.MaxLevel; l++)
            {
                var pip = Ui.Element("level-pip");
                Ui.SetClass(pip, "level-pip--on", l <= pad.Level);
                Ui.SetClass(pip, "level-pip--building", l == pad.UpgradingTo);
                levelRow.Add(pip);
            }
            levelRow.Add(Ui.Label(pad.Level > 0 ? $"Level {pad.Level}" : "Being built", "facility-level-text"));
            levelRow.Add(Ui.Element("spacer"));
            if (pad.Level > 0) levelRow.Add(Ui.Label($"Upkeep {Format.Money(pad.UpkeepMillions)}/month", "muted"));
            card.Add(levelRow);

            if (pad.IsBuilt) card.Add(ConditionBar(pad, slim: false));
            card.Add(Ui.Label("Now: " + f.Effect(pad), "facility-effect"));
            if (pad.IsUpgrading)
            {
                card.Add(Ui.Label($"Building level {pad.UpgradingTo}, ready {pad.UpgradeDoneUtc:d MMM yyyy}: " +
                                  FacilityCatalog.PadEffect(pad.UpgradingTo), "good", "facility-effect"));
            }
            else if (pad.Level < FacilityCatalog.MaxLevel)
            {
                card.Add(Ui.Label($"Level {pad.Level + 1}: " + FacilityCatalog.PadEffect(pad.Level + 1), "muted", "facility-effect"));
            }
            if (pad.LastLaunchUtc is DateTime last)
            {
                var ready = pad.ReadyUtc;
                string when = ready.HasValue && ready.Value > Game.Clock.NowUtc ? $", free again {ready.Value:d MMM yyyy}" : ", ready";
                card.Add(Ui.Label($"Last launch {last:d MMM yyyy}{when}. Turnaround {pad.TurnaroundDays} days.", "muted", "facility-effect"));
            }

            var actions = Ui.Row("facility-actions");
            if (!pad.IsUpgrading && pad.Level < FacilityCatalog.MaxLevel)
            {
                var upgrade = Ui.Button($"Upgrade  {Format.Money(f.UpgradeCostMillions(pad))}  \u00b7  {f.UpgradeMonths(pad)} months",
                    () => Try(() => f.StartUpgrade(pad, Game.Clock.NowUtc)), "btn--small");
                upgrade.SetEnabled(f.UpgradeProblem(pad) == null);
                actions.Add(upgrade);
            }
            AddRepairAndMaintenance(actions, pad);
            if (pad.Site != null) actions.Add(Ui.Button("Show", () => Game.SelectSite(pad.Site, flyTo: true), "btn--small"));
            card.Add(actions);
            return card;
        }

        private VisualElement NewPadRow()
        {
            var f = Facilities;
            // In a game set in the past, only ranges that have opened can take a pad.
            int year = Game.Clock.NowUtc.Year;
            bool past = Game.Era == Core.World.GameEra.SpaceRace;
            var free = LaunchSiteCatalog.All.Where(s => f.PadAt(s.Id) == null && (!past || s.IsOpenIn(year))).ToList();
            var row = Ui.Row("facility-newpad");
            if (free.Count == 0)
            {
                row.Add(Ui.Label("You have a pad at every launch site.", "muted"));
                return row;
            }
            if (_newPadSite == null || !free.Contains(_newPadSite)) _newPadSite = free[0];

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
                () => Try(() => f.StartPad(site, Game.Clock.NowUtc)), "btn--primary", "newpad-build");
            build.SetEnabled(f.NewPadProblem(site) == null);
            row.Add(build);
            row.Add(Ui.Label($"Includes land and permits ({Format.Money(0.1 * site.LandCostMillions)}). Lowest inclination there {site.MinimumInclinationDeg:F1}\u00b0.",
                "muted", "newpad-note"));
            return row;
        }

        // ----- Shared pieces ----------------------------------------------------------------------------

        private VisualElement ConditionBlock(Facility facility)
        {
            var block = Ui.Element("fac-condition-block");
            var row = Ui.Row("fac-condition-head");
            row.Add(Ui.Label("CONDITION", "fac-now-caption"));
            row.Add(Ui.Element("spacer"));
            row.Add(Ui.Label($"Upkeep {Format.Money(facility.UpkeepMillions)}/month", "muted"));
            block.Add(row);
            block.Add(ConditionBar(facility, slim: false));
            var actions = Ui.Row("facility-actions");
            AddRepairAndMaintenance(actions, facility);
            block.Add(actions);
            return block;
        }

        private void AddRepairAndMaintenance(VisualElement actions, Facility facility)
        {
            var f = Facilities;
            if (facility.Level > 0 && facility.Condition < 99.5)
            {
                var repair = Ui.Button($"Repair  {Format.Money(f.RepairCostMillions(facility))}", () => Try(() => f.Repair(facility)), "btn--small");
                repair.SetEnabled(f.RepairProblem(facility) == null);
                actions.Add(repair);
            }
            actions.Add(Ui.Element("spacer"));
            if (facility.Level > 0)
            {
                actions.Add(Ui.Toggle("Maintenance crew", facility.MaintenanceOn, e =>
                {
                    f.SetMaintenance(facility, e.newValue);
                    _builtKey = null;
                }));
            }
        }

        private static VisualElement ConditionBar(Facility facility, bool slim)
        {
            var row = Ui.Row(slim ? "fac-nav-condition" : "facility-condition");
            var track = Ui.Element("condition-track");
            var fill = Ui.Element("condition-fill");
            fill.style.width = Length.Percent((float)facility.Condition);
            Ui.SetClass(fill, "condition-fill--worn", facility.Status == FacilityStatus.Worn);
            Ui.SetClass(fill, "condition-fill--out", facility.Status == FacilityStatus.OutOfService);
            track.Add(fill);
            row.Add(track);
            if (!slim) row.Add(Ui.Label($"{facility.Condition:0}%", "condition-value"));
            return row;
        }

        private VisualElement ConstructionNote(Facility facility, string what)
        {
            int days = Math.Max(0, (int)Math.Ceiling((facility.UpgradeDoneUtc - Game.Clock.NowUtc).TotalDays));
            var note = Ui.Row("fac-construction");
            note.Add(Ui.Label(what, "fac-construction-text"));
            note.Add(Ui.Element("spacer"));
            note.Add(Ui.Label($"ready {facility.UpgradeDoneUtc:d MMM yyyy} \u00b7 {days} day{(days == 1 ? "" : "s")}", "chip", "chip--building"));
            return note;
        }

        private static Label StatusChip(Facility facility)
        {
            string text;
            string style;
            switch (facility.Status)
            {
                case FacilityStatus.UnderConstruction: text = "Under construction"; style = "chip--building"; break;
                case FacilityStatus.Good: text = facility.IsUpgrading ? "Building" : "Good"; style = facility.IsUpgrading ? "chip--building" : "chip--good"; break;
                case FacilityStatus.Worn: text = "Worn"; style = "chip--worn"; break;
                case FacilityStatus.OutOfService: text = "Out of service"; style = "chip--out"; break;
                default: text = "Not built"; style = "chip--none"; break;
            }
            return Ui.Label(text, "chip", style);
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
