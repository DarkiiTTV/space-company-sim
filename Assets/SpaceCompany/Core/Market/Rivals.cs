using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>What a rocket can lift to an orbit, and from where.</summary>
    public readonly struct LaunchOption
    {
        public LaunchOption(RocketBlueprint rocket, LaunchSite site, double capacityKg)
        {
            Rocket = rocket;
            Site = site;
            CapacityKg = capacityKg;
        }

        public RocketBlueprint Rocket { get; }
        public LaunchSite Site { get; }
        public double CapacityKg { get; }
        public bool Exists => Rocket != null;
    }

    public static class LaunchCapability
    {
        /// <summary>The rocket and site that can lift the most to a circular orbit (none if nothing reaches it).</summary>
        public static LaunchOption Best(IEnumerable<RocketBlueprint> rockets, IEnumerable<LaunchSite> sites, double altitudeKm,
            double inclinationDeg, double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps)
        {
            var best = new LaunchOption(null, null, 0);
            var siteList = sites.ToList();
            foreach (var rocket in rockets)
            {
                if (rocket == null || !rocket.IsValid) continue;
                var design = rocket.ToDesign();
                foreach (var site in siteList)
                {
                    var ascent = LaunchBudget.ToCircularOrbit(site.Position.LatitudeDeg, altitudeKm * 1000, inclinationDeg, ascentLossesMps);
                    if (!ascent.Reachable) continue;
                    double kg = PayloadCalculator.MaxPayloadKg(design, ascent.DeltaVMps);
                    if (kg > best.CapacityKg) best = new LaunchOption(rocket, site, kg);
                }
            }
            return best;
        }
    }

    /// <summary>A rocket a rival sells, its price per launch and where it flies from.</summary>
    public sealed class RivalVehicle
    {
        public RivalVehicle(RocketBlueprint blueprint, double priceMillions, params string[] siteIds)
        {
            Blueprint = blueprint;
            PriceMillions = priceMillions;
            Sites = LaunchSiteCatalog.All.Where(s => siteIds.Contains(s.Id)).ToList();
        }

        public RocketBlueprint Blueprint { get; }
        public string Name => Blueprint.Name;
        public double PriceMillions { get; }
        public IReadOnlyList<LaunchSite> Sites { get; }
    }

    /// <summary>Another company competing for the same contracts: it launches, builds satellites, or sells satellite services.</summary>
    public sealed class RivalCompany
    {
        /// <summary>Launches and satellite builds it has won and not finished.</summary>
        internal readonly List<ClientContract> Backlog = new List<ClientContract>();

        /// <summary>Services it is providing.</summary>
        internal readonly List<ClientContract> Services = new List<ClientContract>();

        public RivalCompany(string id, string name, string country, LogoDesign logo, string presetId, IEnumerable<RivalVehicle> vehicles)
        {
            Id = id;
            Name = name;
            Country = country;
            Logo = logo;
            PresetId = presetId;
            Vehicles = vehicles.ToList();
        }

        public string Id { get; }
        public string Name { get; }
        public string Country { get; }
        public LogoDesign Logo { get; }
        /// <summary>The real-company start it matches, or null for a fictional company.</summary>
        public string PresetId { get; }
        public IReadOnlyList<RivalVehicle> Vehicles { get; }

        /// <summary>Contract launches it can fly in a year.</summary>
        public int ContractLaunchesPerYear { get; set; } = 6;
        /// <summary>Launches for its own business (its constellation, its own missions).</summary>
        public double OwnLaunchesPerYear { get; set; }
        public double Reliability { get; set; } = 0.92;
        /// <summary>0 to 100. Clients pay more to fly with companies they trust.</summary>
        public double Reputation { get; set; } = 50;
        /// <summary>How it prices against its list price: below 1 undercuts.</summary>
        public double PriceFactor { get; set; } = 1;
        /// <summary>Sells spare room on its big rocket to small satellites going to sun-synchronous orbit.</summary>
        public bool OffersRideshare { get; set; }

        /// <summary>Heaviest satellite it builds for clients; 0 if it doesn't build satellites.</summary>
        public double SatelliteMaxKg { get; set; }
        /// <summary>Client satellites it can have in production at once.</summary>
        public int BuildsAtOnce { get; set; }

        /// <summary>Satellite services it sells (connectivity, imagery), and how many clients it can serve at once.</summary>
        public PayloadKind[] ServiceKinds { get; set; } = new PayloadKind[0];
        public int ServiceCapacity { get; set; }

        public bool Launches => Vehicles.Count > 0;
        public bool BuildsSatellites => SatelliteMaxKg > 0;
        public bool SellsServices => ServiceKinds.Length > 0;

        /// <summary>What it offers, in a few words.</summary>
        public string Offers
        {
            get
            {
                var parts = new List<string>();
                if (Launches) parts.Add(string.Join(", ", Vehicles.Select(v => v.Name)));
                if (BuildsSatellites) parts.Add($"satellites up to {(SatelliteMaxKg >= 1000 ? $"{SatelliteMaxKg / 1000:0.#} t" : $"{SatelliteMaxKg:N0} kg")}");
                if (SellsServices) parts.Add(string.Join(" and ", ServiceKinds.Select(k => k == PayloadKind.EarthImaging ? "imagery" : "connectivity")) + " service");
                return string.Join("; ", parts);
            }
        }

        internal int LaunchBacklog => Backlog.Count(c => c.Type == ContractType.Launch);
        internal int BuildBacklog => Backlog.Count(c => c.Type == ContractType.SatelliteBuild);

        public int LaunchesThisYear { get; internal set; }
        public int LaunchesTotal { get; internal set; }
        public int Failures { get; internal set; }
        public int ContractsWon { get; internal set; }
        public double ContractRevenueMillions { get; internal set; }
        /// <summary>Contracts won and still to fly, deliver or serve.</summary>
        public int BacklogCount => Backlog.Count + Services.Count;

        /// <summary>Its cheapest rocket that can do the job, with the site it would use.</summary>
        internal (RivalVehicle vehicle, LaunchSite site) CheapestFor(ClientContract contract)
        {
            foreach (var vehicle in Vehicles.OrderBy(v => v.PriceMillions))
            {
                var option = LaunchCapability.Best(new[] { vehicle.Blueprint }, vehicle.Sites, contract.AltitudeKm, contract.InclinationDeg);
                if (option.Exists && option.CapacityKg >= contract.PayloadKg) return (vehicle, option.Site);
            }
            return (null, null);
        }
    }

    /// <summary>The launch companies in the game world. Prices and rates are rough game estimates.</summary>
    public static class RivalCatalog
    {
        /// <summary>Reputation a company starts with; real companies start with their track record.</summary>
        public static double StartingReputation(string presetId)
        {
            switch (presetId)
            {
                case "spacex": return 95;
                case "rocketlab": return 80;
                case "blueorigin": return 55;
                case "firefly": return 50;
                case "isar": return 35;
                default: return 25;
            }
        }

        /// <summary>Every rival except the company the player runs.</summary>
        public static List<RivalCompany> Create(string playerPresetId)
        {
            var list = new List<RivalCompany>();

            void AddPreset(string id, double price, int perYear, double own, double reliability, double priceFactor, bool rideshare = false)
            {
                if (id == playerPresetId) return;
                var preset = CompanyPresets.Get(id);
                var rockets = preset.CreateRockets();
                var vehicles = rockets.Select(r => new RivalVehicle(r, price, preset.HomeSiteIds.ToArray()));
                list.Add(new RivalCompany(id, preset.Name, preset.HqCountry, preset.Logo, id, vehicles)
                {
                    ContractLaunchesPerYear = perYear,
                    OwnLaunchesPerYear = own,
                    Reliability = reliability,
                    Reputation = StartingReputation(id),
                    PriceFactor = priceFactor,
                    OffersRideshare = rideshare,
                });
            }

            AddPreset("spacex", 70, 30, 140, 0.99, 1.0, rideshare: true);
            var spacex = list.FirstOrDefault(r => r.Id == "spacex");
            if (spacex != null)
            {
                // Sells connectivity from its own constellation.
                spacex.ServiceKinds = new[] { PayloadKind.Communications };
                spacex.ServiceCapacity = 8;
            }
            AddPreset("rocketlab", 8.5, 18, 2, 0.95, 0.97);
            AddPreset("blueorigin", 95, 8, 3, 0.9, 0.92);
            AddPreset("firefly", 15, 6, 1, 0.86, 0.95);
            AddPreset("isar", 12, 4, 0.5, 0.8, 0.9);

            var hired = LaunchMarket.Vehicles();
            var palette = LogoPalette.Colors;
            list.Add(new RivalCompany("kestrel", "Kestrel Launch Services", "United Kingdom",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Comet, palette[3], palette[10], true, "Kestrel Launch Services"), null,
                new[] { new RivalVehicle(Renamed(hired[0], "Kestrel"), 8.5, "saxavord") })
            {
                ContractLaunchesPerYear = 8, Reliability = 0.9, Reputation = 45, PriceFactor = 0.95,
            });
            list.Add(new RivalCompany("meridian", "Meridian Orbital", "France",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Trajectory, palette[1], palette[5], false, "Meridian Orbital"), null,
                new[] { new RivalVehicle(Renamed(hired[1], "Meridian M2"), 62, "kourou") })
            {
                ContractLaunchesPerYear = 10, OwnLaunchesPerYear = 1, Reliability = 0.95, Reputation = 70, PriceFactor = 1.0,
            });
            list.Add(new RivalCompany("atlasridge", "Atlas Ridge Heavy Lift", "United States",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Starburst, palette[7], palette[10], true, "Atlas Ridge Heavy Lift"), null,
                new[] { new RivalVehicle(Renamed(hired[2], "Ridgeline Heavy"), 115, "cape-canaveral") })
            {
                ContractLaunchesPerYear = 4, Reliability = 0.93, Reputation = 65, PriceFactor = 1.0,
            });

            // Satellite builders and service operators (all fictional).
            list.Add(new RivalCompany("kettleby", "Kettleby Spacecraft", "United Kingdom",
                new LogoDesign(LogoShape.Square, LogoSymbol.Satellite, palette[5], palette[10], false, "Kettleby Spacecraft"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 1_500, BuildsAtOnce = 4, Reliability = 0.9, Reputation = 60, PriceFactor = 1.0,
            });
            list.Add(new RivalCompany("novaform", "Novaform Systems", "United States",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Constellation, palette[8], palette[10], true, "Novaform Systems"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 6_000, BuildsAtOnce = 5, Reliability = 0.93, Reputation = 75, PriceFactor = 1.08,
            });
            list.Add(new RivalCompany("lindqvist", "Lindqvist Orbital", "Sweden",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Orbit, palette[2], palette[10], false, "Lindqvist Orbital"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 300, BuildsAtOnce = 3, Reliability = 0.85, Reputation = 45, PriceFactor = 0.9,
            });
            list.Add(new RivalCompany("skyweave", "Skyweave Networks", "United States",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Globe, palette[4], palette[10], true, "Skyweave Networks"), null,
                new RivalVehicle[0])
            {
                ServiceKinds = new[] { PayloadKind.Communications }, ServiceCapacity = 10, Reliability = 0.95, Reputation = 70, PriceFactor = 1.0,
            });
            list.Add(new RivalCompany("brightwater", "Brightwater Earth Data", "Canada",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Star, palette[6], palette[10], false, "Brightwater Earth Data"), null,
                new RivalVehicle[0])
            {
                ServiceKinds = new[] { PayloadKind.EarthImaging }, ServiceCapacity = 8, Reliability = 0.95, Reputation = 60, PriceFactor = 0.95,
            });
            return list;
        }

        private static RocketBlueprint Renamed(RocketBlueprint hired, string name)
        {
            var copy = hired.Clone();
            copy.Name = name;
            copy.HirePriceMillions = null;
            return copy;
        }
    }
}
