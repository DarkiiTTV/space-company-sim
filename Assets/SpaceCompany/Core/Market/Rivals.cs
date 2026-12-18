using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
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

    /// <summary>Another launch company competing for the same contracts.</summary>
    public sealed class RivalCompany
    {
        internal readonly List<LaunchContract> Backlog = new List<LaunchContract>();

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

        public int LaunchesThisYear { get; internal set; }
        public int LaunchesTotal { get; internal set; }
        public int Failures { get; internal set; }
        public int ContractsWon { get; internal set; }
        public double ContractRevenueMillions { get; internal set; }
        public int BacklogCount => Backlog.Count;

        /// <summary>Its cheapest rocket that can do the job, with the site it would use.</summary>
        internal (RivalVehicle vehicle, LaunchSite site) CheapestFor(LaunchContract contract)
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
