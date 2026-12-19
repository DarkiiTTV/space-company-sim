using System;
using System.Collections.Generic;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;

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
        }

        private sealed class Client
        {
            public string Name, Short, Country;
            public string[] Types;
        }

        private static readonly Job[] Jobs =
        {
            new Job { Type = "Technology demonstrator", MinKg = 20, MaxKg = 200, Weight = 1.2,
                Orbits = new[] { "sso", "mid", "polar" }, Clients = new[] { ClientKind.Company, ClientKind.Science, ClientKind.Government } },
            new Job { Type = "Internet-of-things satellites", MinKg = 60, MaxKg = 350, Weight = 1.2,
                Orbits = new[] { "sso", "mid", "broadband" }, Clients = new[] { ClientKind.Company } },
            new Job { Type = "Earth imaging satellite", MinKg = 100, MaxKg = 900, Weight = 1.6,
                Orbits = new[] { "sso" }, Clients = new[] { ClientKind.Company, ClientKind.Government, ClientKind.Defence } },
            new Job { Type = "Science satellite", MinKg = 150, MaxKg = 2_000, Weight = 0.9,
                Orbits = new[] { "sso", "mid", "polar", "station" }, Clients = new[] { ClientKind.Science, ClientKind.Government } },
            new Job { Type = "Weather satellite", MinKg = 800, MaxKg = 3_500, Weight = 0.6,
                Orbits = new[] { "sso", "polar" }, Clients = new[] { ClientKind.Government } },
            new Job { Type = "Defence satellite", MinKg = 300, MaxKg = 4_000, Weight = 0.6,
                Orbits = new[] { "sso", "mid", "polar" }, Clients = new[] { ClientKind.Defence } },
            new Job { Type = "Station cargo", MinKg = 2_500, MaxKg = 6_500, Weight = 0.5,
                Orbits = new[] { "station" }, Clients = new[] { ClientKind.Government } },
            new Job { Type = "Broadband satellites (batch)", MinKg = 3_000, MaxKg = 16_000, Weight = 0.9,
                Orbits = new[] { "broadband" }, Clients = new[] { ClientKind.Company } },
        };

        private static readonly Client[] Companies =
        {
            new Client { Name = "Aurora Broadband", Short = "Aurora", Country = "United States", Types = new[] { "Broadband satellites (batch)", "Internet-of-things satellites" } },
            new Client { Name = "Lumen Networks", Short = "Lumen", Country = "Luxembourg", Types = new[] { "Broadband satellites (batch)", "Internet-of-things satellites", "Technology demonstrator" } },
            new Client { Name = "Polaris Links", Short = "Polaris", Country = "Canada", Types = new[] { "Internet-of-things satellites" } },
            new Client { Name = "Orbitek", Short = "Orbitek", Country = "India", Types = new[] { "Internet-of-things satellites", "Technology demonstrator" } },
            new Client { Name = "Terravue Imaging", Short = "Terravue", Country = "Netherlands", Types = new[] { "Earth imaging satellite" } },
            new Client { Name = "Cartograph Space", Short = "Cartograph", Country = "Australia", Types = new[] { "Earth imaging satellite" } },
            new Client { Name = "Nimbus Analytics", Short = "Nimbus", Country = "Germany", Types = new[] { "Earth imaging satellite", "Technology demonstrator" } },
            new Client { Name = "Halcyon Orbital", Short = "Halcyon", Country = "United Kingdom", Types = new[] { "Technology demonstrator", "Internet-of-things satellites" } },
            new Client { Name = "Sundial Space", Short = "Sundial", Country = "Japan", Types = new[] { "Technology demonstrator", "Earth imaging satellite" } },
            new Client { Name = "Skyfield Weather", Short = "Skyfield", Country = "Finland", Types = new[] { "Earth imaging satellite", "Technology demonstrator" } },
        };

        private static readonly string[] AgencyCountries =
        {
            "United States", "Japan", "Germany", "France", "Italy", "United Kingdom", "India", "South Korea", "Canada",
            "Australia", "Brazil", "United Arab Emirates", "Luxembourg", "Norway", "New Zealand", "Spain", "Poland",
        };

        private static readonly string[] DefenceCountries =
        {
            "United States", "United Kingdom", "France", "Japan", "Australia", "Germany", "Italy", "Canada",
        };

        private static readonly string[] ScienceCountries =
        {
            "United States", "Germany", "United Kingdom", "Japan", "Switzerland", "Netherlands", "Canada", "Sweden",
        };

        /// <summary>Shares of new contracts by type: mostly launches, then satellite builds, then services.</summary>
        public const double LaunchShare = 0.6;
        public const double BuildShare = 0.22;

        private sealed class BuildJob
        {
            public string Type;
            public PayloadKind Kind;
            public double MinKg, MaxKg;
            public ClientKind[] Clients;
        }

        private static readonly BuildJob[] BuildJobs =
        {
            new BuildJob { Type = "Internet-of-things satellite", Kind = PayloadKind.Communications, MinKg = 25, MaxKg = 200, Clients = new[] { ClientKind.Company } },
            new BuildJob { Type = "Communications satellite", Kind = PayloadKind.Communications, MinKg = 300, MaxKg = 3_000, Clients = new[] { ClientKind.Company, ClientKind.Government } },
            new BuildJob { Type = "Earth imaging satellite", Kind = PayloadKind.EarthImaging, MinKg = 80, MaxKg = 900, Clients = new[] { ClientKind.Company, ClientKind.Government, ClientKind.Defence } },
            new BuildJob { Type = "Weather satellite", Kind = PayloadKind.EarthImaging, MinKg = 500, MaxKg = 3_000, Clients = new[] { ClientKind.Government } },
            new BuildJob { Type = "Science satellite", Kind = PayloadKind.EarthImaging, MinKg = 100, MaxKg = 1_500, Clients = new[] { ClientKind.Science, ClientKind.Government } },
        };

        // Monthly fees in millions. A client service ties up a satellite's capacity for a year or more, so it pays well.
        private static readonly (string name, PayloadKind kind, ClientKind[] clients, double minFee, double maxFee)[] ServiceJobs =
        {
            ("Maritime broadband", PayloadKind.Communications, new[] { ClientKind.Company }, 0.35, 1.1),
            ("Rural internet backhaul", PayloadKind.Communications, new[] { ClientKind.Company, ClientKind.Government }, 0.3, 0.9),
            ("In-flight connectivity", PayloadKind.Communications, new[] { ClientKind.Company }, 0.4, 1.3),
            ("Sensor data relay", PayloadKind.Communications, new[] { ClientKind.Company, ClientKind.Science }, 0.15, 0.45),
            ("Emergency communications", PayloadKind.Communications, new[] { ClientKind.Government, ClientKind.Defence }, 0.3, 0.9),
            ("Crop monitoring imagery", PayloadKind.EarthImaging, new[] { ClientKind.Company, ClientKind.Government }, 0.2, 0.65),
            ("Disaster response imagery", PayloadKind.EarthImaging, new[] { ClientKind.Government }, 0.25, 0.75),
            ("Forest and land survey", PayloadKind.EarthImaging, new[] { ClientKind.Government, ClientKind.Science }, 0.15, 0.55),
            ("Port and shipping monitoring", PayloadKind.EarthImaging, new[] { ClientKind.Company, ClientKind.Defence }, 0.25, 0.75),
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
            var job = BuildJobs[random.Next(BuildJobs.Length)];
            var kind = job.Clients[random.Next(job.Clients.Length)];
            double kg = Math.Exp(Math.Log(job.MinKg) + random.NextDouble() * (Math.Log(job.MaxKg) - Math.Log(job.MinKg)));
            kg = kg < 1_000 ? Math.Round(kg / 5) * 5 : Math.Round(kg / 50) * 50;
            var (clientName, country, shortName) = PickClient(kind, job.Type, random);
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
            var job = ServiceJobs[random.Next(ServiceJobs.Length)];
            var kind = job.clients[random.Next(job.clients.Length)];
            var (clientName, country, _) = PickClient(kind, job.kind == PayloadKind.EarthImaging ? "Earth imaging satellite" : "Internet-of-things satellites", random);
            int months = new[] { 12, 18, 24, 24, 36 }[random.Next(5)];
            double fee = Math.Round(job.minFee + (job.maxFee - job.minFee) * random.NextDouble(), 2);
            return ClientContract.Service(id, clientName, country, kind, job.name, job.kind, months, fee, postedUtc,
                postedUtc.AddDays(random.Next(21, 46)));
        }

        private static (string name, string country, string shortName) PickClient(ClientKind kind, string jobType, Random random)
        {
            switch (kind)
            {
                case ClientKind.Company:
                {
                    var candidates = Array.FindAll(Companies, c => Array.IndexOf(c.Types, jobType) >= 0);
                    if (candidates.Length == 0) candidates = Companies;
                    var client = candidates[random.Next(candidates.Length)];
                    return (client.Name, client.Country, client.Short);
                }
                case ClientKind.Defence:
                {
                    string country = DefenceCountries[random.Next(DefenceCountries.Length)];
                    return ($"{Demonym(country)} defence ministry", country, $"{Initials(country)}-DEF");
                }
                case ClientKind.Science:
                {
                    string country = ScienceCountries[random.Next(ScienceCountries.Length)];
                    return ($"{Demonym(country)} university consortium", country, $"{Initials(country)}-Sci");
                }
                default:
                {
                    string country = AgencyCountries[random.Next(AgencyCountries.Length)];
                    return ($"{Demonym(country)} space agency", country, Initials(country) + "Sat");
                }
            }
        }

        /// <summary>A launch job.</summary>
        public static ClientContract CreateLaunch(int id, DateTime postedUtc, Random random)
        {
            var job = PickJob(random);
            var kind = job.Clients[random.Next(job.Clients.Length)];

            // Mass: log-uniform between the job's limits, rounded to something a client would write.
            double kg = Math.Exp(Math.Log(job.MinKg) + random.NextDouble() * (Math.Log(job.MaxKg) - Math.Log(job.MinKg)));
            kg = kg < 1_000 ? Math.Round(kg / 5) * 5 : Math.Round(kg / 50) * 50;

            string orbitKey = job.Orbits[random.Next(job.Orbits.Length)];
            Orbit(orbitKey, random, out string orbitName, out double altitudeKm, out double inclination);

            string clientName, country, shortName;
            switch (kind)
            {
                case ClientKind.Company:
                {
                    var candidates = Array.FindAll(Companies, c => Array.IndexOf(c.Types, job.Type) >= 0);
                    if (candidates.Length == 0) candidates = Companies;
                    var client = candidates[random.Next(candidates.Length)];
                    clientName = client.Name;
                    country = client.Country;
                    shortName = client.Short;
                    break;
                }
                case ClientKind.Defence:
                    country = DefenceCountries[random.Next(DefenceCountries.Length)];
                    clientName = $"{Demonym(country)} defence ministry";
                    shortName = $"{Initials(country)}-DEF";
                    break;
                case ClientKind.Science:
                    country = ScienceCountries[random.Next(ScienceCountries.Length)];
                    clientName = $"{Demonym(country)} university consortium";
                    shortName = $"{Initials(country)}-Sci";
                    break;
                default:
                    country = AgencyCountries[random.Next(AgencyCountries.Length)];
                    clientName = $"{Demonym(country)} space agency";
                    shortName = Initials(country) + (job.Type == "Station cargo" ? " Cargo" : "Sat");
                    break;
            }

            string payloadName = $"{shortName}-{random.Next(1, 30)}";
            double orbitFactor = orbitKey == "station" ? 1.15 : orbitKey == "sso" || orbitKey == "polar" ? 1.1 : 1.0;
            double budget = ContractMarket.MarketPriceMillions(kg) * orbitFactor * (0.95 + 0.35 * random.NextDouble());
            budget = budget < 20 ? Math.Round(budget, 1) : Math.Round(budget);

            int window = kg < 1_000 ? random.Next(4, 10) : kg < 6_000 ? random.Next(6, 13) : random.Next(9, 19);
            var closes = postedUtc.AddDays(random.Next(21, 46));
            return new ClientContract(id, clientName, country, kind, payloadName, job.Type, kg, orbitName, altitudeKm, inclination,
                budget, postedUtc, closes, window);
        }

        private static readonly (string type, string[] orbits, ClientKind[] clients)[] SeriesJobs =
        {
            ("Broadband satellites (batch)", new[] { "broadband" }, new[] { ClientKind.Company }),
            ("Internet-of-things satellites", new[] { "sso", "mid" }, new[] { ClientKind.Company }),
            ("Earth imaging satellites", new[] { "sso" }, new[] { ClientKind.Company, ClientKind.Government }),
            ("Defence satellites", new[] { "sso", "polar", "mid" }, new[] { ClientKind.Defence }),
            ("Station cargo", new[] { "station" }, new[] { ClientKind.Government }),
        };

        /// <summary>
        /// A long-term deal offered to the player: several launches of a constellation or a resupply run. Each payload is sized
        /// to what the player's rockets can lift to the orbit; returns null if they can't lift a useful payload there.
        /// </summary>
        /// <param name="liftKg">The most the player's rockets can lift to a circular orbit (altitude in km, inclination in degrees).</param>
        public static SeriesOffer CreateSeries(int id, DateTime nowUtc, Random random, double reputation, Func<double, double, double> liftKg)
        {
            var job = SeriesJobs[random.Next(SeriesJobs.Length)];
            var kind = job.clients[random.Next(job.clients.Length)];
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

            var (clientName, country, shortName) = PickClient(kind, job.type == "Earth imaging satellites" ? "Earth imaging satellite" : job.type, random);
            string program = job.type == "Station cargo" ? $"{shortName} resupply" : $"{shortName} Gen-{random.Next(2, 5)}";
            return new SeriesOffer(id, clientName, country, kind, program, job.type, kg, orbitName, altitudeKm, inclination, launches, interval,
                price, nowUtc, nowUtc.AddDays(random.Next(30, 46)));
        }

        private static Job PickJob(Random random)
        {
            double total = 0;
            foreach (var j in Jobs) total += j.Weight;
            double pick = random.NextDouble() * total;
            foreach (var j in Jobs)
            {
                pick -= j.Weight;
                if (pick <= 0) return j;
            }
            return Jobs[Jobs.Length - 1];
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

        private static string Demonym(string country) => Demonyms.TryGetValue(country, out var d) ? d : country;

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
