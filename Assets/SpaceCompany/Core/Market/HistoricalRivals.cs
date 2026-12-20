using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Market
{
    /// <summary>
    /// The companies of a game that starts in 1961: young rocket and spacecraft firms living off government work. All of them
    /// are fictional. Money is in today's dollars, like the rest of the game; figures are rough game estimates.
    /// </summary>
    public static class HistoricalRivals
    {
        public static List<RivalCompany> Create()
        {
            var list = new List<RivalCompany>();
            var palette = LogoPalette.Colors;
            var hired = LaunchMarket.Vehicles(World.GameEra.SpaceRace);

            var hartwell = new RivalCompany("hartwell", "Hartwell Rocket Company", "United States",
                new LogoDesign(LogoShape.Shield, LogoSymbol.Chevrons, palette[7], palette[10], true, "Hartwell Rocket Company"), null,
                new[] { new RivalVehicle(RivalCatalog.Renamed(hired[1], "Hartwell Thrush"), 24, "cape-canaveral", "vandenberg") { HeritageFlights = 12 } })
            {
                ContractLaunchesPerYear = 8, OwnLaunchesPerYear = 1, Reliability = 0.88, Reputation = 55, PriceFactor = 1.0,
                About = "Built missiles for the Air Force and now sells its medium rocket to NASA and anyone else with a satellite.",
                EngineMaker = "hartwell",
                StartingBooks = () => RivalCatalog.Books(cash: 260, premium: 300, listed: true, growth: 1.06,
                    revenue: ("Missile and government work", 28), costs: ("Production and launch crews", 22), research: 3,
                    contractRevenue: 3, contractCosts: 2.2,
                    assets: new[] { RivalCatalog.Asset("Rocket plant", AssetKind.Facility, 300, 25), RivalCatalog.Asset("Launch complexes", AssetKind.LaunchInfrastructure, 180, 20) }),
            };
            hartwell.Pads.Add(("cape-canaveral", 2));
            hartwell.Pads.Add(("vandenberg", 1));
            hartwell.Buildings[FacilityKind.RocketFactory] = ModuleCatalog.StarterSet(FacilityKind.RocketFactory, 2).ToList();
            hartwell.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 1).ToList();
            hartwell.Buildings[FacilityKind.ResearchLab] = new List<string>();
            hartwell.KnownTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.Staging, Tech.SteelTanks, Tech.Telemetry });
            list.Add(hartwell);

            var calloway = new RivalCompany("calloway", "Calloway Astronautics", "United States",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Starburst, palette[1], palette[10], true, "Calloway Astronautics"), null,
                new[]
                {
                    new RivalVehicle(RivalCatalog.Renamed(hired[2], "Calloway Bulwark"), 75, "cape-canaveral") { HeritageFlights = 4 },
                    // A hydrogen upper stage for high orbits, and a giant for the heaviest loads (stations, the Moon).
                    new RivalVehicle(new RocketBlueprint("Calloway Bulwark-H", new[]
                    {
                        new StageBlueprint("corvid", 3, 150), new StageBlueprint("halyard", 1, 15),
                    }), 95, "cape-canaveral"),
                    new RivalVehicle(new RocketBlueprint("Calloway Goliath", new[]
                    {
                        new StageBlueprint("corvid", 12, 550), new StageBlueprint("corvid-v", 1, 110),
                    }), 190, "cape-canaveral"),
                })
            {
                ContractLaunchesPerYear = 4, Reliability = 0.85, Reputation = 50, PriceFactor = 1.0,
                About = "Turned a heavy missile into a space launcher. Its big rocket is new and still has teething troubles.",
                EngineMaker = "calloway",
                StartingBooks = () => RivalCatalog.Books(cash: 400, premium: 450, listed: true, growth: 1.05,
                    revenue: ("Missile contracts", 45), costs: ("Production and launch crews", 36), research: 5,
                    contractRevenue: 2, contractCosts: 1.5,
                    assets: new[] { RivalCatalog.Asset("Plant and engine test site", AssetKind.Facility, 500, 25), RivalCatalog.Asset("Florida launch complex", AssetKind.LaunchInfrastructure, 250, 20) },
                    debt: 150),
            };
            calloway.Pads.Add(("cape-canaveral", 2));
            calloway.Buildings[FacilityKind.RocketFactory] = ModuleCatalog.StarterSet(FacilityKind.RocketFactory, 2).ToList();
            calloway.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 1).ToList();
            calloway.Buildings[FacilityKind.ResearchLab] = ModuleCatalog.StarterSet(FacilityKind.ResearchLab, 1).ToList();
            calloway.KnownTech.AddRange(new[]
            {
                Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.TurbopumpRefinements, Tech.Staging, Tech.SteelTanks, Tech.Telemetry,
                Tech.AscentProfiles,
            });
            list.Add(calloway);

            var ashby = new RivalCompany("ashby", "Ashby Rocket Works", "United States",
                new LogoDesign(LogoShape.Circle, LogoSymbol.Comet, palette[3], palette[10], false, "Ashby Rocket Works"), null,
                new[] { new RivalVehicle(RivalCatalog.Renamed(hired[0], "Ashby Sprite"), 7, "wallops") { HeritageFlights = 3 } })
            {
                ContractLaunchesPerYear = 6, Reliability = 0.86, Reputation = 40, PriceFactor = 0.95,
                About = "A small Virginia outfit flying a light rocket from Wallops Island for science payloads and university satellites.",
                EngineSupplier = EngineCatalog.CorvaneId,
                StartingBooks = () => RivalCatalog.Books(cash: 40, premium: 60, listed: false, growth: 1.05,
                    revenue: ("Sounding rockets and science work", 2.5), costs: ("Staff and test range", 2.6), research: 0.5,
                    contractRevenue: 0.5, contractCosts: 0.35, assets: new[] { RivalCatalog.Asset("Workshops and launch rail", AssetKind.Facility, 25, 15) }),
            };
            ashby.Pads.Add(("wallops", 1));
            ashby.Buildings[FacilityKind.RocketFactory] = new List<string>();
            ashby.KnownTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.Staging, Tech.Telemetry });
            list.Add(ashby);

            var brennan = new RivalCompany("brennan", "Brennan Electronics", "United States",
                new LogoDesign(LogoShape.Square, LogoSymbol.Satellite, palette[5], palette[10], true, "Brennan Electronics"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 700, BuildsAtOnce = 4, Reliability = 0.85, Reputation = 60, PriceFactor = 1.05,
                Kind = "Satellite manufacturer",
                About = "Radio and radar maker that builds weather, relay and science satellites for NASA and the military.",
                StartingBooks = () => RivalCatalog.Books(cash: 220, premium: 350, listed: true, growth: 1.05,
                    revenue: ("Electronics and spacecraft", 30), costs: ("Staff and production", 24), research: 3,
                    contractRevenue: 2.5, contractCosts: 1.9,
                    assets: new[] { RivalCatalog.Asset("Plants and test chambers", AssetKind.Facility, 350, 25) }),
            };
            brennan.Buildings[FacilityKind.SatelliteFactory] = ModuleCatalog.StarterSet(FacilityKind.SatelliteFactory, 2).ToList();
            brennan.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 1).ToList();
            brennan.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Comms, Tech.Imaging });
            list.Add(brennan);

            var ashdown = new RivalCompany("ashdown", "Ashdown Space Systems", "United Kingdom",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Orbit, palette[2], palette[10], false, "Ashdown Space Systems"), null,
                new RivalVehicle[0])
            {
                SatelliteMaxKg = 250, BuildsAtOnce = 2, Reliability = 0.82, Reputation = 45, PriceFactor = 0.92,
                Kind = "Satellite manufacturer",
                About = "British instrument maker building small science satellites for universities and European agencies.",
                StartingBooks = () => RivalCatalog.Books(cash: 30, premium: 70, listed: false, growth: 1.04,
                    revenue: ("Instruments and small satellites", 3.5), costs: ("Staff and workshops", 3.2), research: 0.6,
                    contractRevenue: 0.6, contractCosts: 0.45, assets: new[] { RivalCatalog.Asset("Workshop and clean room", AssetKind.Facility, 20, 15) }),
            };
            ashdown.Buildings[FacilityKind.SatelliteFactory] = new List<string> { ModuleCatalog.CleanRoom };
            ashdown.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations });
            list.Add(ashdown);

            var relay = new RivalCompany("atlanticrelay", "Atlantic Relay Corporation", "United States",
                new LogoDesign(LogoShape.Hexagon, LogoSymbol.Globe, palette[4], palette[10], true, "Atlantic Relay Corporation"), null,
                new RivalVehicle[0])
            {
                ServiceKinds = new[] { PayloadKind.Communications }, ServiceCapacity = 4, Reliability = 0.9, Reputation = 55, PriceFactor = 1.0,
                Kind = "Satellite operator",
                About = "A telephone company's space arm, set up to carry calls and television across the Atlantic by satellite.",
                StartingBooks = () => RivalCatalog.Books(cash: 180, premium: 200, listed: true, growth: 1.04,
                    revenue: ("Telephone and cable business", 12), costs: ("Operations", 9), research: 1,
                    assets: new[] { RivalCatalog.Asset("Ground stations", AssetKind.Equipment, 120, 15) }),
            };
            relay.Buildings[FacilityKind.MissionControl] = ModuleCatalog.StarterSet(FacilityKind.MissionControl, 1).ToList();
            relay.KnownTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Comms });
            // It buys relay satellites a pair at a time and books whoever bids lowest to launch them.
            relay.OrderPlan = new RivalOrderPlan
            {
                Kind = PayloadKind.Communications, Program = "Atlantic Relay", PayloadType = "Communications relay satellites",
                MinKg = 70, MaxKg = 170, MinCount = 1, MaxCount = 2, OrbitName = "Medium orbit", AltitudeKm = 5_000, InclinationDeg = 45,
                OrdersPerYear = 0.7, MaxSatellites = 12, MonthlyRevenuePerSatellite = 0.6,
            };
            list.Add(relay);

            var corvane = new RivalCompany("corvane", "Corvane Propulsion", "United States",
                new LogoDesign(LogoShape.Diamond, LogoSymbol.Chevrons, palette[0], palette[10], true, "Corvane Propulsion"), null,
                new RivalVehicle[0])
            {
                Reputation = 50, Kind = "Engine maker", EngineMaker = EngineCatalog.CorvaneId,
                About = "Young engine shop that sells its small Kite kerosene engine to anyone building a rocket. Ashby flies them.",
                StartingBooks = () => RivalCatalog.Books(cash: 60, premium: 120, listed: false, growth: 1.06,
                    revenue: ("Engine sales and test services", 4), costs: ("Staff, production and test stands", 3.2), research: 0.8,
                    assets: new[] { RivalCatalog.Asset("Test stands and engine shop", AssetKind.Facility, 50, 20) }),
            };
            corvane.Buildings[FacilityKind.RocketFactory] = new List<string> { ModuleCatalog.EngineShop };
            corvane.Buildings[FacilityKind.ResearchLab] = new List<string> { ModuleCatalog.TestStand };
            corvane.KnownTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.SteelTanks });
            list.Add(corvane);

            return list;
        }

        /// <summary>What the 1960s companies learn as the decades go by, in months after January 1961.</summary>
        public static readonly IReadOnlyList<(string rival, int months, string[] tech)> LaterTech = new (string, int, string[])[]
        {
            ("brennan", 6, new[] { Tech.DeployableArrays }),
            ("calloway", 12, new[] { Tech.HydrogenEngines, Tech.LifeSupport, Tech.SuborbitalCapsule }),
            ("hartwell", 18, new[] { Tech.AscentProfiles, Tech.DeepSpaceNavigation }),
            ("calloway", 20, new[] { Tech.CrewCapsule, Tech.DeepSpaceNavigation }),
            ("brennan", 30, new[] { Tech.MediumBus, Tech.RadHard, Tech.DeepSpaceNavigation }),
            ("calloway", 30, new[] { Tech.AutonomousDocking }),
            ("ashdown", 36, new[] { Tech.Imaging, Tech.Comms }),
            ("hartwell", 60, new[] { Tech.ThrottleRestart, Tech.LunarLander }),
            ("calloway", 72, new[] { Tech.ThrottleRestart, Tech.LunarLander }),
            ("brennan", 84, new[] { Tech.LargeBus }),
            ("calloway", 120, new[] { Tech.StationModules, Tech.ScienceRacks }),
            ("brennan", 120, new[] { Tech.ScienceRacks }),
            ("hartwell", 150, new[] { Tech.FaultTolerantAvionics, Tech.ClosedLoopGuidance }),
            ("brennan", 180, new[] { Tech.HighResOptics, Tech.ElectricPropulsion }),
            ("calloway", 204, new[] { Tech.CargoSpacecraft, Tech.LargeBus }),
            ("brennan", 216, new[] { Tech.Radar }),
            ("ashdown", 240, new[] { Tech.MediumBus, Tech.HighResOptics }),
            ("brennan", 300, new[] { Tech.SpaceTelescopes, Tech.OrbitalServicing, Tech.HighEfficiencyPower }),
            ("calloway", 300, new[] { Tech.LifeSupport, Tech.OrbitalServicing }),
            ("hartwell", 360, new[] { Tech.AlLiTanks, Tech.StagedCombustion }),
            ("brennan", 400, new[] { Tech.IonEngines, Tech.PhasedArrays }),
            ("calloway", 560, new[] { Tech.ClosedLoopLifeSupport }),
            ("brennan", 600, new[] { Tech.LaserLinks, Tech.LunarRelay }),
            ("hartwell", 660, new[] { Tech.LandingLegs, Tech.AutonomousLanding }),
        };
    }
}
