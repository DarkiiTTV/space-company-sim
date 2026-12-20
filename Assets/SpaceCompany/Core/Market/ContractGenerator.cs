using System;
using System.Collections.Generic;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;

using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>Makes up the contracts clients post: who, what, where to, and for how much. All clients are fictional
    /// companies or the governments of real countries.</summary>
    public static class ContractGenerator
    {
        private sealed class Job
        {
            public string Type;
            public double MinKg, MaxKg;
            public double Weight;
            public string[] Orbits;
            public ClientKind[] Clients;
            /// <summary>Years in which clients want this (a historical game has no broadband batches in 1965).</summary>
            public int From = 1957, To = 9999;
        }

        private sealed class Client
        {
            public string Name, Short, Country;
            public string[] Types;
            public int From = 1957, To = 9999;
        }

        private static readonly Job[] Jobs =
        {
            new Job { Type = "Technology demonstrator", MinKg = 20, MaxKg = 200, Weight = 1.2,
                Orbits = new[] { "sso", "mid", "polar" }, Clients = new[] { ClientKind.Company, ClientKind.Science, ClientKind.Government } },
            new Job { Type = "Internet-of-things satellites", MinKg = 60, MaxKg = 350, Weight = 1.2,
                Orbits = new[] { "sso", "mid", "broadband" }, Clients = new[] { ClientKind.Company }, From = 2015 },
            new Job { Type = "Earth imaging satellite", MinKg = 100, MaxKg = 900, Weight = 1.6,
                Orbits = new[] { "sso" }, Clients = new[] { ClientKind.Company, ClientKind.Government, ClientKind.Defence } },
            new Job { Type = "Science satellite", MinKg = 150, MaxKg = 2_000, Weight = 0.9,
                Orbits = new[] { "sso", "mid", "polar", "station" }, Clients = new[] { ClientKind.Science, ClientKind.Government } },
            new Job { Type = "Weather satellite", MinKg = 800, MaxKg = 3_500, Weight = 0.6,
                Orbits = new[] { "sso", "polar" }, Clients = new[] { ClientKind.Government } },
            new Job { Type = "Defence satellite", MinKg = 300, MaxKg = 4_000, Weight = 0.6,
                Orbits = new[] { "sso", "mid", "polar" }, Clients = new[] { ClientKind.Defence } },
            new Job { Type = "Station cargo", MinKg = 2_500, MaxKg = 6_500, Weight = 0.5,
                Orbits = new[] { "station" }, Clients = new[] { ClientKind.Government }, From = 1978 },
            new Job { Type = "Broadband satellites (batch)", MinKg = 3_000, MaxKg = 16_000, Weight = 0.9,
                Orbits = new[] { "broadband" }, Clients = new[] { ClientKind.Company }, From = 2019 },
            // Before the modern day: relay satellites for telephone and television.
            new Job { Type = "Communications satellite", MinKg = 50, MaxKg = 1_500, Weight = 0.9,
                Orbits = new[] { "mid" }, Clients = new[] { ClientKind.Company, ClientKind.Government }, From = 1962, To = 1999 },
        };

        private static readonly Client[] Companies =
        {
            new Client { Name = "Aurora Broadband", Short = "Aurora", Country = "United States", Types = new[] { "Broadband satellites (batch)", "Internet-of-things satellites" }, From = 2015 },
            new Client { Name = "Lumen Networks", Short = "Lumen", Country = "Luxembourg", Types = new[] { "Broadband satellites (batch)", "Internet-of-things satellites", "Technology demonstrator" }, From = 2010 },
            new Client { Name = "Polaris Links", Short = "Polaris", Country = "Canada", Types = new[] { "Internet-of-things satellites" }, From = 2012 },
            new Client { Name = "Orbitek", Short = "Orbitek", Country = "India", Types = new[] { "Internet-of-things satellites", "Technology demonstrator" }, From = 2014 },
            new Client { Name = "Terravue Imaging", Short = "Terravue", Country = "Netherlands", Types = new[] { "Earth imaging satellite" }, From = 2008 },
            new Client { Name = "Cartograph Space", Short = "Cartograph", Country = "Australia", Types = new[] { "Earth imaging satellite" }, From = 2012 },
            new Client { Name = "Nimbus Analytics", Short = "Nimbus", Country = "Germany", Types = new[] { "Earth imaging satellite", "Technology demonstrator" }, From = 2016 },
            new Client { Name = "Halcyon Orbital", Short = "Halcyon", Country = "United Kingdom", Types = new[] { "Technology demonstrator", "Internet-of-things satellites" }, From = 2013 },
            new Client { Name = "Sundial Space", Short = "Sundial", Country = "Japan", Types = new[] { "Technology demonstrator", "Earth imaging satellite" }, From = 2011 },
            new Client { Name = "Skyfield Weather", Short = "Skyfield", Country = "Finland", Types = new[] { "Earth imaging satellite", "Technology demonstrator" }, From = 2017 },
            // Earlier clients (fictional), for a game that starts in the space race.
            new Client { Name = "Transoceanic Telephone & Relay", Short = "Transoceanic", Country = "United States", Types = new[] { "Communications satellite" }, From = 1962, To = 2005 },
            new Client { Name = "Continental Telecom Union", Short = "ConTel", Country = "Switzerland", Types = new[] { "Communications satellite" }, From = 1966, To = 2008 },
            new Client { Name = "Northlight Broadcasting", Short = "Northlight", Country = "Canada", Types = new[] { "Communications satellite", "Technology demonstrator" }, From = 1972, To = 2012 },
            new Client { Name = "Pacific Survey Corporation", Short = "PacSurvey", Country = "Australia", Types = new[] { "Earth imaging satellite" }, From = 1976, To = 2014 },
            new Client { Name = "Seaway Communications", Short = "Seaway", Country = "Norway", Types = new[] { "Communications satellite", "Internet-of-things satellites" }, From = 1980, To = 2016 },
        };

        // Governments that post contracts, biggest first, and the year each started.
        private static readonly (string country, int from)[] AgencyCountryYears =
        {
            ("United States", 1958), ("Japan", 1969), ("Germany", 1969), ("France", 1961), ("Italy", 1964), ("United Kingdom", 1960),
            ("India", 1969), ("South Korea", 1989), ("Canada", 1962), ("Australia", 1967), ("Brazil", 1980), ("United Arab Emirates", 2006),
            ("Luxembourg", 1985), ("Norway", 1962), ("New Zealand", 2016), ("Spain", 1974), ("Poland", 2014),
        };

        private static readonly (string country, int from)[] DefenceCountryYears =
        {
            ("United States", 1958), ("United Kingdom", 1965), ("France", 1970), ("Japan", 2003), ("Australia", 2000), ("Germany", 2006),
            ("Italy", 2001), ("Canada", 2010),
        };

        private static readonly (string country, int from)[] ScienceCountryYears =
        {
            ("United States", 1958), ("Germany", 1969), ("United Kingdom", 1962), ("Japan", 1970), ("Switzerland", 1975), ("Netherlands", 1974),
            ("Canada", 1962), ("Sweden", 1972),
        };

        private static string[] InYear((string country, int from)[] list, int year) =>
            Array.ConvertAll(Array.FindAll(list, c => c.from <= year), c => c.country);

        /// <summary>Governments with space agencies in a year, biggest spenders first.</summary>
        public static IEnumerable<string> GovernmentCountries(int year) => InYear(AgencyCountryYears, year);

        private static bool InYear(int from, int to, int year) => year >= from && year <= to;

        /// <summary>Shares of new contracts by type: mostly launches, then satellite builds, then services.</summary>
        public const double LaunchShare = 0.6;
        public const double BuildShare = 0.22;

        private sealed class BuildJob
        {
            public string Type;
            public PayloadKind Kind;
            public double MinKg, MaxKg;
            public ClientKind[] Clients;
            public int From = 1957;
        }

        private static readonly BuildJob[] BuildJobs =
        {
            new BuildJob { Type = "Internet-of-things satellite", Kind = PayloadKind.Communications, MinKg = 25, MaxKg = 200, Clients = new[] { ClientKind.Company }, From = 2015 },
            new BuildJob { Type = "Communications satellite", Kind = PayloadKind.Communications, MinKg = 300, MaxKg = 3_000, Clients = new[] { ClientKind.Company, ClientKind.Government }, From = 1962 },
            new BuildJob { Type = "Earth imaging satellite", Kind = PayloadKind.EarthImaging, MinKg = 80, MaxKg = 900, Clients = new[] { ClientKind.Company, ClientKind.Government, ClientKind.Defence }, From = 1960 },
            new BuildJob { Type = "Weather satellite", Kind = PayloadKind.EarthImaging, MinKg = 500, MaxKg = 3_000, Clients = new[] { ClientKind.Government }, From = 1960 },
            new BuildJob { Type = "Science satellite", Kind = PayloadKind.EarthImaging, MinKg = 100, MaxKg = 1_500, Clients = new[] { ClientKind.Science, ClientKind.Government } },
        };

        // Monthly fees in millions. A client service ties up a satellite's capacity for a year or more, so it pays well.
        private static readonly (string name, PayloadKind kind, ClientKind[] clients, double minFee, double maxFee, int from)[] ServiceJobs =
        {
            ("Maritime broadband", PayloadKind.Communications, new[] { ClientKind.Company }, 0.35, 1.1, 1982),
            ("Rural internet backhaul", PayloadKind.Communications, new[] { ClientKind.Company, ClientKind.Government }, 0.3, 0.9, 1995),
            ("In-flight connectivity", PayloadKind.Communications, new[] { ClientKind.Company }, 0.4, 1.3, 2005),
            ("Sensor data relay", PayloadKind.Communications, new[] { ClientKind.Company, ClientKind.Science }, 0.15, 0.45, 2012),
            ("Emergency communications", PayloadKind.Communications, new[] { ClientKind.Government, ClientKind.Defence }, 0.3, 0.9, 1985),
            ("Crop monitoring imagery", PayloadKind.EarthImaging, new[] { ClientKind.Company, ClientKind.Government }, 0.2, 0.65, 1975),
            ("Disaster response imagery", PayloadKind.EarthImaging, new[] { ClientKind.Government }, 0.25, 0.75, 1990),
            ("Forest and land survey", PayloadKind.EarthImaging, new[] { ClientKind.Government, ClientKind.Science }, 0.15, 0.55, 1975),
            ("Port and shipping monitoring", PayloadKind.EarthImaging, new[] { ClientKind.Company, ClientKind.Defence }, 0.25, 0.75, 2005),
        };

        /// <summary>A new contract of any type.</summary>
        public static ClientContract Create(int id, DateTime postedUtc, Random random)
        {
            double pick = random.NextDouble();
            if (pick < LaunchShare) return CreateLaunch(id, postedUtc, random);
            if (pick < LaunchShare + BuildShare) return CreateBuild(id, postedUtc, random);
            return CreateService(id, postedUtc, random);
        }

        /// <summary>A client orders a satellite: priced at list cost plus a margin, due a few months after it could be built.</summary>
        public static ClientContract CreateBuild(int id, DateTime postedUtc, Random random)
        {
            int year = postedUtc.Year;
            var jobs = Array.FindAll(BuildJobs, j => j.From <= year);
            if (jobs.Length == 0) return CreateLaunch(id, postedUtc, random);
            var job = jobs[random.Next(jobs.Length)];
            var clients = ClientsFor(job.Clients, job.Type, year);
            var kind = clients[random.Next(clients.Length)];
            double kg = Math.Exp(Math.Log(job.MinKg) + random.NextDouble() * (Math.Log(job.MaxKg) - Math.Log(job.MinKg))) * Eras.PayloadScale(year);
            kg = kg < 1_000 ? Math.Round(kg / 5) * 5 : Math.Round(kg / 50) * 50;
            var (clientName, country, shortName) = PickClient(kind, job.Type, random, year);
            int buildMonths = BuildMonthsFor(kg);
            double budget = SatelliteEconomics.BuildCostMillions(job.Kind, kg) * (1.25 + 0.35 * random.NextDouble());
            budget = budget < 20 ? Math.Round(budget, 1) : Math.Round(budget);
            return ClientContract.SatelliteBuild(id, clientName, country, kind, $"{shortName}-{random.Next(1, 30)}", job.Type, job.Kind, kg,
                budget, postedUtc, postedUtc.AddDays(random.Next(21, 46)), buildMonths, buildMonths + random.Next(2, 7));
        }

        /// <summary>Months it takes to build a satellite of this mass.</summary>
        public static int BuildMonthsFor(double kg) => kg <= 60 ? 4 : kg <= 500 ? 7 : kg <= 1_500 ? 10 : 14;

        /// <summary>A client wants connectivity or imagery for some months, paid monthly.</summary>
        public static ClientContract CreateService(int id, DateTime postedUtc, Random random)
        {
            int year = postedUtc.Year;
            var jobs = Array.FindAll(ServiceJobs, j => j.from <= year);
            if (jobs.Length == 0) return CreateLaunch(id, postedUtc, random);
            var job = jobs[random.Next(jobs.Length)];
            string clientType = job.kind == PayloadKind.EarthImaging ? "Earth imaging satellite" : year < 2015 ? "Communications satellite" : "Internet-of-things satellites";
            var clients = ClientsFor(job.clients, clientType, year);
            var kind = clients[random.Next(clients.Length)];
            var (clientName, country, _) = PickClient(kind, clientType, random, year);
            int months = new[] { 12, 18, 24, 24, 36 }[random.Next(5)];
            double fee = Math.Round(job.minFee + (job.maxFee - job.minFee) * random.NextDouble(), 2);
            return ClientContract.Service(id, clientName, country, kind, job.name, job.kind, months, fee, postedUtc,
                postedUtc.AddDays(random.Next(21, 46)));
        }

        /// <summary>Companies that are in business in a year.</summary>
        private static Client[] CompaniesIn(int year) => Array.FindAll(Companies, c => InYear(c.From, c.To, year));

        /// <summary>The kinds of client that can post a job in a year: no companies if none of them is in business yet.</summary>
        private static ClientKind[] ClientsFor(ClientKind[] kinds, string jobType, int year)
        {
            if (Array.IndexOf(kinds, ClientKind.Company) < 0 || CompaniesIn(year).Length > 0) return kinds;
            var others = Array.FindAll(kinds, k => k != ClientKind.Company);
            return others.Length > 0 ? others : new[] { ClientKind.Government };
        }

        private static (string name, string country, string shortName) PickClient(ClientKind kind, string jobType, Random random, int year)
        {
            switch (kind)
            {
                case ClientKind.Company:
                {
                    var inBusiness = CompaniesIn(year);
                    var candidates = Array.FindAll(inBusiness, c => Array.IndexOf(c.Types, jobType) >= 0);
                    if (candidates.Length == 0) candidates = inBusiness;
                    var client = candidates[random.Next(candidates.Length)];
                    return (client.Name, client.Country, client.Short);
                }
                case ClientKind.Defence:
                {
                    var countries = InYear(DefenceCountryYears, year);
                    string country = countries[random.Next(countries.Length)];
                    return ($"{Demonym(country)} defence ministry", country, $"{Initials(country)}-DEF");
                }
                case ClientKind.Science:
                {
                    var countries = InYear(ScienceCountryYears, year);
                    string country = countries[random.Next(countries.Length)];
                    return ($"{Demonym(country)} university consortium", country, $"{Initials(country)}-Sci");
                }
                default:
                {
                    var countries = InYear(AgencyCountryYears, year);
                    string country = countries[random.Next(countries.Length)];
                    return ($"{Demonym(country)} space agency", country, Initials(country) + "Sat");
                }
            }
        }

        /// <summary>A launch job.</summary>
        public static ClientContract CreateLaunch(int id, DateTime postedUtc, Random random)
        {
            int year = postedUtc.Year;
            var job = PickJob(random, year);
            var jobClients = ClientsFor(job.Clients, job.Type, year);
            var kind = jobClients[random.Next(jobClients.Length)];

            // Mass: log-uniform between the job's limits, rounded to something a client would write.
            // Satellites were smaller before the 1990s: early rockets couldn't lift more.
            double kg = Math.Exp(Math.Log(job.MinKg) + random.NextDouble() * (Math.Log(job.MaxKg) - Math.Log(job.MinKg))) * Eras.PayloadScale(year);
            kg = kg < 1_000 ? Math.Round(kg / 5) * 5 : Math.Round(kg / 50) * 50;

            string orbitKey = job.Orbits[random.Next(job.Orbits.Length)];
            Orbit(orbitKey, random, out string orbitName, out double altitudeKm, out double inclination);

            var (clientName, country, shortName) = PickClient(kind, job.Type, random, year);
            if (kind == ClientKind.Government && job.Type == "Station cargo") shortName = Initials(country) + " Cargo";

            string payloadName = $"{shortName}-{random.Next(1, 30)}";
            double orbitFactor = orbitKey == "station" ? 1.15 : orbitKey == "sso" || orbitKey == "polar" ? 1.1 : 1.0;
            double budget = ContractMarket.MarketPriceMillions(kg) * orbitFactor * (0.95 + 0.35 * random.NextDouble());
            budget = budget < 20 ? Math.Round(budget, 1) : Math.Round(budget);

            int window = kg < 1_000 ? random.Next(4, 10) : kg < 6_000 ? random.Next(6, 13) : random.Next(9, 19);
            var closes = postedUtc.AddDays(random.Next(21, 46));
            return new ClientContract(id, clientName, country, kind, payloadName, job.Type, kg, orbitName, altitudeKm, inclination,
                budget, postedUtc, closes, window);
        }

        private static readonly (string type, string[] orbits, ClientKind[] clients, int from)[] SeriesJobs =
        {
            ("Broadband satellites (batch)", new[] { "broadband" }, new[] { ClientKind.Company }, 2019),
            ("Internet-of-things satellites", new[] { "sso", "mid" }, new[] { ClientKind.Company }, 2015),
            ("Earth imaging satellites", new[] { "sso" }, new[] { ClientKind.Company, ClientKind.Government }, 1972),
            ("Defence satellites", new[] { "sso", "polar", "mid" }, new[] { ClientKind.Defence }, 1962),
            ("Station cargo", new[] { "station" }, new[] { ClientKind.Government }, 1978),
        };

        /// <summary>
        /// A long-term deal offered to the player: several launches of a constellation or a resupply run. Each payload is sized
        /// to what the player's rockets can lift to the orbit; returns null if they can't lift a useful payload there.
        /// </summary>
        /// <param name="liftKg">The most the player's rockets can lift to a circular orbit (altitude in km, inclination in degrees).</param>
        public static SeriesOffer CreateSeries(int id, DateTime nowUtc, Random random, double reputation, Func<double, double, double> liftKg)
        {
            int year = nowUtc.Year;
            var jobs = Array.FindAll(SeriesJobs, j => j.from <= year);
            if (jobs.Length == 0) return null;
            var job = jobs[random.Next(jobs.Length)];
            var seriesClients = ClientsFor(job.clients, job.type, year);
            var kind = seriesClients[random.Next(seriesClients.Length)];
            string orbitKey = job.orbits[random.Next(job.orbits.Length)];
            Orbit(orbitKey, random, out string orbitName, out double altitudeKm, out double inclination);

            double capacity = liftKg?.Invoke(altitudeKm, inclination) ?? 0;
            double kg = Math.Min(16_000, capacity * (0.5 + 0.4 * random.NextDouble()));
            if (kg < 20) return null;
            kg = kg < 1_000 ? Math.Round(kg / 5) * 5 : Math.Round(kg / 50) * 50;

            // Better-known companies get longer runs.
            int[] runs = reputation >= 85 ? new[] { 6, 8, 10, 12 } : reputation >= 70 ? new[] { 4, 6, 8, 10 } : new[] { 3, 4, 6 };
            int launches = runs[random.Next(runs.Length)];
            int interval = orbitKey == "station" ? 3 : 2 + random.Next(0, 3);

            // Clients pay a little over the going rate for a dependable launcher, more the better its name.
            double orbitFactor = orbitKey == "station" ? 1.15 : orbitKey == "sso" || orbitKey == "polar" ? 1.1 : 1.0;
            double price = ContractMarket.MarketPriceMillions(kg) * orbitFactor * (1.0 + 0.12 * random.NextDouble()) *
                           (1 + Math.Max(0, reputation - ContractMarket.SeriesMinReputation) / 400);
            price = price < 20 ? Math.Round(price, 1) : Math.Round(price);

            var (clientName, country, shortName) = PickClient(kind, job.type == "Earth imaging satellites" ? "Earth imaging satellite" : job.type, random, year);
            string program = job.type == "Station cargo" ? $"{shortName} resupply" : $"{shortName} Gen-{random.Next(2, 5)}";
            return new SeriesOffer(id, clientName, country, kind, program, job.type, kg, orbitName, altitudeKm, inclination, launches, interval,
                price, nowUtc, nowUtc.AddDays(random.Next(30, 46)));
        }

        private static Job PickJob(Random random, int year)
        {
            var jobs = Array.FindAll(Jobs, j => InYear(j.From, j.To, year));
            double total = 0;
            foreach (var j in jobs) total += j.Weight;
            double pick = random.NextDouble() * total;
            foreach (var j in jobs)
            {
                pick -= j.Weight;
                if (pick <= 0) return j;
            }
            return jobs[jobs.Length - 1];
        }

        private static void Orbit(string key, Random random, out string name, out double altitudeKm, out double inclination)
        {
            switch (key)
            {
                case "station":
                    name = "Space station orbit";
                    altitudeKm = 420;
                    inclination = 51.6;
                    break;
                case "broadband":
                    name = "Broadband shell";
                    altitudeKm = new[] { 500.0, 550, 600 }[random.Next(3)];
                    inclination = new[] { 43.0, 53, 53 }[random.Next(3)];
                    break;
                case "polar":
                    name = "Polar orbit";
                    altitudeKm = 500 + 50 * random.Next(0, 7);
                    inclination = 90;
                    break;
                case "mid":
                    name = "Low Earth orbit";
                    altitudeKm = 400 + 50 * random.Next(0, 7);
                    inclination = new[] { 45.0, 50, 53 }[random.Next(3)];
                    break;
                default:
                    name = "Sun-synchronous";
                    altitudeKm = 500 + 50 * random.Next(0, 7);
                    inclination = Math.Round(LaunchTarget.SunSynchronousInclinationDeg(altitudeKm * 1000), 1);
                    break;
            }
        }

        private static readonly Dictionary<string, string> Demonyms = new Dictionary<string, string>
        {
            { "United States", "US" }, { "United Kingdom", "UK" }, { "Japan", "Japanese" }, { "Germany", "German" },
            { "France", "French" }, { "Italy", "Italian" }, { "India", "Indian" }, { "South Korea", "South Korean" },
            { "Canada", "Canadian" }, { "Australia", "Australian" }, { "Brazil", "Brazilian" },
            { "United Arab Emirates", "UAE" }, { "Luxembourg", "Luxembourg" }, { "Norway", "Norwegian" },
            { "New Zealand", "New Zealand" }, { "Spain", "Spanish" }, { "Poland", "Polish" }, { "Switzerland", "Swiss" },
            { "Netherlands", "Dutch" }, { "Sweden", "Swedish" },
        };

        internal static string Demonym(string country) => Demonyms.TryGetValue(country, out var d) ? d : country;

        private static string Initials(string country)
        {
            var parts = country.Split(' ');
            if (parts.Length == 1) return country.Substring(0, Math.Min(3, country.Length)).ToUpperInvariant();
            string s = "";
            foreach (var p in parts) s += char.ToUpperInvariant(p[0]);
            return s;
        }
    }
}
