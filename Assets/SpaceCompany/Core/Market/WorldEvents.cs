using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>What kind of thing happened in the world.</summary>
    public enum WorldEventKind
    {
        /// <summary>A government spends less on space: fewer and smaller contracts from it.</summary>
        BudgetCut,
        /// <summary>Governments race each other: their contracts pay more, and more of them are posted.</summary>
        SpaceRace,
        /// <summary>A failure grounds a company's rockets while investigators work.</summary>
        Grounding,
        /// <summary>A flaw in an engine maker's engines grounds every rocket that flies them.</summary>
        EngineDefect,
        /// <summary>A burst from the Sun knocks out satellites.</summary>
        SolarStorm,
        /// <summary>Investors love space: every company is worth more.</summary>
        InvestorBoom,
        /// <summary>Investors sour on space: every company is worth less.</summary>
        InvestorSlump,
        /// <summary>Parts are short: rockets and satellites cost more to build.</summary>
        SupplyShortage,
        /// <summary>History being made: news, with no effect of its own.</summary>
        News,
    }

    /// <summary>Something that happened in the world and changes the game for a while.</summary>
    public sealed class WorldEvent
    {
        public WorldEvent(int id, WorldEventKind kind, string title, string text, DateTime startUtc, DateTime endUtc)
        {
            Id = id;
            Kind = kind;
            Title = title;
            Text = text;
            StartUtc = startUtc;
            EndUtc = endUtc;
        }

        public int Id { get; }
        public WorldEventKind Kind { get; }
        public string Title { get; }
        public string Text { get; }
        public DateTime StartUtc { get; }

        /// <summary>When its effect ends (the same as the start for news).</summary>
        public DateTime EndUtc { get; internal set; }

        /// <summary>Budget events: the governments it affects.</summary>
        public IReadOnlyList<string> Countries { get; internal set; } = Array.Empty<string>();

        /// <summary>
        /// How strong it is: a budget's change (−0.3 is 30% less), investors' mood (+0.25), or how much more things cost (+0.15).
        /// For a solar storm, the share of unprotected satellites it knocked out.
        /// </summary>
        public double Strength { get; internal set; }

        /// <summary>Groundings: the company grounded (<see cref="ContractMarket.PlayerId"/> for the player); engine flaws: the engine maker.</summary>
        public string CompanyId { get; internal set; }

        /// <summary>Groundings: the rocket grounded, or null for all of the company's rockets.</summary>
        public string Rocket { get; internal set; }

        /// <summary>Scripted history: which entry it was, so it happens once.</summary>
        public string HistoryId { get; internal set; }

        /// <summary>True once its end has been announced.</summary>
        public bool Ended { get; internal set; }

        /// <summary>True if it changes something for the player (the news list highlights these).</summary>
        public bool AffectsPlayer { get; internal set; }

        public bool IsActive(DateTime nowUtc) => nowUtc >= StartUtc && nowUtc < EndUtc;

        /// <summary>Its effect in a few words, for lists.</summary>
        public string Effect
        {
            get
            {
                int p = (int)Math.Round(Math.Abs(Strength) * 100);
                string who = Countries.Count == 0 ? "" : string.Join(" and ", Countries);
                switch (Kind)
                {
                    case WorldEventKind.BudgetCut: return $"Contracts from {who}: fewer, budgets {p}% lower";
                    case WorldEventKind.SpaceRace: return $"Contracts from {who}: more, budgets {p}% higher";
                    case WorldEventKind.Grounding: return Rocket != null ? $"{Rocket} can't fly" : "Its rockets can't fly";
                    case WorldEventKind.EngineDefect: return "Rockets with these engines can't fly";
                    case WorldEventKind.SolarStorm: return $"Knocked out {Strength * 100:0.#}% of unprotected satellites";
                    case WorldEventKind.InvestorBoom: return $"Company values up {p}%";
                    case WorldEventKind.InvestorSlump: return $"Company values down {p}%";
                    case WorldEventKind.SupplyShortage: return $"Rockets and satellites cost {p}% more";
                    default: return "";
                }
            }
        }
    }

    /// <summary>
    /// The world doesn't stand still: governments cut or boost their space budgets, failures ground rockets, the Sun
    /// knocks out satellites, investors swing between love and gloom, parts run short. A few things happen each year,
    /// some by chance, some (in a historical game) on the dates they happened.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>Chance each month that something happens by chance.</summary>
        public const double EventChancePerMonth = 0.15;

        /// <summary>Chance a launch failure grounds the rocket while investigators work.</summary>
        public const double GroundingChance = 0.3;

        private readonly List<WorldEvent> _events = new List<WorldEvent>();
        private int _nextEventId = 1;
        private Random _eventRandom;

        private Random EventRandom => _eventRandom ??= new Random(_seed ^ 0x5EED17);

        /// <summary>Everything that has happened, oldest first.</summary>
        public IReadOnlyList<WorldEvent> Events => _events;

        /// <summary>Events in effect now.</summary>
        public IEnumerable<WorldEvent> ActiveEvents => _events.Where(e => e.Kind != WorldEventKind.News && e.IsActive(NowUtc));

        /// <summary>Goes up when something happens or ends.</summary>
        public int EventsVersion { get; private set; }

        public event Action<WorldEvent> WorldEventStarted;
        public event Action<WorldEvent> WorldEventEnded;

        // ----- Effects ------------------------------------------------------------------------------

        /// <summary>How a government's contract budgets are changed by cuts and races (1 = unchanged).</summary>
        public double GovernmentBudgetFactor(string country)
        {
            double f = 1;
            foreach (var e in ActiveEvents)
            {
                if ((e.Kind == WorldEventKind.BudgetCut || e.Kind == WorldEventKind.SpaceRace) && e.Countries.Contains(country)) f *= 1 + e.Strength;
            }
            return f;
        }

        /// <summary>How much more rockets and satellites cost to build right now (1 = normal).</summary>
        public double CostFactor => ActiveEvents.Where(e => e.Kind == WorldEventKind.SupplyShortage).Aggregate(1.0, (f, e) => f * (1 + e.Strength));

        /// <summary>Investors' mood: company values are multiplied by this (1 = normal).</summary>
        public double InvestorMood => ActiveEvents.Where(e => e.Kind == WorldEventKind.InvestorBoom || e.Kind == WorldEventKind.InvestorSlump)
            .Aggregate(1.0, (f, e) => f * (1 + e.Strength));

        /// <summary>The grounding or engine flaw keeping a rival on the ground, or null if it can fly.</summary>
        public WorldEvent RivalGrounding(RivalCompany rival)
        {
            if (rival == null) return null;
            foreach (var e in ActiveEvents)
            {
                if (e.Kind == WorldEventKind.Grounding && e.CompanyId == rival.Id) return e;
                if (e.Kind == WorldEventKind.EngineDefect && e.CompanyId != null &&
                    (rival.EngineSupplier == e.CompanyId || rival.EngineMaker == e.CompanyId)) return e;
            }
            return null;
        }

        public bool IsGrounded(RivalCompany rival) => RivalGrounding(rival) != null;

        /// <summary>Why this rocket can't fly right now because of a grounding, or null if it can.</summary>
        public string GroundingProblem(RocketBlueprint rocket)
        {
            if (rocket == null) return null;
            if (rocket.IsHired)
            {
                var provider = _rivals.FirstOrDefault(r => r.Name == rocket.Provider);
                var g = RivalGrounding(provider);
                return g == null ? null : $"{provider.Name} is grounded until {g.EndUtc:d MMM yyyy} ({g.Title.ToLowerInvariant()}). Hire another rocket.";
            }
            foreach (var e in ActiveEvents)
            {
                if (e.Kind == WorldEventKind.Grounding && e.CompanyId == PlayerId && e.Rocket == rocket.Name)
                    return $"{rocket.Name} is grounded until {e.EndUtc:d MMM yyyy} while investigators look into its failure.";
                if (e.Kind == WorldEventKind.EngineDefect && rocket.Stages.Any(s => s.Engine?.Maker != null && s.Engine.Maker == e.CompanyId))
                    return $"{rocket.Name} flies {CompanyName(e.CompanyId)} engines, grounded until {e.EndUtc:d MMM yyyy} while a flaw is fixed.";
            }
            return null;
        }

        /// <summary>Puts the effects of the events in force on the companies (also after loading a game).</summary>
        internal void ApplyEventEffects()
        {
            double mood = InvestorMood;
            _player.Finances.MoodFactor = mood;
            foreach (var r in _rivals) r.Books.MoodFactor = mood;
            _player.WorldCostFactor = CostFactor;
        }

        /// <summary>Puts the world's events back as they were saved.</summary>
        internal void RestoreEvents(IEnumerable<WorldEvent> events)
        {
            _events.Clear();
            _events.AddRange(events.OrderBy(e => e.Id));
            _nextEventId = _events.Count == 0 ? 1 : _events.Max(e => e.Id) + 1;
            EventsVersion++;
            ApplyEventEffects();
        }

        // ----- Time ---------------------------------------------------------------------------------

        /// <summary>A month passes: ended events are announced, history happens, and sometimes something new by chance.</summary>
        private void StepEvents(DateTime monthUtc)
        {
            foreach (var e in _events.Where(e => !e.Ended && e.EndUtc <= monthUtc).ToList())
            {
                e.Ended = true;
                EventsVersion++;
                if (e.Kind != WorldEventKind.News) WorldEventEnded?.Invoke(e);
            }
            foreach (var entry in History.Due(Era, monthUtc, _events.Where(e => e.HistoryId != null).Select(e => e.HistoryId)))
            {
                StartHistoricalEvent(entry, monthUtc);
            }
            if (EventRandom.NextDouble() < EventChancePerMonth) StartRandomEvent(monthUtc);
            ApplyEventEffects();
        }

        private WorldEvent AddEvent(WorldEventKind kind, string title, string text, DateTime startUtc, DateTime endUtc)
        {
            var e = new WorldEvent(_nextEventId++, kind, title, text, startUtc, endUtc);
            _events.Add(e);
            EventsVersion++;
            return e;
        }

        private void Announce(WorldEvent e)
        {
            ApplyEventEffects();
            Changed(board: true);
            WorldEventStarted?.Invoke(e);
        }

        private void StartRandomEvent(DateTime now)
        {
            var active = ActiveEvents.ToList();
            var choices = new List<(WorldEventKind kind, double weight)>
            {
                (WorldEventKind.BudgetCut, active.Count(e => e.Kind == WorldEventKind.BudgetCut) < 2 ? 3 : 0),
                (WorldEventKind.SpaceRace, active.Any(e => e.Kind == WorldEventKind.SpaceRace) ? 0 : 1.2),
                (WorldEventKind.EngineDefect, active.Any(e => e.Kind == WorldEventKind.EngineDefect) ? 0 : 0.6),
                (WorldEventKind.SolarStorm, 1.2),
                (WorldEventKind.InvestorBoom, active.Any(e => e.Kind == WorldEventKind.InvestorBoom || e.Kind == WorldEventKind.InvestorSlump) ? 0 : 1),
                (WorldEventKind.InvestorSlump, active.Any(e => e.Kind == WorldEventKind.InvestorBoom || e.Kind == WorldEventKind.InvestorSlump) ? 0 : 1),
                (WorldEventKind.SupplyShortage, active.Any(e => e.Kind == WorldEventKind.SupplyShortage) ? 0 : 1.3),
            };
            double total = choices.Sum(c => c.weight);
            double pick = EventRandom.NextDouble() * total;
            foreach (var (kind, weight) in choices)
            {
                if (weight <= 0) continue;
                pick -= weight;
                if (pick > 0) continue;
                StartEvent(kind, now);
                return;
            }
        }

        /// <summary>Starts an event of a kind now, with details picked by chance. Returns it, or null if nothing fits.</summary>
        internal WorldEvent StartEvent(WorldEventKind kind, DateTime now)
        {
            var rng = EventRandom;
            WorldEvent e;
            switch (kind)
            {
                case WorldEventKind.BudgetCut:
                {
                    // Not a country in the middle of a space race: its government is spending, not cutting.
                    var racing = new HashSet<string>(ActiveEvents.Where(x => x.Kind == WorldEventKind.SpaceRace && x.Countries != null).SelectMany(x => x.Countries));
                    var countries = ContractGenerator.GovernmentCountries(now.Year).Where(c => !racing.Contains(c)).ToList();
                    if (countries.Count == 0) return null;
                    string country = countries[Math.Min(countries.Count - 1, (int)(Math.Pow(rng.NextDouble(), 1.6) * countries.Count))];
                    double cut = Math.Round(0.2 + rng.NextDouble() * 0.2, 2);
                    int months = 12 + rng.Next(13);
                    e = AddEvent(kind, $"{country} cuts its space budget",
                        $"{country}'s government trims its space agency and defence space spending by {cut * 100:0}% for the next {months} months: " +
                        $"fewer contracts from {country}, with smaller budgets.", now, now.AddMonths(months));
                    e.Countries = new[] { country };
                    e.Strength = -cut;
                    e.AffectsPlayer = true;
                    break;
                }
                case WorldEventKind.SpaceRace:
                {
                    var cutting = new HashSet<string>(ActiveEvents.Where(x => x.Kind == WorldEventKind.BudgetCut && x.Countries != null).SelectMany(x => x.Countries));
                    var powers = ContractGenerator.GovernmentCountries(now.Year).Take(6).Where(c => !cutting.Contains(c)).ToList();
                    if (powers.Count == 0) return null;
                    string a = powers[rng.Next(powers.Count)];
                    string b = powers.Where(c => c != a).Skip(rng.Next(Math.Max(1, powers.Count - 1))).FirstOrDefault() ?? a;
                    double boost = Math.Round(0.3 + rng.NextDouble() * 0.3, 2);
                    int months = 24 + rng.Next(25);
                    string goal = now.Year < 1970 ? "to reach the Moon first" : now.Year < 2000 ? "to build the first big space stations" : "to put people back on the Moon";
                    e = AddEvent(kind, $"A new space race: {a} and {b}",
                        $"{a} and {b} race {goal}. For the next {months} months their government contracts pay {boost * 100:0}% more, and more of them are posted.",
                        now, now.AddMonths(months));
                    e.Countries = a == b ? new[] { a } : new[] { a, b };
                    e.Strength = boost;
                    e.AffectsPlayer = true;
                    break;
                }
                case WorldEventKind.EngineDefect:
                {
                    // Engine makers whose engines fly on someone's rockets.
                    var makers = _rivals.Where(r => r.Launches).Select(r => r.EngineSupplier ?? r.EngineMaker).Where(m => m != null).Distinct().ToList();
                    if (makers.Count == 0) return null;
                    string maker = makers[rng.Next(makers.Count)];
                    int months = 2 + rng.Next(4);
                    var hit = _rivals.Where(r => r.Launches && (r.EngineSupplier == maker || r.EngineMaker == maker)).Select(r => r.Name).ToList();
                    e = AddEvent(kind, $"{CompanyName(maker)} engines grounded",
                        $"Inspectors found a flaw in {CompanyName(maker)}'s engines. Every rocket flying them is grounded for {months} months while it's fixed" +
                        (hit.Count > 0 ? $": {string.Join(", ", hit)}" : "") + ", and any of your rockets with these engines.", now, now.AddMonths(months));
                    e.CompanyId = maker;
                    e.AffectsPlayer = true;
                    break;
                }
                case WorldEventKind.SolarStorm:
                {
                    bool severe = rng.NextDouble() < 0.35;
                    double share = severe ? 0.04 + rng.NextDouble() * 0.04 : 0.01 + rng.NextDouble() * 0.015;
                    var (mine, others) = SolarStormDamage(share, now);
                    string lost = mine == 0 ? "none of yours" : mine == 1 ? "one of yours" : $"{mine:N0} of yours";
                    e = AddEvent(kind, severe ? "Severe solar storm" : "Solar storm",
                        $"A burst from the Sun knocked out satellites around the world: {lost} and {others:N0} of other companies'. " +
                        "Radiation-hardened electronics protect satellites from most of it; medium orbits get the worst.", now, now.AddDays(10));
                    e.Strength = share;
                    e.AffectsPlayer = mine > 0;
                    break;
                }
                case WorldEventKind.InvestorBoom:
                case WorldEventKind.InvestorSlump:
                {
                    bool boom = kind == WorldEventKind.InvestorBoom;
                    double mood = Math.Round(0.15 + rng.NextDouble() * 0.15, 2);
                    int months = 9 + rng.Next(10);
                    e = AddEvent(kind, boom ? "Investors pile into space" : "Space stocks slump",
                        boom
                            ? $"Space is the hottest thing in the markets. For about {months} months every space company is valued {mood * 100:0}% higher: a good time to raise money."
                            : $"Investors have soured on space. For about {months} months every space company is valued {mood * 100:0}% lower: raising money costs more of the company.",
                        now, now.AddMonths(months));
                    e.Strength = boom ? mood : -mood;
                    e.AffectsPlayer = true;
                    break;
                }
                case WorldEventKind.SupplyShortage:
                {
                    double more = Math.Round(0.1 + rng.NextDouble() * 0.15, 2);
                    int months = 4 + rng.Next(7);
                    e = AddEvent(kind, "Aerospace parts are short",
                        $"Factories can't keep up with orders for electronics, valves and composites. For the next {months} months building rockets and satellites " +
                        $"costs {more * 100:0}% more, for you and every rival.", now, now.AddMonths(months));
                    e.Strength = more;
                    e.AffectsPlayer = true;
                    break;
                }
                default:
                    return null;
            }
            Announce(e);
            return e;
        }

        /// <summary>After a launch failure, investigators may ground the rocket for a few months.</summary>
        private void MaybeGround(string companyId, string companyName, string rocket, DateTime now)
        {
            if (EventRandom.NextDouble() >= GroundingChance) return;
            if (ActiveEvents.Any(e => e.Kind == WorldEventKind.Grounding && e.CompanyId == companyId && e.Rocket == rocket)) return;
            int months = 2 + EventRandom.Next(4);
            bool player = companyId == PlayerId;
            string what = rocket ?? $"{companyName}'s rockets";
            var e = AddEvent(WorldEventKind.Grounding, $"{what} grounded",
                player
                    ? $"Investigators are looking into the failure of your {rocket}. It can't fly for {months} months while they work out what went wrong."
                    : $"Investigators are looking into {companyName}'s launch failure. Its rockets can't fly for {months} months: its launches wait, and it won't bid for new ones.",
                now, now.AddMonths(months));
            e.CompanyId = companyId;
            e.Rocket = player ? rocket : null;
            e.AffectsPlayer = player || _rivals.Any(r => r.Id == companyId && LaunchMarketProvider(r));
            Announce(e);
        }

        /// <summary>True for a rival that flies rockets the player can hire.</summary>
        private bool LaunchMarketProvider(RivalCompany rival) => LaunchMarket.Vehicles(Era).Any(v => v.Provider == rival.Name);

        /// <summary>
        /// Knocks out a share of satellites: the player's (radiation-hardened ones much less, medium orbits more) and rival networks'.
        /// Returns how many of the player's and of others' were lost.
        /// </summary>
        internal (int mine, int others) SolarStormDamage(double share, DateTime now)
        {
            var rng = EventRandom;
            int mine = 0;
            foreach (var group in _player.Satellites.Where(s => s.InService(now)).ToList())
            {
                var design = _player.SatelliteDesigns.FirstOrDefault(d => d.Name == group.DesignName);
                bool hardened = design?.Part(SatelliteSlot.Shielding)?.Id == "rad-hard";
                double p = share * (hardened ? 0.25 : 1) * (group.AltitudeKm > 2_000 ? 1.6 : 1);
                int lost = 0;
                for (int i = 0; i < group.Count; i++)
                {
                    if (rng.NextDouble() < p) lost++;
                }
                if (lost == 0) continue;
                _player.LoseSatellites(group, lost, now, "Solar storm");
                mine += lost;
            }
            int others = Network?.LoseRivalSatellites(share) ?? 0;
            if (mine > 0 || others > 0) RecomputeNetwork();
            return (mine, others);
        }
    }
}
