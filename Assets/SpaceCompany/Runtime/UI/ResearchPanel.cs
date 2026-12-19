using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Research;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// The science tree: five branches across three eras. Pick a node, pay its science and wait for the
    /// team to finish it. Also sets the size of the research team.
    /// </summary>
    public sealed class ResearchPanel : HudPart
    {
        private static readonly ResearchTeam[] Teams = { ResearchTeam.None, ResearchTeam.Small, ResearchTeam.Medium, ResearchTeam.Large };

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

        /// <summary>R&D programme budgets to step through, in $M a month.</summary>
        private static readonly double[] BudgetSteps =
        {
            0, 0.5, 1, 2, 3, 5, 8, 12, 20, 30, 50, 80, 120, 200, 300, 500, 800, 1_200, 2_000, 3_000,
        };
        private readonly VisualElement _tree;
        private readonly Label _detailName, _detailMeta, _detailEffect, _detailWhy;
        private readonly Button _start;

        private TechNode _selected;
        private int _builtVersion = -1;
        private ResearchState _builtFor;
        private TechNode _builtSelection;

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

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("research-scroll");
            _tree = Ui.Element("research-tree");
            scroll.Add(_tree);
            Root.Add(scroll);

            var detail = Ui.Row("research-detail");
            var text = Ui.Element("research-detail-text");
            _detailName = Ui.Label("", "research-detail-name");
            _detailMeta = Ui.Label("", "muted");
            _detailEffect = Ui.Label("", "wrap");
            _detailWhy = Ui.Label("", "warn");
            text.Add(_detailName);
            text.Add(_detailMeta);
            text.Add(_detailEffect);
            text.Add(_detailWhy);
            detail.Add(text);
            _start = Ui.Button("Start research", StartSelected, "btn--primary");
            detail.Add(_start);
            Root.Add(detail);

            Visible = false;
        }

        private ResearchState Research => Game.Company.Research;

        public override void Refresh()
        {
            if (!Visible) return;
            var research = Research;
            var company = Game.Company;
            var now = Game.Clock.NowUtc;

            string home = research.HomeBranch.HasValue
                ? $"  \u00b7  {TechTree.BranchName(research.HomeBranch.Value)} research costs {100 - ResearchState.HomeBranchDiscount * 100:0}% less"
                : "";
            Ui.SetText(_subtitle, $"{research.Science:N0} science  \u00b7  {company.FocusInfo.Name}{home}. " +
                                  "Science comes from your team every month and from every launch.");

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

            if (research != _builtFor || research.Version != _builtVersion || _selected != _builtSelection) Build(research);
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
                ? (slots == 1 ? "No research running. Pick a node below." : $"No research running. You can run {slots} projects side by side.")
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

        private void Build(ResearchState research)
        {
            _builtFor = research;
            _builtVersion = research.Version;
            if (_selected == null) _selected = research.Active ?? TechTree.All.FirstOrDefault(research.IsAvailable);
            _builtSelection = _selected;
            _tree.Clear();

            var header = Ui.Row("research-row");
            header.Add(Ui.Element("research-era-gutter"));
            foreach (TechBranch branch in Enum.GetValues(typeof(TechBranch)))
            {
                var cell = Ui.Element("research-cell");
                cell.Add(Ui.Label(TechTree.BranchName(branch).ToUpperInvariant(), "section", "research-branch"));
                header.Add(cell);
            }
            _tree.Add(header);

            for (int era = 1; era <= 3; era++)
            {
                var row = Ui.Row("research-row", "research-era");
                var gutter = Ui.Element("research-era-gutter");
                gutter.Add(Ui.Label(era.ToString(), "research-era-number"));
                gutter.Add(Ui.Label(TechTree.EraName(era), "research-era-name"));
                row.Add(gutter);
                foreach (TechBranch branch in Enum.GetValues(typeof(TechBranch)))
                {
                    var cell = Ui.Element("research-cell");
                    foreach (var node in TechTree.All.Where(n => n.Branch == branch && n.Era == era)) cell.Add(NodeCard(research, node));
                    row.Add(cell);
                }
                _tree.Add(row);
            }

            RefreshDetail(research);
        }

        private VisualElement NodeCard(ResearchState research, TechNode node)
        {
            var card = Ui.Button("", () => _selected = node, "tech-node");
            card.text = "";
            card.Add(Ui.Label(node.Name, "tech-node-name"));
            string meta;
            if (research.Knows(node.Id)) meta = "Known";
            else if (research.IsResearching(node)) meta = $"Researching \u00b7 {research.ProjectFor(node).Progress(Game.Clock.NowUtc) * 100:0}%";
            else meta = $"{research.CostOf(node):N0} science  \u00b7  {Months(research.MonthsFor(node))}";
            card.Add(Ui.Label(meta, "tech-node-meta"));

            Ui.SetClass(card, "tech-node--known", research.Knows(node.Id));
            Ui.SetClass(card, "tech-node--active", research.IsResearching(node));
            Ui.SetClass(card, "tech-node--available", research.IsAvailable(node) && !research.IsResearching(node));
            Ui.SetClass(card, "tech-node--locked", !research.Knows(node.Id) && !research.IsAvailable(node));
            Ui.SetClass(card, "tech-node--future", node.IsFuture);
            Ui.SetClass(card, "tech-node--selected", node == _selected);
            return card;
        }

        private void RefreshDetail(ResearchState research)
        {
            var node = _selected;
            if (node == null)
            {
                Ui.SetText(_detailName, "");
                Ui.SetText(_detailMeta, "");
                Ui.SetText(_detailEffect, "");
                Ui.Show(_detailWhy, false);
                Ui.Show(_start, false);
                return;
            }

            Ui.SetText(_detailName, node.Name);
            string needs = node.Requires.Count == 0 ? "no prerequisites" : "needs " + string.Join(", ", node.Requires.Select(r => TechTree.Get(r).Name));
            Ui.SetText(_detailMeta, $"{TechTree.BranchName(node.Branch)}  \u00b7  {TechTree.EraName(node.Era)}  \u00b7  " +
                                    $"{research.CostOf(node):N0} science, {Months(research.MonthsFor(node))}  \u00b7  {needs}");
            Ui.SetText(_detailEffect, node.IsFuture ? node.Effect.Substring("Later:".Length).Trim() + " (This part of the game comes later.)" : node.Effect);

            string why = research.WhyNot(node);
            bool known = research.Knows(node.Id) || research.IsResearching(node);
            Ui.SetText(_detailWhy, why ?? "");
            Ui.Show(_detailWhy, why != null && !known);
            Ui.Show(_start, !known);
            _start.SetEnabled(why == null);
        }

        private void StartSelected()
        {
            if (_selected == null || Research.WhyNot(_selected) != null) return;
            Research.Start(_selected, Game.Clock.NowUtc);
        }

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
