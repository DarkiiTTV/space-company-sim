using System;
using System.Collections.Generic;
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

        public static LaunchContract Create(int id, DateTime postedUtc, Random random)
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
            return new LaunchContract(id, clientName, country, kind, payloadName, job.Type, kg, orbitName, altitudeKm, inclination,
                budget, postedUtc, closes, window);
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
