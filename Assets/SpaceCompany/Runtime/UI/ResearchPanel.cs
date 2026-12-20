using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The science tree: six branches across four eras. Pick a node, pay its science and wait for the team to finish
    /// it; what the company knows gets better with use (expertise). The side panel explains the chosen node: what it
    /// does, what it needs, what it leads to and which programme work it opens. Also sets the research team and budget.
    /// </summary>
    public sealed class ResearchPanel : HudPart
    {
        private static readonly ResearchTeam[] Teams = { ResearchTeam.None, ResearchTeam.Small, ResearchTeam.Medium, ResearchTeam.Large };
        private static readonly TechBranch[] Branches = (TechBranch[])Enum.GetValues(typeof(TechBranch));

        private enum Filter
        {
            All,
            Ready,
            Known,
        }

        private readonly Label _subtitle;
        private readonly Label _activeText;
        private readonly VisualElement _projects;
        private readonly List<(ResearchProject project, VisualElement fill, Label when)> _projectRows =
            new List<(ResearchProject, VisualElement, Label)>();
        private int _projectsVersion = -1;
        private ResearchState _projectsFor;
        private readonly List<(ResearchTeam team, Button button)> _teamButtons = new List<(ResearchTeam, Button)>();
        private readonly Label _teamNote;
        private readonly Label _budgetValue, _budgetNote;
        private readonly List<(Filter filter, Button button)> _filterButtons = new List<(Filter, Button)>();

        /// <summary>R&D programme budgets to step through, in $M a month.</summary>
        private static readonly double[] BudgetSteps =
        {
            0, 0.5, 1, 2, 3, 5, 8, 12, 20, 30, 50, 80, 120, 200, 300, 500, 800, 1_200, 2_000, 3_000,
        };
        private readonly VisualElement _tree;
        private readonly VisualElement _side;
        private readonly List<(ResearchProject project, VisualElement fill)> _nodeBars = new List<(ResearchProject, VisualElement)>();

        private TechNode _selected;
        private Filter _filter;
        private int _builtVersion = -1;
        private ResearchState _builtFor;
        private TechNode _builtSelection;
        private Filter _builtFilter;

        public ResearchPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "research"))
        {
            Ui.Header(Root, "Research", () => Visible = false, Core.Graphics.UiIcon.Research);
            _subtitle = Ui.Label("", "subtitle");
            Root.Add(_subtitle);

            var top = Ui.Row("research-top");
            // Projects under way, one row each, and how many teams are free.
            var active = Ui.Element("research-active");
            _activeText = Ui.Label("", "research-active-text");
            active.Add(_activeText);
            _projects = Ui.Element("research-projects");
            active.Add(_projects);
            top.Add(active);

            var team = Ui.Element("research-team");
            var teamRow = Ui.Row();
            teamRow.Add(Ui.Label("Team", "stat-name", "research-team-label"));
            foreach (var t in Teams)
            {
                var size = t;
                var button = Ui.Button(TeamShortLabel(t), () => Game.Company.SetResearchTeam(size), "btn--small");
                _teamButtons.Add((t, button));
                teamRow.Add(button);
            }
            team.Add(teamRow);
            _teamNote = Ui.Label("", "muted", "research-team-note");
            team.Add(_teamNote);

            // R&D programmes: more science, and investors watch the spending.
            var budgetRow = Ui.Row("research-budget-row");
            budgetRow.Add(Ui.Label("R&D budget", "stat-name", "research-team-label"));
            budgetRow.Add(Ui.Button("-", () => StepBudget(-1), "btn--small"));
            _budgetValue = Ui.Label("", "research-budget-value");
            budgetRow.Add(_budgetValue);
            budgetRow.Add(Ui.Button("+", () => StepBudget(+1), "btn--small"));
            team.Add(budgetRow);
            _budgetNote = Ui.Label("", "muted", "research-team-note");
            team.Add(_budgetNote);
            top.Add(team);
            Root.Add(top);

            // Show everything, only what can be started now, or only what is known.
            var filters = Ui.Row("research-filters");
            foreach (var (filter, label) in new[] { (Filter.All, "Whole tree"), (Filter.Ready, "Ready to research"), (Filter.Known, "Known") })
            {
                var f = filter;
                var button = Ui.Button(label, () => _filter = f, "btn--small", "research-filter");
                _filterButtons.Add((filter, button));
                filters.Add(button);
            }
            filters.Add(Ui.Element("spacer"));
            filters.Add(Legend("tech-legend--known", "known (bar: expertise)"));
            filters.Add(Legend("tech-legend--available", "ready"));
            filters.Add(Legend("tech-legend--active", "researching"));
            filters.Add(Legend("tech-legend--locked", "needs more first"));
            Root.Add(filters);

            var body = Ui.Row("research-body");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("research-scroll");
            _tree = Ui.Element("research-tree");
            scroll.Add(_tree);
            body.Add(scroll);
            var side = new ScrollView(ScrollViewMode.Vertical);
            side.AddToClassList("research-side");
            _side = side;
            body.Add(_side);
            Root.Add(body);

            Visible = false;
        }

        private static VisualElement Legend(string swatchClass, string text)
        {
            var item = Ui.Row("tech-legend");
            item.Add(Ui.Element("tech-legend-swatch", swatchClass));
            item.Add(Ui.Label(text, "tech-legend-text"));
            return item;
        }

        private ResearchState Research => Game.Company.Research;

        /// <summary>Shows a node in the side panel (from elsewhere, such as a programme lot's requirements).</summary>
        public void Select(string techId)
        {
            if (TechTree.Exists(techId))
            {
                _selected = TechTree.Get(techId);
                _filter = Filter.All;
            }
        }

        public override void Refresh()
        {
            if (!Visible) return;
            var research = Research;
            var company = Game.Company;
            var now = Game.Clock.NowUtc;

            string home = research.HomeBranch.HasValue
                ? $"  \u00b7  {TechTree.BranchName(research.HomeBranch.Value)} research costs {100 - ResearchState.HomeBranchDiscount * 100:0}% less"
                : "";
            int known = TechTree.All.Count(n => research.Knows(n.Id));
            Ui.SetText(_subtitle, $"{research.Science:N0} science  \u00b7  {known} of {TechTree.All.Count} technologies known  \u00b7  " +
                                  $"{company.FocusInfo.Name}{home}. Science comes from your team every month and from every launch. " +
                                  $"What you know gets up to {ResearchState.MaxExpertiseBonus * 100:0}% stronger over " +
                                  $"{ResearchState.MonthsToMaster / 12:0} years of use.");

            RefreshProjects(research, now);

            foreach (var (team, button) in _teamButtons) Ui.SetClass(button, "btn--active", team == research.Team);
            Ui.SetText(_teamNote, research.Team == ResearchTeam.None
                ? "No researchers: science only from launches."
                : $"+{ResearchTeamInfo.SciencePerMonth(research.Team):0} science a month for {Format.Money(ResearchTeamInfo.CostPerMonthMillions(research.Team))} a month in salaries.");

            double budget = company.ResearchBudgetMillions;
            Ui.SetText(_budgetValue, budget <= 0 ? "none" : $"{Format.Money(budget)} a month");
            var books = company.Finances;
            string share = books.AnnualRevenue > 1e-6 ? $" R&D is {books.ResearchShare * 100:0}% of your revenue." : "";
            Ui.SetText(_budgetNote, (budget <= 0
                    ? "Fund R&D programmes for more science."
                    : $"+{ResearchTeamInfo.ScienceFromBudget(budget):0} science a month.") + share +
                " Investors pay more for heavy R&D, and mark you down the moment you cut it.");

            foreach (var (filter, button) in _filterButtons) Ui.SetClass(button, "btn--active", filter == _filter);

            if (research != _builtFor || research.Version != _builtVersion || _selected != _builtSelection || _filter != _builtFilter) Build(research);
            foreach (var (project, fill) in _nodeBars) fill.style.width = Length.Percent((float)(project.Progress(now) * 100));
        }

        private void StepBudget(int direction)
        {
            double now = Game.Company.ResearchBudgetMillions;
            double next = now;
            if (direction > 0)
            {
                next = BudgetSteps.FirstOrDefault(v => v > now + 1e-9);
                if (next <= now) next = now;
            }
            else
            {
                next = BudgetSteps.Where(v => v < now - 1e-9).DefaultIfEmpty(0).Max();
            }
            Game.Company.SetResearchBudget(next);
        }

        private void RefreshProjects(ResearchState research, DateTime now)
        {
            int slots = research.Slots;
            int running = research.Projects.Count;
            string teams = slots == 1 ? "" : $"  \u00b7  {running} of {slots} project teams busy";
            Ui.SetText(_activeText, running == 0
                ? (slots == 1 ? "No research running. Pick a technology below." : $"No research running. You can run {slots} projects side by side.")
                : (running == 1 ? "RESEARCHING" : $"RESEARCHING {running} PROJECTS") + teams);
            Ui.SetClass(_activeText, "research-active-text--caption", running > 0);

            if (research != _projectsFor || research.Version != _projectsVersion)
            {
                _projectsFor = research;
                _projectsVersion = research.Version;
                _projects.Clear();
                _projectRows.Clear();
                foreach (var project in research.Projects)
                {
                    var row = Ui.Row("research-project");
                    var text = Ui.Element("research-project-text");
                    var name = Ui.Label(project.Node.Name, "research-project-name");
                    var node = project.Node;
                    name.RegisterCallback<ClickEvent>(_ => _selected = node);
                    text.Add(name);
                    var bar = Ui.Element("progress");
                    var fill = Ui.Element("progress-fill");
                    bar.Add(fill);
                    text.Add(bar);
                    row.Add(text);
                    var when = Ui.Label("", "research-project-when");
                    row.Add(when);
                    row.Add(Ui.Button("\u00d7", () => Research.Cancel(node), "btn--small", "btn--close", "research-project-cancel"));
                    _projects.Add(row);
                    _projectRows.Add((project, fill, when));
                }
                if (slots == 1 && running > 0)
                {
                    _projects.Add(Ui.Label("Add a project wing to the research lab (Facilities) to run research side by side.", "muted", "research-hint"));
                }
            }
            foreach (var (project, fill, when) in _projectRows)
            {
                double progress = project.Progress(now);
                fill.style.width = Length.Percent((float)(progress * 100));
                Ui.SetText(when, $"{progress * 100:0}%  \u00b7  {project.EndUtc:d MMM yyyy}");
            }
        }

        // ----- The tree ---------------------------------------------------------------------------------

        private void Build(ResearchState research)
        {
            _builtFor = research;
            _builtVersion = research.Version;
            if (_selected == null) _selected = research.Active ?? TechTree.All.FirstOrDefault(research.IsAvailable);
            _builtSelection = _selected;
            _builtFilter = _filter;
            _tree.Clear();
            _nodeBars.Clear();

            // What the chosen node needs, and what it leads to, light up in the tree.
            var needs = new HashSet<string>(_selected?.Requires ?? new string[0]);
            var leads = new HashSet<string>(_selected != null ? TechTree.Unlocks(_selected).Select(n => n.Id) : Enumerable.Empty<string>());

            var header = Ui.Row("research-row");
            header.Add(Ui.Element("research-era-gutter"));
            foreach (var branch in Branches)
            {
                var cell = Ui.Element("research-cell", "research-branch-head", BranchClass(branch));
                cell.Add(Ui.Label(TechTree.BranchName(branch).ToUpperInvariant(), "research-branch"));
                var nodes = TechTree.All.Where(n => n.Branch == branch).ToList();
                int known = nodes.Count(n => research.Knows(n.Id));
                cell.Add(Ui.Label($"{known} of {nodes.Count} known", "research-branch-count"));
                var bar = Ui.Element("research-branch-bar");
                var fill = Ui.Element("research-branch-fill", BranchClass(branch));
                fill.style.width = Length.Percent(100f * known / Math.Max(1, nodes.Count));
                bar.Add(fill);
                cell.Add(bar);
                header.Add(cell);
            }
            _tree.Add(header);

            for (int era = 1; era <= TechTree.MaxEra; era++)
            {
                var row = Ui.Row("research-row", "research-era");
                var gutter = Ui.Element("research-era-gutter");
                gutter.Add(Ui.Label(era.ToString(), "research-era-number"));
                gutter.Add(Ui.Label(TechTree.EraName(era), "research-era-name"));
                row.Add(gutter);
                foreach (var branch in Branches)
                {
                    var cell = Ui.Element("research-cell");
                    var nodes = TechTree.All.Where(n => n.Branch == branch && n.Era == era).OrderBy(TechTree.Depth).ToList();
                    foreach (var node in nodes)
                    {
                        if (!Shown(research, node)) continue;
                        cell.Add(NodeCard(research, node, needs.Contains(node.Id), leads.Contains(node.Id)));
                    }
                    row.Add(cell);
                }
                _tree.Add(row);
            }

            BuildSide(research);
        }

        private bool Shown(ResearchState research, TechNode node)
        {
            switch (_filter)
            {
                case Filter.Ready: return node == _selected || research.IsResearching(node) || (research.IsAvailable(node) && !node.IsFuture);
                case Filter.Known: return node == _selected || research.Knows(node.Id);
                default: return true;
            }
        }

        private VisualElement NodeCard(ResearchState research, TechNode node, bool isNeeded, bool isLead)
        {
            var card = Ui.Button("", () => _selected = node, "tech-node", BranchClass(node.Branch));
            card.text = "";
            card.Add(Ui.Label(node.Name, "tech-node-name"));
            bool known = research.Knows(node.Id);
            var project = research.ProjectFor(node);
            string meta;
            if (known)
            {
                double expertise = research.ExpertiseOf(node.Id);
                meta = expertise >= 1 ? "Mastered" : $"Known  \u00b7  expertise {expertise * 100:0}%";
            }
            else if (project != null) meta = $"Researching  \u00b7  done {project.EndUtc:MMM yyyy}";
            else meta = $"{research.CostOf(node):N0} science  \u00b7  {Months(research.MonthsFor(node))}";
            if (node.IsFuture && !known) meta += "  \u00b7  later";
            card.Add(Ui.Label(meta, "tech-node-meta"));

            if (known && !node.IsFuture)
            {
                var bar = Ui.Element("tech-xp");
                var fill = Ui.Element("tech-xp-fill");
                fill.style.width = Length.Percent((float)(research.ExpertiseOf(node.Id) * 100));
                bar.Add(fill);
                card.Add(bar);
            }
            else if (project != null)
            {
                var bar = Ui.Element("tech-xp");
                var fill = Ui.Element("tech-xp-fill", "tech-xp-fill--active");
                bar.Add(fill);
                card.Add(bar);
                _nodeBars.Add((project, fill));
            }

            Ui.SetClass(card, "tech-node--known", known);
            Ui.SetClass(card, "tech-node--active", project != null);
            Ui.SetClass(card, "tech-node--available", research.IsAvailable(node) && project == null);
            Ui.SetClass(card, "tech-node--locked", !known && !research.IsAvailable(node));
            Ui.SetClass(card, "tech-node--future", node.IsFuture);
            Ui.SetClass(card, "tech-node--selected", node == _selected);
            Ui.SetClass(card, "tech-node--needed", isNeeded);
            Ui.SetClass(card, "tech-node--lead", isLead);
            return card;
        }

        // ----- The side panel -------------------------------------------------------------------------

        private void BuildSide(ResearchState research)
        {
            _side.Clear();
            var node = _selected;
            if (node == null)
            {
                _side.Add(Ui.Label("Pick a technology to see what it does.", "muted", "wrap"));
                return;
            }

            var chips = Ui.Row("research-side-chips");
            chips.Add(Ui.Label(TechTree.BranchName(node.Branch), "chip", "research-branch-chip", BranchClass(node.Branch)));
            chips.Add(Ui.Label($"Era {node.Era}: {TechTree.EraName(node.Era)}", "chip"));
            _side.Add(chips);
            _side.Add(Ui.Label(node.Name, "research-side-name"));

            bool known = research.Knows(node.Id);
            var project = research.ProjectFor(node);
            string status = known ? "Known" : project != null ? $"Being researched, done {project.EndUtc:d MMM yyyy}" :
                research.IsAvailable(node) ? "Ready to research" :
                node.Requires.All(research.Knows) && research.Gate?.Invoke(node) is string notYet ? notYet : "Needs other research first";
            _side.Add(Ui.Label(status, known ? "good" : project != null ? "research-side-active" : "muted", "research-side-status"));

            _side.Add(Ui.Label(node.IsFuture ? node.Effect.Substring("Later:".Length).Trim() + " (This part of the game comes later.)" : node.Effect,
                "wrap", "research-side-effect"));

            // Expertise: how far the company has come with it.
            if (known && !node.IsFuture)
            {
                double expertise = research.ExpertiseOf(node.Id);
                _side.Add(Ui.Label("EXPERTISE", "section"));
                var bar = Ui.Element("progress", "research-side-xp");
                var fill = Ui.Element("progress-fill", "research-side-xp-fill");
                fill.style.width = Length.Percent((float)(expertise * 100));
                bar.Add(fill);
                _side.Add(bar);
                double left = ResearchState.MonthsToMaster - research.ExperienceMonths(node.Id);
                _side.Add(Ui.Label(expertise >= 1
                    ? $"Mastered: its effect is {ResearchState.MaxExpertiseBonus * 100:0}% stronger than when you first learnt it."
                    : $"{expertise * 100:0}%: its effect is {research.Boost(node.Id) * 100 - 100:0.#}% stronger than when new. Mastered in about " +
                      $"{Months(Math.Max(1, left))} of use, sooner if your launches, satellites or programme work use it.", "muted", "wrap"));
            }

            AddLinks("NEEDS", node.Requires.Select(TechTree.Get), research, "Nothing: you can start here.");
            AddLinks("LEADS TO", TechTree.Unlocks(node), research, "Nothing further yet.");

            // Programme work it opens.
            var market = Game.Market;
            if (market != null)
            {
                var lots = market.Programmes.Select(p => (p, (DateTime?)null))
                    .Concat(market.UpcomingProgrammes.Select(u => (u.programme, (DateTime?)u.announceUtc)))
                    .SelectMany(x => x.Item1.Lots.Where(l => l.RequiredTech.Contains(node.Id) && (l.IsOpen || x.Item2 != null))
                        .Select(l => (lot: l, announce: x.Item2)))
                    .ToList();
                if (lots.Count > 0)
                {
                    _side.Add(Ui.Label("PROGRAMME WORK", "section"));
                    foreach (var (lot, announce) in lots)
                    {
                        string when = announce is DateTime a ? $"expected {a:MMM yyyy} or later" : $"bids close {lot.BidsCloseUtc:d MMM yyyy}";
                        var line = Ui.Label($"{lot.Programme.Name}: {lot.Name}, {Format.Money(lot.GuideMillions)} {lot.PriceUnit} ({when})",
                            "wrap", "research-side-lot");
                        string id = lot.Programme.Id;
                        line.RegisterCallback<ClickEvent>(_ =>
                        {
                            Hud.ShowProgrammes(true);
                            Hud.Programmes.Select(id);
                        });
                        _side.Add(line);
                    }
                }
            }

            if (known || project != null) return;
            _side.Add(Ui.Label($"Costs {research.CostOf(node):N0} science and takes {Months(research.MonthsFor(node))}.", "research-side-cost"));
            string why = research.WhyNot(node);
            if (why != null) _side.Add(Ui.Label(why, "warn", "wrap"));
            var start = Ui.Button("Start research", StartSelected, "btn--primary", "research-side-start");
            start.SetEnabled(why == null);
            _side.Add(start);
        }

        private void AddLinks(string caption, IEnumerable<TechNode> nodes, ResearchState research, string none)
        {
            _side.Add(Ui.Label(caption, "section"));
            var list = nodes.ToList();
            if (list.Count == 0)
            {
                _side.Add(Ui.Label(none, "muted"));
                return;
            }
            var row = Ui.Row("research-links");
            foreach (var n in list)
            {
                var target = n;
                bool known = research.Knows(n.Id);
                var chip = Ui.Label(n.Name, "chip", known ? "chip--good" : research.IsAvailable(n) ? "chip--worn" : "chip", "research-link");
                chip.RegisterCallback<ClickEvent>(_ => _selected = target);
                row.Add(chip);
            }
            _side.Add(row);
        }

        private void StartSelected()
        {
            if (_selected == null || Research.WhyNot(_selected) != null) return;
            Research.Start(_selected, Game.Clock.NowUtc);
        }

        private static string BranchClass(TechBranch branch) => "branch--" + branch.ToString().ToLowerInvariant();

        private static string Months(double months)
        {
            if (Math.Abs(months - Math.Round(months)) < 0.05) return Math.Round(months) == 1 ? "1 month" : $"{Math.Round(months):0} months";
            return $"{months:0.#} months";
        }

        private static string TeamShortLabel(ResearchTeam team)
        {
            switch (team)
            {
                case ResearchTeam.Small: return "Small";
                case ResearchTeam.Medium: return "Medium";
                case ResearchTeam.Large: return "Large";
                default: return "None";
            }
        }
    }
}
