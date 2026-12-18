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

    /// <summary>
    /// What the company knows, its science points, and the node it is researching. A node costs science up
    /// front and then takes time; one node at a time for now (more research slots come with a lab building).
    /// </summary>
    public sealed class ResearchState
    {
        private readonly HashSet<string> _known = new HashSet<string>();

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

        public IReadOnlyCollection<string> Known => _known;
        public TechNode Active { get; private set; }
        public DateTime ActiveStartUtc { get; private set; }
        public DateTime ActiveEndUtc { get; private set; }

        /// <summary>Goes up whenever anything changes, so views know when to redraw.</summary>
        public int Version { get; private set; }

        /// <summary>Raised when a node finishes.</summary>
        public event Action<TechNode> Completed;

        public bool Knows(string id) => _known.Contains(id);

        public bool KnowsAll(IEnumerable<string> ids) => ids.All(_known.Contains);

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

        /// <summary>Why a node can't be started right now, or null if it can.</summary>
        public string WhyNot(TechNode node)
        {
            if (Knows(node.Id)) return "Already known.";
            if (Active == node) return "Being researched.";
            var missing = node.Requires.Where(r => !Knows(r)).Select(r => TechTree.Get(r).Name).ToList();
            if (missing.Count > 0) return "Needs " + string.Join(" and ", missing) + ".";
            if (Active != null) return $"Your team is busy with {Active.Name}.";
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
            Active = node;
            ActiveStartUtc = nowUtc;
            ActiveEndUtc = nowUtc.AddMonths(node.Months);
            Version++;
        }

        /// <summary>Stops the current project. The science spent is lost.</summary>
        public void Cancel()
        {
            if (Active == null) return;
            Active = null;
            Version++;
        }

        /// <summary>0 to 1 for the active node.</summary>
        public double Progress(DateTime nowUtc)
        {
            if (Active == null) return 0;
            double total = (ActiveEndUtc - ActiveStartUtc).TotalSeconds;
            return total <= 0 ? 1 : System.Math.Max(0, System.Math.Min(1, (nowUtc - ActiveStartUtc).TotalSeconds / total));
        }

        /// <summary>Puts research back as it was saved.</summary>
        internal void Restore(IEnumerable<string> known, double science, TechNode active, DateTime activeStartUtc, DateTime activeEndUtc)
        {
            _known.Clear();
            foreach (var id in known)
            {
                if (TechTree.Exists(id)) _known.Add(id);
            }
            Science = science;
            Active = active;
            ActiveStartUtc = activeStartUtc;
            ActiveEndUtc = activeEndUtc;
            Version++;
        }

        public void Advance(DateTime nowUtc)
        {
            if (Active == null || nowUtc < ActiveEndUtc) return;
            var done = Active;
            Active = null;
            Learn(done.Id);
            Version++;
            Completed?.Invoke(done);
        }
    }
}
