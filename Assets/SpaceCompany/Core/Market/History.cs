using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// Real history as news in a game that starts in the space race: the first people in orbit, the race to the Moon and the
    /// cuts after it, the oil crisis, stations, the dot-com boom and bust, the first tourists, landing boosters. Some of it
    /// changes budgets, costs or investors' mood; the rest is news.
    /// </summary>
    public static class History
    {
        public sealed class Entry
        {
            public Entry(string id, int year, int month, WorldEventKind kind, string title, string text)
            {
                Id = id;
                Utc = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
                Kind = kind;
                Title = title;
                Text = text;
            }

            public string Id { get; }
            public DateTime Utc { get; }
            public WorldEventKind Kind { get; }
            public string Title { get; }
            public string Text { get; }
            public string[] Countries { get; set; } = Array.Empty<string>();
            public double Strength { get; set; }

            /// <summary>How long its effect lasts (unless <see cref="UntilUtc"/> is set).</summary>
            public int Months { get; set; }

            public DateTime? UntilUtc { get; set; }
        }

        private static readonly string[] Us = { "United States" };

        public static IReadOnlyList<Entry> SpaceRace { get; } = new[]
        {
            new Entry("first-orbit", 1961, 4, WorldEventKind.SpaceRace, "A cosmonaut circles the Earth",
                    "The Soviet Union puts the first person in orbit. Stung, the United States finds money for space at once: its contracts pay 20% more for six months.")
                { Countries = Us, Strength = 0.2, Months = 6 },
            new Entry("moon-pledge", 1961, 5, WorldEventKind.SpaceRace, "A promise to reach the Moon",
                    "The United States commits to landing people on the Moon before the decade is out. Until it does, its government contracts pay 50% more and come more often.")
                { Countries = Us, Strength = 0.5, UntilUtc = new DateTime(1969, 8, 1, 0, 0, 0, DateTimeKind.Utc) },
            new Entry("us-orbit", 1962, 2, WorldEventKind.News, "An American in orbit",
                "The United States puts its first astronaut in orbit, three times around the Earth."),
            new Entry("tv-relay", 1962, 7, WorldEventKind.News, "Television across the Atlantic",
                "A satellite relays live television between America and Europe for the first time. Communications satellites are a business now."),
            new Entry("geo-relay", 1964, 8, WorldEventKind.News, "Satellites over a fixed spot",
                "A satellite in geostationary orbit carries the Olympic Games live across the Pacific, and nations club together to run a global satellite network."),
            new Entry("spacewalk", 1965, 3, WorldEventKind.News, "The first spacewalk",
                "A cosmonaut leaves his capsule and floats in space for twelve minutes."),
            new Entry("moon-robot", 1966, 2, WorldEventKind.News, "A robot lands on the Moon",
                "A probe makes the first soft landing on the Moon and sends back pictures of the surface."),
            new Entry("moon-landing", 1969, 7, WorldEventKind.News, "People walk on the Moon",
                "Two astronauts walk on the Moon while a third waits in orbit. The race is won, and attention starts to move elsewhere."),
            new Entry("after-moon", 1970, 1, WorldEventKind.BudgetCut, "After the Moon, the cuts",
                    "With the Moon reached, the United States cuts its space spending hard: for four years its contracts are fewer and 30% smaller.")
                { Countries = Us, Strength = -0.3, Months = 48 },
            new Entry("first-station", 1971, 4, WorldEventKind.News, "The first space station",
                "The Soviet Union launches the first space station. Crews will live and work in orbit for weeks at a time."),
            new Entry("oil-crisis", 1973, 10, WorldEventKind.SupplyShortage, "The oil crisis",
                    "Oil prices quadruple. Fuel, metals and everything made with them cost more: rockets and satellites cost 20% more for a year.")
                { Strength = 0.2, Months = 12 },
            new Entry("handshake", 1975, 7, WorldEventKind.News, "A handshake in orbit",
                "American and Soviet capsules dock in orbit and their crews shake hands: the space race is over."),
            new Entry("spaceplane", 1981, 4, WorldEventKind.News, "A reusable spaceplane flies",
                "The first reusable spaceplane reaches orbit and glides home to a runway. Reuse is the dream; making it cheap will take decades."),
            new Entry("wall", 1989, 11, WorldEventKind.News, "The Berlin Wall falls",
                "The Cold War is ending. Defence budgets will shrink, and old rivals will soon sell rockets and engines to the world."),
            new Entry("iss", 1998, 11, WorldEventKind.News, "A new international station",
                "The first module of a station built by sixteen nations reaches orbit."),
            new Entry("dotcom-boom", 1999, 1, WorldEventKind.InvestorBoom, "The dot-com boom",
                    "Investors throw money at anything connected to the internet, satellite networks included: company values are up 30%.")
                { Strength = 0.3, UntilUtc = new DateTime(2000, 4, 1, 0, 0, 0, DateTimeKind.Utc) },
            new Entry("dotcom-bust", 2000, 4, WorldEventKind.InvestorSlump, "The dot-com bust",
                    "The bubble bursts. Satellite internet ventures go bankrupt and investors flee: company values are down 30% for two years.")
                { Strength = -0.3, Months = 24 },
            new Entry("tourist", 2001, 4, WorldEventKind.News, "The first space tourist",
                "A businessman pays his own way to the space station. From now on there are people who will buy a seat to space."),
            new Entry("china-orbit", 2003, 10, WorldEventKind.News, "China's first astronaut",
                "China becomes the third country to put a person in orbit with its own rocket."),
            new Entry("crash-2008", 2008, 10, WorldEventKind.InvestorSlump, "The financial crisis",
                    "Banks fail and markets crash: company values are down 30% for eighteen months.")
                { Strength = -0.3, Months = 18 },
            new Entry("booster-landing", 2015, 12, WorldEventKind.News, "A booster lands",
                "After an orbital launch, a rocket's first stage flies back and lands upright. Reusable rockets have arrived."),
            new Entry("megaconstellation", 2019, 5, WorldEventKind.News, "Internet from space, for everyone",
                "The first batches of a constellation of thousands of internet satellites reach orbit. Demand for satellite broadband takes off."),
            new Entry("pandemic", 2020, 3, WorldEventKind.SupplyShortage, "A pandemic strains supply chains",
                    "Factories close and parts run short around the world: rockets and satellites cost 15% more for eighteen months.")
                { Strength = 0.15, Months = 18 },
        };

        /// <summary>Entries due by this month that haven't happened yet in the game.</summary>
        public static IEnumerable<Entry> Due(GameEra era, DateTime monthUtc, IEnumerable<string> done)
        {
            if (era != GameEra.SpaceRace) yield break;
            var happened = new HashSet<string>(done);
            foreach (var entry in SpaceRace)
            {
                if (entry.Utc <= monthUtc && !happened.Contains(entry.Id)) yield return entry;
            }
        }
    }

    public sealed partial class ContractMarket
    {
        private void StartHistoricalEvent(History.Entry entry, DateTime now)
        {
            DateTime end = entry.Kind == WorldEventKind.News ? now : entry.UntilUtc ?? now.AddMonths(Math.Max(1, entry.Months));
            var e = AddEvent(entry.Kind, entry.Title, entry.Text, now, end);
            e.HistoryId = entry.Id;
            e.Countries = entry.Countries;
            e.Strength = entry.Strength;
            e.AffectsPlayer = entry.Kind != WorldEventKind.News;
            if (entry.Kind == WorldEventKind.News) e.Ended = true;
            Announce(e);
        }
    }
}
