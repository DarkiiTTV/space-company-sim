using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceCompany.Core.Research
{
    /// <summary>How big the research team is: more people make more science and cost more salary.</summary>
    public enum ResearchTeam
    {
        None,
        Small,
        Medium,
        Large,
    }

    public static class ResearchTeamInfo
    {
        public static double SciencePerMonth(ResearchTeam team)
        {
            switch (team)
            {
                case ResearchTeam.Small: return 6;
                case ResearchTeam.Medium: return 15;
                case ResearchTeam.Large: return 30;
                default: return 0;
            }
        }

        /// <summary>Science a month from an R&D programmes budget ($M a month): each doubling adds the same amount.</summary>
        public static double ScienceFromBudget(double monthlyMillions) =>
            monthlyMillions <= 0 ? 0 : 4 * System.Math.Log(1 + monthlyMillions / 2, 2);

        public static double CostPerMonthMillions(ResearchTeam team)
        {
            switch (team)
            {
                case ResearchTeam.Small: return 0.4;
                case ResearchTeam.Medium: return 1.0;
                case ResearchTeam.Large: return 2.2;
                default: return 0;
            }
        }

        public static string Label(ResearchTeam team)
        {
            switch (team)
            {
                case ResearchTeam.Small: return "Small team";
                case ResearchTeam.Medium: return "Medium team";
                case ResearchTeam.Large: return "Large team";
                default: return "No team";
            }
        }
    }

    /// <summary>One research project under way.</summary>
    public sealed class ResearchProject
    {
        internal ResearchProject(TechNode node, DateTime startUtc, DateTime endUtc)
        {
            Node = node;
            StartUtc = startUtc;
            EndUtc = endUtc;
        }

        public TechNode Node { get; }
        public DateTime StartUtc { get; }
        public DateTime EndUtc { get; }

        /// <summary>0 to 1.</summary>
        public double Progress(DateTime nowUtc)
        {
            double total = (EndUtc - StartUtc).TotalSeconds;
            return total <= 0 ? 1 : System.Math.Max(0, System.Math.Min(1, (nowUtc - StartUtc).TotalSeconds / total));
        }
    }

    /// <summary>
    /// What the company knows, its science points, and the projects it is researching. A node costs science up front and
    /// then takes time. The team runs one project at a time; project wings in the lab let it run more side by side, and
    /// test labs make a field's projects shorter.
    /// </summary>
    public sealed class ResearchState
    {
        private readonly HashSet<string> _known = new HashSet<string>();
        private readonly List<ResearchProject> _projects = new List<ResearchProject>();

        public ResearchState(IEnumerable<string> known = null, double science = 0)
        {
            if (known != null)
            {
                foreach (var id in known) Learn(id);
            }
            Science = science;
        }

        public double Science { get; private set; }
        public ResearchTeam Team { get; set; } = ResearchTeam.Small;

        /// <summary>A branch the company is good at: its nodes cost less science.</summary>
        public TechBranch? HomeBranch { get; set; }
        public const double HomeBranchDiscount = 0.75;

        /// <summary>How many projects can run at once (from the lab); one when not set.</summary>
        public Func<int> SlotsFrom { get; set; }

        /// <summary>Share of the usual time a branch's projects take (from the lab's test labs); 1 when not set.</summary>
        public Func<TechBranch, double> TimeFactor { get; set; }

        public int Slots => System.Math.Max(1, SlotsFrom?.Invoke() ?? 1);

        public IReadOnlyCollection<string> Known => _known;

        /// <summary>Projects under way, soonest done first.</summary>
        public IReadOnlyList<ResearchProject> Projects => _projects;

        /// <summary>The project that finishes first, or null.</summary>
        public TechNode Active => _projects.Count > 0 ? _projects[0].Node : null;
        public DateTime ActiveStartUtc => _projects.Count > 0 ? _projects[0].StartUtc : default;
        public DateTime ActiveEndUtc => _projects.Count > 0 ? _projects[0].EndUtc : default;

        public bool HasFreeSlot => _projects.Count < Slots;

        /// <summary>Goes up whenever anything changes, so views know when to redraw.</summary>
        public int Version { get; private set; }

        /// <summary>Raised when a node finishes.</summary>
        public event Action<TechNode> Completed;

        public bool Knows(string id) => _known.Contains(id);

        public bool KnowsAll(IEnumerable<string> ids) => ids.All(_known.Contains);

        public bool IsResearching(TechNode node) => _projects.Any(p => p.Node == node);

        public ResearchProject ProjectFor(TechNode node) => _projects.FirstOrDefault(p => p.Node == node);

        /// <summary>Learns a node straight away (starting knowledge, or a finished project).</summary>
        public void Learn(string id)
        {
            if (!TechTree.Exists(id)) throw new ArgumentException("Unknown tech: " + id, nameof(id));
            if (_known.Add(id)) Version++;
        }

        public void AddScience(double amount)
        {
            if (amount <= 0) return;
            Science += amount;
            Version++;
        }

        public double CostOf(TechNode node) =>
            System.Math.Round(node.ScienceCost * (HomeBranch == node.Branch ? HomeBranchDiscount : 1));

        /// <summary>How long a node takes with the lab as it is now, in months.</summary>
        public double MonthsFor(TechNode node) => node.Months * (TimeFactor?.Invoke(node.Branch) ?? 1);

        /// <summary>Why a node can't be started right now, or null if it can.</summary>
        public string WhyNot(TechNode node)
        {
            if (Knows(node.Id)) return "Already known.";
            if (IsResearching(node)) return "Being researched.";
            var missing = node.Requires.Where(r => !Knows(r)).Select(r => TechTree.Get(r).Name).ToList();
            if (missing.Count > 0) return "Needs " + string.Join(" and ", missing) + ".";
            if (!HasFreeSlot)
            {
                return Slots == 1
                    ? $"Your team is busy with {Active.Name}."
                    : $"All {Slots} project teams are busy. Add a project wing to the lab to run more.";
            }
            double cost = CostOf(node);
            if (Science < cost) return $"Needs {cost - Science:0} more science.";
            return null;
        }

        public bool IsAvailable(TechNode node) => !Knows(node.Id) && node.Requires.All(Knows);

        public void Start(TechNode node, DateTime nowUtc)
        {
            string why = WhyNot(node);
            if (why != null) throw new InvalidOperationException(why);
            Science -= CostOf(node);
            _projects.Add(new ResearchProject(node, nowUtc, EndOf(nowUtc, MonthsFor(node))));
            Sort();
            Version++;
        }

        /// <summary>Whole months by the calendar, and a part month as days.</summary>
        private static DateTime EndOf(DateTime start, double months)
        {
            int whole = (int)System.Math.Floor(months);
            double days = (months - whole) * 30.44;
            return start.AddMonths(whole).AddDays(days);
        }

        private void Sort() => _projects.Sort((a, b) => a.EndUtc.CompareTo(b.EndUtc));

        /// <summary>Stops a project (the first one when none is given). The science spent is lost.</summary>
        public void Cancel(TechNode node = null)
        {
            var project = node == null ? _projects.FirstOrDefault() : ProjectFor(node);
            if (project == null) return;
            _projects.Remove(project);
            Version++;
        }

        /// <summary>0 to 1 for the project that finishes first.</summary>
        public double Progress(DateTime nowUtc) => _projects.Count == 0 ? 0 : _projects[0].Progress(nowUtc);

        /// <summary>Puts research back as it was saved.</summary>
        internal void Restore(IEnumerable<string> known, double science, IEnumerable<(TechNode node, DateTime startUtc, DateTime endUtc)> projects)
        {
            _known.Clear();
            foreach (var id in known)
            {
                if (TechTree.Exists(id)) _known.Add(id);
            }
            Science = science;
            _projects.Clear();
            foreach (var (node, start, end) in projects)
            {
                if (node != null && !_known.Contains(node.Id) && _projects.All(p => p.Node != node)) _projects.Add(new ResearchProject(node, start, end));
            }
            Sort();
            Version++;
        }

        public void Advance(DateTime nowUtc)
        {
            while (_projects.Count > 0 && nowUtc >= _projects[0].EndUtc)
            {
                var done = _projects[0].Node;
                _projects.RemoveAt(0);
                Learn(done.Id);
                Version++;
                Completed?.Invoke(done);
            }
        }
    }
}
