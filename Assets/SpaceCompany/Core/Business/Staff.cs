using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    /// <summary>A key job in the company: an engineering lead for a branch of research, a chief, or one of the astronauts.</summary>
    public enum StaffPost
    {
        PropulsionLead,
        StructuresLead,
        GuidanceLead,
        SatellitesLead,
        PayloadsLead,
        HumanFlightLead,
        OperationsChief,
        FinanceChief,
        SalesChief,
        Astronaut,
    }

    /// <summary>What each key job is called, what it does, and what people in it are paid.</summary>
    public static class StaffPosts
    {
        /// <summary>Astronauts the company can employ at once.</summary>
        public const int MaxAstronauts = 6;

        /// <summary>The jobs one person holds: every post but astronaut.</summary>
        public static IReadOnlyList<StaffPost> Leads { get; } = new[]
        {
            StaffPost.PropulsionLead, StaffPost.StructuresLead, StaffPost.GuidanceLead, StaffPost.SatellitesLead, StaffPost.PayloadsLead,
            StaffPost.HumanFlightLead, StaffPost.OperationsChief, StaffPost.FinanceChief, StaffPost.SalesChief,
        };

        public static bool IsEngineer(StaffPost post) => Branch(post) != null;
        public static bool IsChief(StaffPost post) => post == StaffPost.OperationsChief || post == StaffPost.FinanceChief || post == StaffPost.SalesChief;

        public static string Title(StaffPost post)
        {
            switch (post)
            {
                case StaffPost.PropulsionLead: return "Head of propulsion";
                case StaffPost.StructuresLead: return "Head of structures";
                case StaffPost.GuidanceLead: return "Head of guidance";
                case StaffPost.SatellitesLead: return "Head of satellites";
                case StaffPost.PayloadsLead: return "Head of payloads";
                case StaffPost.HumanFlightLead: return "Head of human flight";
                case StaffPost.OperationsChief: return "Chief operating officer";
                case StaffPost.FinanceChief: return "Chief financial officer";
                case StaffPost.SalesChief: return "Head of sales";
                default: return "Astronaut";
            }
        }

        /// <summary>The research branch an engineering lead speeds up, or null.</summary>
        public static TechBranch? Branch(StaffPost post)
        {
            switch (post)
            {
                case StaffPost.PropulsionLead: return TechBranch.Propulsion;
                case StaffPost.StructuresLead: return TechBranch.Structures;
                case StaffPost.GuidanceLead: return TechBranch.Guidance;
                case StaffPost.SatellitesLead: return TechBranch.Satellites;
                case StaffPost.PayloadsLead: return TechBranch.Payloads;
                case StaffPost.HumanFlightLead: return TechBranch.HumanFlight;
                default: return null;
            }
        }

        public static StaffPost? LeadFor(TechBranch branch) => Leads.Where(p => Branch(p) == branch).Select(p => (StaffPost?)p).FirstOrDefault();

        /// <summary>Research in an engineering lead's branch finishes up to this much sooner (at skill 10).</summary>
        public const double ResearchSpeedUp = 0.25;

        /// <summary>What someone in the post does for the company at a skill (1 to 10), in a sentence.</summary>
        public static string Effect(StaffPost post, double skill)
        {
            double s = skill / 10;
            string research = Branch(post) is TechBranch b ? $"{TechTreeBranchName(b)} research {ResearchSpeedUp * s * 100:0}% faster" : null;
            switch (post)
            {
                case StaffPost.PropulsionLead: return $"{research}; launch failures {10 * s:0}% rarer";
                case StaffPost.StructuresLead: return $"{research}; rockets {8 * s:0}% cheaper to build";
                case StaffPost.GuidanceLead: return $"{research}; launch failures {15 * s:0}% rarer";
                case StaffPost.SatellitesLead: return $"{research}; satellites {10 * s:0}% cheaper and built {25 * s:0}% faster";
                case StaffPost.PayloadsLead: return $"{research}; imaging income and network capacity {10 * s:0}% higher";
                case StaffPost.HumanFlightLead: return $"{research}; {30 * s:0}% fewer crews lost when a launch fails";
                case StaffPost.OperationsChief: return $"Facility upkeep {20 * s:0}% lower";
                case StaffPost.FinanceChief: return $"Loans {1.5 * s:0.0} points cheaper; investors value the company {10 * s:0}% higher";
                case StaffPost.SalesChief: return $"Wins contracts as if your reputation were {12 * s:0} higher; {20 * s:0}% more people sign up for crewed flights";
                default: return $"Commands crewed orbital flights; a skilled commander adds reputation on every flight";
            }
        }

        private static string TechTreeBranchName(TechBranch branch)
        {
            switch (branch)
            {
                case TechBranch.HumanFlight: return "Human flight";
                default: return branch.ToString();
            }
        }

        /// <summary>What someone of this skill expects to be paid each month, with their team (millions).</summary>
        public static double MarketSalary(StaffPost post, double skill) =>
            Math.Round(post == StaffPost.Astronaut ? 0.015 + 0.006 * skill : 0.02 + 0.01 * skill, 3);
    }

    /// <summary>A named person in a key job: their skill grows with the years, and so do their expectations.</summary>
    public sealed class StaffMember
    {
        public StaffMember(int id, string name, string country, StaffPost post, double skill, double salaryMillions)
        {
            Id = id;
            Name = name;
            Country = country;
            Post = post;
            Skill = skill;
            SalaryMillions = salaryMillions;
        }

        public int Id { get; }
        public string Name { get; }
        public string Country { get; }
        public StaffPost Post { get; }

        /// <summary>1 to 10.</summary>
        public double Skill { get; internal set; }

        /// <summary>What the company pays them each month (millions).</summary>
        public double SalaryMillions { get; internal set; }

        public DateTime HiredUtc { get; internal set; }

        /// <summary>Astronauts: crewed flights they have commanded.</summary>
        public int Flights { get; internal set; }

        /// <summary>Months in a row they've been paid well under what others would pay them.</summary>
        public int MonthsUnderpaid { get; internal set; }

        public string Title => StaffPosts.Title(Post);
        public double MarketSalaryMillions => StaffPosts.MarketSalary(Post, Skill);

        /// <summary>True when they're paid well under what someone of their skill gets elsewhere: they may leave.</summary>
        public bool WantsRaise => SalaryMillions < MarketSalaryMillions * Company.UnderpaidShare;

        /// <summary>Skill as a share of the best: 0.1 to 1.</summary>
        public double Share => Math.Max(0, Math.Min(1, Skill / 10));

        public string Effect => StaffPosts.Effect(Post, Skill);
    }

    /// <summary>
    /// Key staff: named people in the jobs that matter. An engineering lead for each branch of research speeds it up and
    /// brings a strength (rarer failures, cheaper rockets or satellites); three chiefs run operations, finance and sales; and
    /// astronauts command crewed orbital flights. Everyone grows more skilled with time (astronauts with each flight), expects
    /// to be paid for it, and may leave for a rival if they aren't.
    /// </summary>
    public sealed partial class Company
    {
        /// <summary>Staff paid under this share of their market salary want a raise.</summary>
        public const double UnderpaidShare = 0.85;

        /// <summary>Hiring costs this many months of salary (a signing bonus); letting someone go, <see cref="SeveranceMonths"/>.</summary>
        public const int SigningMonths = 2, SeveranceMonths = 3;

        /// <summary>Candidates on offer at a time; a new list every quarter.</summary>
        public const int CandidateCount = 8;

        private readonly List<StaffMember> _staff = new List<StaffMember>();
        private readonly List<StaffMember> _candidates = new List<StaffMember>();
        private RecurringItem _staffSalaries;
        private int _nextStaffId = 1;
        private DateTime? _candidatesUtc;
        private DateTime? _staffMonthUtc;

        /// <summary>When the game started: it decides where candidates come from and, in a historical game, when technology is invented.</summary>
        public GameEra Era { get; set; } = GameEra.Modern;

        public IReadOnlyList<StaffMember> Staff => _staff;
        public IReadOnlyList<StaffMember> Candidates => _candidates;
        public IEnumerable<StaffMember> Astronauts => _staff.Where(s => s.Post == StaffPost.Astronaut);

        /// <summary>Goes up when someone is hired, leaves, gets a raise or the candidates change.</summary>
        public int StaffVersion { get; private set; }

        /// <summary>Raised when someone leaves on their own (poached, or lost on a flight): who, and why.</summary>
        public event Action<StaffMember, string> StaffLeft;

        /// <summary>Raised the month someone first feels underpaid: they'll leave within months unless they get a raise.</summary>
        public event Action<StaffMember> StaffWantsRaise;

        /// <summary>When the candidate list is next refreshed.</summary>
        public DateTime? NextCandidatesUtc => _candidatesUtc?.AddMonths(3);

        /// <summary>The person in a lead post, or null if it's empty.</summary>
        public StaffMember InPost(StaffPost post) => post == StaffPost.Astronaut ? null : _staff.FirstOrDefault(s => s.Post == post);

        /// <summary>Monthly pay of all key staff (millions).</summary>
        public double StaffSalariesMillions => _staff.Sum(s => s.SalaryMillions);

        /// <summary>Why this candidate can't be hired, or null.</summary>
        public string HireProblem(StaffMember candidate)
        {
            if (candidate == null || !_candidates.Contains(candidate)) return "They're no longer looking.";
            if (candidate.Post == StaffPost.Astronaut)
            {
                if (Astronauts.Count() >= StaffPosts.MaxAstronauts) return $"Your astronaut corps is full ({StaffPosts.MaxAstronauts}).";
            }
            else if (InPost(candidate.Post) is StaffMember current)
            {
                return $"{current.Name} is your {candidate.Title.ToLowerInvariant()}. Let them go first to hire someone else.";
            }
            if (!CanAfford(candidate.SalaryMillions * SigningMonths)) return "Not enough cash for the signing bonus.";
            return null;
        }

        /// <summary>Hires a candidate: a signing bonus now, and their salary every month.</summary>
        public void Hire(StaffMember candidate, DateTime nowUtc)
        {
            string problem = HireProblem(candidate);
            if (problem != null) throw new InvalidOperationException(problem);
            Advance(nowUtc);
            Spend(candidate.SalaryMillions * SigningMonths, LedgerCategory.StaffAndFacilities, $"Signing bonus: {candidate.Name}");
            _candidates.Remove(candidate);
            candidate.HiredUtc = nowUtc;
            _staff.Add(candidate);
            StaffChanged();
        }

        /// <summary>Lets someone go, with severance pay.</summary>
        public void LetGo(StaffMember member, DateTime nowUtc)
        {
            if (member == null || !_staff.Contains(member)) return;
            Advance(nowUtc);
            Spend(member.SalaryMillions * SeveranceMonths, LedgerCategory.StaffAndFacilities, $"Severance: {member.Name}");
            _staff.Remove(member);
            StaffChanged();
        }

        /// <summary>Pays someone what they'd get elsewhere.</summary>
        public void GiveRaise(StaffMember member)
        {
            if (member == null || !_staff.Contains(member)) return;
            member.SalaryMillions = Math.Max(member.SalaryMillions, member.MarketSalaryMillions);
            member.MonthsUnderpaid = 0;
            StaffChanged();
        }

        /// <summary>Someone leaves for good: a lost crew, or poached by a rival.</summary>
        internal void LoseStaff(StaffMember member, string reason)
        {
            if (member == null || !_staff.Remove(member)) return;
            StaffChanged();
            StaffLeft?.Invoke(member, reason);
        }

        private void StaffChanged()
        {
            if (_staffSalaries == null)
            {
                _staffSalaries = Finances.Recurring.FirstOrDefault(r => r.Name == "Key staff") ?? new RecurringItem("Key staff", LedgerCategory.StaffAndFacilities, 0);
                if (!Finances.Recurring.Contains(_staffSalaries)) Finances.AddRecurring(_staffSalaries);
            }
            Finances.SetRecurringAmount(_staffSalaries, Math.Round(StaffSalariesMillions, 4));
            ApplyStaffEffects();
            StaffVersion++;
        }

        /// <summary>Monthly: people grow more skilled, the underpaid think about leaving, and every quarter there are new candidates.</summary>
        private void AdvanceStaff(DateTime nowUtc)
        {
            if (_candidatesUtc == null || nowUtc >= _candidatesUtc.Value.AddMonths(3) || _candidates.Count == 0 && nowUtc >= _candidatesUtc.Value.AddMonths(1))
                RefreshCandidates(nowUtc);
            var month = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            if (_staffMonthUtc == null)
            {
                _staffMonthUtc = month;
                return;
            }
            while (_staffMonthUtc < month)
            {
                _staffMonthUtc = _staffMonthUtc.Value.AddMonths(1);
                StaffMonth(_staffMonthUtc.Value);
            }
        }

        private void StaffMonth(DateTime monthUtc)
        {
            var rng = new Random(Finances.Seed ^ (monthUtc.Year * 100 + monthUtc.Month) ^ 0x57AFF);
            bool changed = false;
            foreach (var member in _staff.ToList())
            {
                // Experience: a lead whose branch is being researched learns twice as fast.
                double growth = member.Post == StaffPost.Astronaut ? 0.01 : 0.03;
                if (StaffPosts.Branch(member.Post) is TechBranch b && Research.Projects.Any(p => p.Node.Branch == b)) growth *= 2;
                double before = member.Skill;
                member.Skill = Math.Min(10, member.Skill + growth);
                if (Math.Floor(member.Skill * 10) != Math.Floor(before * 10)) changed = true;

                if (member.WantsRaise)
                {
                    member.MonthsUnderpaid++;
                    if (member.MonthsUnderpaid == 1)
                    {
                        StaffWantsRaise?.Invoke(member);
                        changed = true;
                    }
                    // After three months underpaid, a rival may hire them away.
                    if (member.MonthsUnderpaid >= 3 && rng.NextDouble() < 0.2)
                    {
                        LoseStaff(member, $"left for a rival that pays {Format(member.MarketSalaryMillions)} a month");
                        continue;
                    }
                }
                else member.MonthsUnderpaid = 0;
            }
            if (changed)
            {
                ApplyStaffEffects();
                StaffVersion++;
            }
        }

        private static string Format(double millions) => millions >= 1 ? $"${millions:0.00}M" : $"${millions * 1000:0}k";

        /// <summary>A fresh list of people looking for a job, mostly for the posts that are empty.</summary>
        public void RefreshCandidates(DateTime nowUtc)
        {
            _candidatesUtc = nowUtc;
            _candidates.Clear();
            var rng = new Random(Finances.Seed ^ (nowUtc.Year * 1000 + nowUtc.DayOfYear) ^ 0xCA4D);
            var open = StaffPosts.Leads.Where(p => InPost(p) == null).ToList();
            bool crew = Research.Knows(Tech.SuborbitalCapsule) || Research.Knows(Tech.CrewCapsule) || Era == GameEra.SpaceRace;
            for (int i = 0; i < CandidateCount; i++)
            {
                StaffPost post;
                double roll = rng.NextDouble();
                if (crew && roll < 0.18) post = StaffPost.Astronaut;
                else if (open.Count > 0 && roll < 0.8) post = open[rng.Next(open.Count)];
                else post = StaffPosts.Leads[rng.Next(StaffPosts.Leads.Count)];
                _candidates.Add(NewPerson(post, rng, CandidateSkill(rng)));
            }
            _candidates.Sort((a, b) => a.Post == b.Post ? b.Skill.CompareTo(a.Skill) : a.Post.CompareTo(b.Post));
            StaffVersion++;
        }

        /// <summary>Most candidates are middling; a few are excellent.</summary>
        private static double CandidateSkill(Random rng) => Math.Round(Math.Min(9.5, 2 + 7.5 * Math.Pow(rng.NextDouble(), 1.7)), 1);

        private StaffMember NewPerson(StaffPost post, Random rng, double skill)
        {
            string country = StaffNames.PickCountry(rng, Profile?.HqCountry, Era);
            string name = StaffNames.Name(country, rng);
            // Some ask a little more than the going rate, some a little less.
            double salary = Math.Round(StaffPosts.MarketSalary(post, skill) * (0.9 + 0.25 * rng.NextDouble()), 3);
            return new StaffMember(_nextStaffId++, name, country, post, skill, salary);
        }

        /// <summary>
        /// A company's first key people, given to it when the game starts: a new company has one lead for its home branch; a real
        /// company has a full team of experienced people (all fictional).
        /// </summary>
        public void HireStartingStaff(DateTime nowUtc, bool established)
        {
            var rng = new Random(Finances.Seed ^ 0x5741);
            var posts = new List<StaffPost>();
            if (established)
            {
                posts.AddRange(new[] { StaffPost.PropulsionLead, StaffPost.StructuresLead, StaffPost.GuidanceLead, StaffPost.OperationsChief, StaffPost.FinanceChief, StaffPost.SalesChief });
            }
            else if (FocusInfo.HomeBranch is TechBranch home && StaffPosts.LeadFor(home) is StaffPost lead)
            {
                posts.Add(lead);
            }
            foreach (var post in posts)
            {
                var person = NewPerson(post, rng, established ? Math.Round(6 + 2 * rng.NextDouble(), 1) : 4);
                person.SalaryMillions = person.MarketSalaryMillions;
                person.HiredUtc = nowUtc;
                _staff.Add(person);
            }
            if (posts.Count > 0) StaffChanged();
            RefreshCandidates(nowUtc);
        }

        /// <summary>Puts key staff back as they were saved.</summary>
        internal void RestoreStaff(IEnumerable<StaffMember> staff, IEnumerable<StaffMember> candidates, DateTime? candidatesUtc, DateTime? monthUtc)
        {
            _staff.Clear();
            _candidates.Clear();
            _staff.AddRange(staff);
            _candidates.AddRange(candidates);
            _candidatesUtc = candidatesUtc;
            _staffMonthUtc = monthUtc;
            _nextStaffId = _staff.Concat(_candidates).Select(s => s.Id).DefaultIfEmpty(0).Max() + 1;
            if (_staff.Count > 0 || Finances.Recurring.Any(r => r.Name == "Key staff")) StaffChanged();
            else StaffVersion++;
        }

        internal DateTime? CandidatesUtc => _candidatesUtc;
        internal DateTime? StaffMonthUtc => _staffMonthUtc;

        // ----- What they do -----------------------------------------------------------------------------

        private double Lead(StaffPost post) => InPost(post)?.Share ?? 0;

        /// <summary>Research time in a branch is multiplied by this (its lead makes it faster).</summary>
        public double StaffResearchFactor(TechBranch branch) =>
            StaffPosts.LeadFor(branch) is StaffPost post ? 1 - StaffPosts.ResearchSpeedUp * Lead(post) : 1;

        /// <summary>Launch failure chances are multiplied by this (heads of propulsion and guidance).</summary>
        public double StaffFailureFactor => (1 - 0.10 * Lead(StaffPost.PropulsionLead)) * (1 - 0.15 * Lead(StaffPost.GuidanceLead));

        /// <summary>Building the company's own rockets costs this share (head of structures).</summary>
        public double StaffRocketCostFactor => 1 - 0.08 * Lead(StaffPost.StructuresLead);

        /// <summary>Building satellites costs this share (head of satellites).</summary>
        public double StaffSatelliteCostFactor => 1 - 0.10 * Lead(StaffPost.SatellitesLead);

        /// <summary>The satellite factory's lines work this much faster (head of satellites).</summary>
        public double StaffProductionSpeed => 1 + 0.25 * Lead(StaffPost.SatellitesLead);

        /// <summary>Imaging income and network capacity are multiplied by this (head of payloads).</summary>
        public double StaffPayloadFactor => 1 + 0.10 * Lead(StaffPost.PayloadsLead);

        /// <summary>When a crewed launch fails, the chance the crew is lost is multiplied by this (head of human flight).</summary>
        public double StaffCrewSafetyFactor => 1 - 0.30 * Lead(StaffPost.HumanFlightLead);

        /// <summary>Contract bids are judged as if the company's reputation were this much higher (head of sales).</summary>
        public double SalesReputationBonus => 12 * Lead(StaffPost.SalesChief);

        /// <summary>Sign-ups for crewed flights are multiplied by this (head of sales).</summary>
        public double StaffCrewDemandFactor => 1 + 0.20 * Lead(StaffPost.SalesChief);

        /// <summary>The head of satellites' discount, for the list of what makes satellites cheaper.</summary>
        internal IEnumerable<(string Name, double Factor)> StaffSatelliteDiscounts()
        {
            var lead = InPost(StaffPost.SatellitesLead);
            if (lead != null) yield return ($"{lead.Name}, head of satellites", StaffSatelliteCostFactor);
        }

        /// <summary>The commander for the next crewed orbital flight: the most skilled astronaut, or null.</summary>
        public StaffMember Commander => Astronauts.OrderByDescending(a => a.Skill).FirstOrDefault();

        /// <summary>A commander flew: they learn from it.</summary>
        internal void CommanderFlew(StaffMember commander)
        {
            if (commander == null || !_staff.Contains(commander)) return;
            commander.Flights++;
            commander.Skill = Math.Min(10, commander.Skill + 0.4);
            StaffVersion++;
        }

        /// <summary>Puts the chiefs' effects where they apply: upkeep, loans and investors.</summary>
        private void ApplyStaffEffects()
        {
            Facilities.UpkeepMultiplier = 1 - 0.20 * Lead(StaffPost.OperationsChief);
            Finances.RateDiscountPercent = Math.Round(1.5 * Lead(StaffPost.FinanceChief), 2);
            Finances.ConfidenceFactor = 1 + 0.10 * Lead(StaffPost.FinanceChief);
        }
    }

    /// <summary>Made-up names for staff, by country.</summary>
    public static class StaffNames
    {
        private static readonly Dictionary<string, (string[] first, string[] last)> Names = new Dictionary<string, (string[], string[])>
        {
            ["United States"] = (new[] { "James", "Mary", "Robert", "Linda", "Michael", "Dorothy", "David", "Karen", "Thomas", "Nancy", "Marcus", "Grace", "Tyrone", "Rosa", "Kevin", "Alicia" },
                new[] { "Harper", "Whitfield", "Coleman", "Brennan", "Okafor", "Delgado", "Hayes", "Lindqvist", "Marsh", "Sutton", "Reyes", "Kowalski", "Barnes", "Ellison", "Tran", "Fischer" }),
            ["United Kingdom"] = (new[] { "Oliver", "Margaret", "Henry", "Eleanor", "Arthur", "Joan", "Rajesh", "Fiona", "Callum", "Imogen", "George", "Hannah" },
                new[] { "Ashworth", "Pennington", "Clarke", "Hollis", "Fairbairn", "Patel", "Doyle", "Whitmore", "Ransome", "Kerr", "Lowther", "Booth" }),
            ["Canada"] = (new[] { "Liam", "Chloé", "Noah", "Émilie", "Ethan", "Mei", "Jacob", "Simone", "Owen", "Avery" },
                new[] { "Tremblay", "Gagnon", "MacLeod", "Roy", "Fraser", "Bouchard", "Chen", "Lavoie", "Campbell", "Singh" }),
            ["France"] = (new[] { "Jean", "Hélène", "Pierre", "Claire", "Luc", "Margaux", "Antoine", "Sophie", "Yves", "Camille" },
                new[] { "Moreau", "Laurent", "Fournier", "Girard", "Bonnet", "Lefèvre", "Mercier", "Rousseau", "Dubois", "Chevalier" }),
            ["Germany"] = (new[] { "Klaus", "Ingrid", "Stefan", "Petra", "Jürgen", "Ursula", "Lukas", "Anja", "Matthias", "Leonie" },
                new[] { "Hartmann", "Becker", "Krüger", "Vogel", "Schreiber", "Neumann", "Zimmer", "Brandt", "Lehmann", "Seidel" }),
            ["Italy"] = (new[] { "Marco", "Giulia", "Paolo", "Chiara", "Luca", "Francesca", "Andrea", "Elena", "Matteo", "Silvia" },
                new[] { "Bianchi", "Ferraro", "Colombo", "Ricci", "Moretti", "Gallo", "Conti", "Marino", "Greco", "Bruno" }),
            ["Japan"] = (new[] { "Hiroshi", "Yuki", "Takeshi", "Aiko", "Kenji", "Haruka", "Satoshi", "Emi", "Daichi", "Naomi" },
                new[] { "Tanaka", "Watanabe", "Nakamura", "Kobayashi", "Yamamoto", "Saito", "Fujita", "Inoue", "Mori", "Ishikawa" }),
            ["India"] = (new[] { "Arjun", "Priya", "Vikram", "Ananya", "Rohan", "Kavya", "Sanjay", "Meera", "Aditya", "Lakshmi" },
                new[] { "Sharma", "Iyer", "Reddy", "Nair", "Banerjee", "Kulkarni", "Menon", "Rao", "Chatterjee", "Pillai" }),
            ["Sweden"] = (new[] { "Erik", "Astrid", "Lars", "Ingrid", "Nils", "Maja", "Olof", "Freja" },
                new[] { "Lindgren", "Bergström", "Holm", "Sandberg", "Nyström", "Ekdahl", "Forsberg", "Åberg" }),
            ["Netherlands"] = (new[] { "Daan", "Sanne", "Joost", "Femke", "Pieter", "Lotte", "Bram", "Anouk" },
                new[] { "de Vries", "Jansen", "Bakker", "Visser", "Smit", "van Dijk", "Mulder", "de Boer" }),
            ["Australia"] = (new[] { "Jack", "Charlotte", "Lachlan", "Matilda", "Riley", "Isla", "Cooper", "Zara" },
                new[] { "Mitchell", "O'Connor", "Thornton", "Walsh", "Nguyen", "Hargreaves", "Byrne", "Kelly" }),
            ["Brazil"] = (new[] { "João", "Ana", "Rafael", "Beatriz", "Gustavo", "Larissa", "Thiago", "Camila" },
                new[] { "Silva", "Oliveira", "Santos", "Pereira", "Almeida", "Carvalho", "Costa", "Ribeiro" }),
            ["South Korea"] = (new[] { "Min-jun", "Seo-yeon", "Ji-ho", "Ha-eun", "Do-yun", "Ji-woo" },
                new[] { "Kim", "Lee", "Park", "Choi", "Jung", "Kang" }),
            ["Spain"] = (new[] { "Javier", "Lucía", "Carlos", "Marta", "Pablo", "Elena" },
                new[] { "García", "Fernández", "Ruiz", "Navarro", "Ortega", "Castillo" }),
            ["Poland"] = (new[] { "Piotr", "Agnieszka", "Tomasz", "Katarzyna", "Marek", "Zofia" },
                new[] { "Nowak", "Wiśniewski", "Zieliński", "Kamińska", "Lewandowski", "Wójcik" }),
            ["Norway"] = (new[] { "Henrik", "Ingeborg", "Sindre", "Solveig", "Magnus", "Ragnhild" },
                new[] { "Haugen", "Dahl", "Solberg", "Berg", "Strand", "Lie" }),
            ["Nigeria"] = (new[] { "Chinedu", "Ngozi", "Tunde", "Amaka", "Emeka", "Funmi" },
                new[] { "Adeyemi", "Okonkwo", "Balogun", "Eze", "Nwosu", "Abiodun" }),
            ["Mexico"] = (new[] { "Alejandro", "Valeria", "Diego", "Ximena", "Emilio", "Renata" },
                new[] { "Hernández", "López", "Ramírez", "Torres", "Vargas", "Morales" }),
        };

        /// <summary>Countries people came from in the 1960s and 70s (the modern day draws on all of them).</summary>
        private static readonly string[] EarlyCountries =
            { "United States", "United States", "United Kingdom", "France", "Germany", "Italy", "Canada", "Netherlands", "Sweden", "Japan", "Australia", "India" };

        public static IEnumerable<string> Countries => Names.Keys;

        /// <summary>A country for a candidate: often the company's own, otherwise anywhere with a space industry at the time.</summary>
        public static string PickCountry(Random rng, string homeCountry, GameEra era)
        {
            if (homeCountry != null && Names.ContainsKey(homeCountry) && rng.NextDouble() < 0.4) return homeCountry;
            if (era == GameEra.SpaceRace) return EarlyCountries[rng.Next(EarlyCountries.Length)];
            var all = Names.Keys.ToList();
            return all[rng.Next(all.Count)];
        }

        public static string Name(string country, Random rng)
        {
            if (!Names.TryGetValue(country ?? "", out var names)) names = Names["United States"];
            return $"{names.first[rng.Next(names.first.Length)]} {names.last[rng.Next(names.last.Length)]}";
        }
    }
}
