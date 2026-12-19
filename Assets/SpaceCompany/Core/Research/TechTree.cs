using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Research
{
    /// <summary>The six branches of the science tree.</summary>
    public enum TechBranch
    {
        Propulsion,
        Structures,
        Guidance,
        Satellites,
        /// <summary>What satellites carry: antennas, cameras, processors, links, and the ground network.</summary>
        Payloads,
        HumanFlight,
    }

    /// <summary>One node of the science tree: costs science and time, needs other nodes first.</summary>
    public sealed class TechNode
    {
        public TechNode(string id, string name, TechBranch branch, int era, double scienceCost, int months,
            string[] requires, string effect)
        {
            Id = id;
            Name = name;
            Branch = branch;
            Era = era;
            ScienceCost = scienceCost;
            Months = months;
            Requires = requires ?? new string[0];
            Effect = effect;
        }

        public string Id { get; }
        public string Name { get; }
        public TechBranch Branch { get; }

        /// <summary>1 foundations, 2 orbital industry, 3 deep space.</summary>
        public int Era { get; }

        public double ScienceCost { get; }
        public int Months { get; }
        public IReadOnlyList<string> Requires { get; }

        /// <summary>What knowing it lets the company do, in a sentence.</summary>
        public string Effect { get; }

        /// <summary>Not used by anything yet: placeholder for later builds.</summary>
        public bool IsFuture => Effect.StartsWith("Later:", StringComparison.Ordinal);
    }

    /// <summary>Node ids the code checks, so a typo fails to compile instead of silently never unlocking.</summary>
    public static class Tech
    {
        public const string KeroseneEngines = "kerosene-engines";
        public const string VacuumNozzles = "vacuum-nozzles";
        public const string MediumKerosene = "medium-kerosene";
        public const string HydrogenEngines = "hydrogen-engines";
        public const string MethaneEngines = "methane-engines";
        public const string ThrottleRestart = "throttle-restart";
        public const string TurbopumpRefinements = "turbopump-refinements";
        public const string PrintedEngines = "printed-engines";
        public const string StagedCombustion = "staged-combustion";
        public const string DensifiedPropellants = "densified-propellants";
        public const string FullFlow = "full-flow";
        public const string NuclearThermal = "nuclear-thermal";

        public const string Staging = "staging";
        public const string SteelTanks = "steel-tanks";
        public const string AlLiTanks = "al-li-tanks";
        public const string CompositeTanks = "composite-tanks";
        public const string FrictionStirWelding = "friction-stir-welding";
        public const string AutomatedProduction = "automated-production";
        public const string CompositeStructures = "composite-structures";
        public const string LandingLegs = "landing-legs";
        public const string RapidReuse = "rapid-reuse";
        public const string OrbitalRefuelling = "orbital-refuelling";

        public const string Telemetry = "telemetry";
        public const string AscentProfiles = "ascent-profiles";
        public const string ClosedLoopGuidance = "closed-loop-guidance";
        public const string FaultTolerantAvionics = "fault-tolerant-avionics";
        public const string RangeAutomation = "range-automation";
        public const string AutonomousLanding = "autonomous-landing";
        public const string AutonomousDocking = "autonomous-docking";
        public const string DeepSpaceNavigation = "deep-space-navigation";

        public const string CubeSats = "cubesats";
        public const string SmallBus = "small-bus";
        public const string GroundStations = "ground-stations";
        public const string Imaging = "imaging";
        public const string Comms = "comms";
        public const string MediumBus = "medium-bus";
        public const string LargeBus = "large-bus";
        public const string LaserLinks = "laser-links";
        public const string DeployableArrays = "deployable-arrays";
        public const string ElectricPropulsion = "electric-propulsion";
        public const string RadHard = "rad-hard";
        public const string HighEfficiencyPower = "high-efficiency-power";
        public const string IonEngines = "ion-engines";
        public const string PhasedArrays = "phased-arrays";
        public const string DigitalPayloads = "digital-payloads";
        public const string HighResOptics = "high-res-optics";
        public const string MultibeamArrays = "multibeam-arrays";
        public const string Radar = "radar";
        public const string LunarRelay = "lunar-relay";
        public const string SatelliteProductionLine = "satellite-production-line";
        public const string CollisionAvoidance = "collision-avoidance";
        public const string OrbitalServicing = "orbital-servicing";
        public const string ScienceRacks = "science-racks";
        public const string NetworkSoftware = "network-software";
        public const string FrequencyReuse = "frequency-reuse";
        public const string UserTerminals = "user-terminals";
        public const string ImageryAnalytics = "imagery-analytics";

        public const string LifeSupport = "life-support";
        public const string SuborbitalCapsule = "suborbital-capsule";
        public const string CrewCapsule = "crew-capsule";
        public const string StationModules = "station-modules";
        public const string CargoSpacecraft = "cargo-spacecraft";
        public const string LunarLander = "lunar-lander";
        public const string SurfaceHabitats = "surface-habitats";
        public const string InSituResources = "in-situ-resources";
    }

    /// <summary>
    /// The science tree: six branches across three eras. Nearly every node changes what the company can build or
    /// what its things cost and do; the human flight and deep-space nodes open bids on the big programmes.
    /// A few nodes marked "Later:" are placeholders for later builds.
    /// </summary>
    public static class TechTree
    {
        private static readonly Dictionary<string, TechNode> ById = new Dictionary<string, TechNode>();

        public static IReadOnlyList<TechNode> All { get; } = Build();

        public static TechNode Get(string id) =>
            ById.TryGetValue(id, out var node) ? node : throw new ArgumentException("Unknown tech: " + id, nameof(id));

        public static bool Exists(string id) => ById.ContainsKey(id);

        public static string BranchName(TechBranch branch)
        {
            switch (branch)
            {
                case TechBranch.Propulsion: return "Propulsion";
                case TechBranch.Structures: return "Structures and reuse";
                case TechBranch.Guidance: return "Guidance and operations";
                case TechBranch.Satellites: return "Satellites";
                case TechBranch.Payloads: return "Payloads";
                default: return "Human flight";
            }
        }

        /// <summary>
        /// How far down its chain of prerequisites a node sits: 0 for a node that needs nothing, otherwise one more than
        /// the deepest node it needs. The research screen lays nodes out left to right by it.
        /// </summary>
        public static int Depth(TechNode node)
        {
            if (DepthCache.TryGetValue(node.Id, out int depth)) return depth;
            depth = 0;
            foreach (var id in node.Requires) depth = System.Math.Max(depth, Depth(Get(id)) + 1);
            DepthCache[node.Id] = depth;
            return depth;
        }

        private static readonly Dictionary<string, int> DepthCache = new Dictionary<string, int>();

        /// <summary>Nodes that need this one.</summary>
        public static IEnumerable<TechNode> Unlocks(TechNode node)
        {
            foreach (var other in All)
            {
                foreach (var id in other.Requires)
                {
                    if (id == node.Id)
                    {
                        yield return other;
                        break;
                    }
                }
            }
        }

        public static string EraName(int era) =>
            era == 1 ? "Foundations" : era == 2 ? "Orbital industry" : "Deep space";

        /// <summary>Which nodes an engine needs. Real engines belong to their makers and need none.</summary>
        public static IReadOnlyList<string> EngineRequirements(string engineId)
        {
            switch (engineId)
            {
                case "pip": return new[] { Tech.KeroseneEngines };
                case "pip-v": return new[] { Tech.KeroseneEngines, Tech.VacuumNozzles };
                case "corvid": return new[] { Tech.MediumKerosene };
                case "corvid-v": return new[] { Tech.MediumKerosene, Tech.VacuumNozzles };
                case "halyard": return new[] { Tech.HydrogenEngines };
                case "tempest": return new[] { Tech.MethaneEngines };
                case "tempest-v": return new[] { Tech.MethaneEngines, Tech.VacuumNozzles };
                default: return new string[0];
            }
        }

        private static List<TechNode> Build()
        {
            var nodes = new List<TechNode>();
            void Add(string id, string name, TechBranch branch, int era, double cost, int months, string effect, params string[] requires)
            {
                var node = new TechNode(id, name, branch, era, cost, months, requires, effect);
                nodes.Add(node);
                ById[id] = node;
            }

            const TechBranch P = TechBranch.Propulsion, S = TechBranch.Structures, G = TechBranch.Guidance,
                T = TechBranch.Satellites, Y = TechBranch.Payloads, H = TechBranch.HumanFlight;

            // Propulsion: engines, and getting more out of them.
            Add(Tech.KeroseneEngines, "Small kerosene engines", P, 1, 25, 2, "Build the Pip engine for small launchers.");
            Add(Tech.VacuumNozzles, "Vacuum nozzles", P, 1, 30, 2, "Vacuum versions of your engines for upper stages.", Tech.KeroseneEngines);
            Add(Tech.MediumKerosene, "Medium kerosene engines", P, 1, 40, 3, "Build the Corvid booster engine.", Tech.KeroseneEngines);
            Add(Tech.TurbopumpRefinements, "Turbopump refinements", P, 1, 30, 2, "Simpler, sturdier pumps: engines you build cost 10% less.", Tech.KeroseneEngines);
            Add(Tech.HydrogenEngines, "Cryogenic hydrogen", P, 2, 90, 6, "Build the efficient Halyard hydrogen upper-stage engine.", Tech.VacuumNozzles);
            Add(Tech.MethaneEngines, "Methane engines", P, 2, 110, 6, "Build the big Tempest methane engines.", Tech.MediumKerosene);
            Add(Tech.ThrottleRestart, "Throttling and restarts", P, 2, 70, 4, "Engines throttle deep and relight: your rockets fail 20% less often and lose 50 m/s less on the way up.", Tech.MediumKerosene);
            Add(Tech.PrintedEngines, "3D-printed engine parts", P, 2, 100, 6, "Injectors and chambers printed in one piece: engines you build cost 20% less.", Tech.TurbopumpRefinements);
            Add(Tech.StagedCombustion, "Staged combustion", P, 2, 130, 7, "Burn the pump exhaust too: engines get 3% more out of their propellant.", Tech.MediumKerosene, Tech.ThrottleRestart);
            Add(Tech.DensifiedPropellants, "Densified propellants", P, 2, 90, 5, "Chilled propellant packs tighter: tanks weigh 5% less.", Tech.ThrottleRestart);
            Add(Tech.FullFlow, "Full-flow methane", P, 3, 260, 14, "Very high-pressure methane cycles: engines get another 4% more out of their propellant.", Tech.MethaneEngines, Tech.StagedCombustion);
            Add(Tech.NuclearThermal, "Nuclear thermal", P, 3, 400, 24, "Later: nuclear stages for deep space.", Tech.HydrogenEngines);

            // Structures: lighter, cheaper rockets.
            Add(Tech.Staging, "Fairings and staging", S, 1, 20, 2, "Rockets with three or four stages (two without it).");
            Add(Tech.SteelTanks, "Welded steel tanks", S, 1, 25, 2, "Tanks cost 30% less to build.");
            Add(Tech.FrictionStirWelding, "Friction-stir welding", S, 1, 30, 2, "Stronger seams with less rework: tanks cost another 15% less.", Tech.SteelTanks);
            Add(Tech.AlLiTanks, "Aluminium-lithium tanks", S, 2, 80, 5, "Tanks weigh 15% less.", Tech.SteelTanks);
            Add(Tech.CompositeTanks, "Carbon-composite tanks", S, 2, 100, 6, "Tanks weigh 25% less.", Tech.AlLiTanks);
            Add(Tech.CompositeStructures, "Composite interstages", S, 2, 90, 5, "Interstages, plumbing and avionics bays weigh 30% less.", Tech.AlLiTanks);
            Add(Tech.AutomatedProduction, "Automated rocket production", S, 2, 110, 6, "Robots on the line: rockets cost 12% less to build.", Tech.Staging, Tech.FrictionStirWelding);
            Add(Tech.LandingLegs, "Booster landing legs", S, 2, 120, 8, "Later: land and refly first stages.", Tech.AlLiTanks, Tech.ThrottleRestart);
            Add(Tech.RapidReuse, "Rapid full reuse", S, 3, 300, 18, "Later: fly whole rockets again within days.", Tech.LandingLegs);
            Add(Tech.OrbitalRefuelling, "Orbital refuelling", S, 3, 280, 16, "Later: top up stages in orbit.", Tech.CompositeTanks);

            // Guidance and operations: getting to orbit reliably, then docking and deep space.
            Add(Tech.Telemetry, "Telemetry and range safety", G, 1, 15, 1, "Fly your own rockets from a launch site.");
            Add(Tech.AscentProfiles, "Optimised ascent profiles", G, 1, 35, 3, "Lose 100 m/s less on the way to orbit, so rockets carry more.", Tech.Telemetry);
            Add(Tech.ClosedLoopGuidance, "Closed-loop guidance", G, 2, 80, 4, "Steer by what the rocket is actually doing: lose another 50 m/s on the way up.", Tech.AscentProfiles);
            Add(Tech.FaultTolerantAvionics, "Fault-tolerant avionics", G, 2, 90, 5, "Triple computers that outvote a fault: your rockets fail 15% less often.", Tech.Telemetry);
            Add(Tech.RangeAutomation, "Automated range operations", G, 2, 70, 4, "Autonomous flight safety and a smaller launch crew: launch operations cost 25% less.", Tech.Telemetry);
            Add(Tech.AutonomousDocking, "Autonomous docking", G, 2, 160, 9, "Spacecraft that find and dock with a station by themselves. Needed for station and gateway work.", Tech.AscentProfiles);
            Add(Tech.AutonomousLanding, "Autonomous landing", G, 2, 110, 8, "Later: guide boosters back to a pad or a ship.", Tech.AscentProfiles, Tech.ThrottleRestart);
            Add(Tech.DeepSpaceNavigation, "Deep-space navigation", G, 3, 300, 18, "Find your way to the Moon and back. Needed for Lunar Gateway and Moon base work.", Tech.AutonomousDocking);

            // Satellites: the spacecraft itself. Each part node unlocks a choice in the satellite designer.
            Add(Tech.CubeSats, "CubeSats", T, 1, 15, 1, "Build satellites up to 50 kg.");
            Add(Tech.SmallBus, "Small satellite bus", T, 1, 35, 3, "Build satellites up to 500 kg.", Tech.CubeSats);
            Add(Tech.DeployableArrays, "Deployable solar arrays", T, 1, 30, 2, "Satellite part: solar wings that unfold in orbit. 15% more capacity, 10% more imaging income.", Tech.SmallBus);
            Add(Tech.MediumBus, "Medium satellite bus", T, 2, 90, 6, "Build satellites up to 3 tonnes.", Tech.SmallBus);
            Add(Tech.LargeBus, "Large satellite bus", T, 2, 140, 8, "Build satellites up to 8 tonnes, big enough for geostationary orbit.", Tech.MediumBus);
            Add(Tech.SatelliteProductionLine, "Satellite production line", T, 2, 100, 6, "Build satellites like cars: they cost 15% less.", Tech.SmallBus);
            Add(Tech.ElectricPropulsion, "Electric propulsion", T, 2, 85, 5, "Satellite part: Hall-effect thrusters keep a satellite in its slot for 10 years instead of 7.", Tech.SmallBus);
            Add(Tech.RadHard, "Radiation-hardened electronics", T, 2, 75, 5, "Satellite part: survives the radiation belts. Medium-orbit satellites live their full life instead of half, others 10% longer.", Tech.SmallBus);
            Add(Tech.HighEfficiencyPower, "High-efficiency power", T, 2, 90, 6, "Satellite part: triple-junction solar cells and better batteries. 30% more capacity, 20% more imaging income.", Tech.DeployableArrays);
            Add(Tech.CollisionAvoidance, "Autonomous collision avoidance", T, 2, 80, 5, "Satellites dodge debris by themselves: every new satellite lasts 10% longer.", Tech.ElectricPropulsion);
            Add(Tech.IonEngines, "High-power ion engines", T, 3, 200, 10, "Satellite part: ion engines with fuel for 15 years of station keeping. Needed for gateway power and propulsion work.", Tech.ElectricPropulsion);
            Add(Tech.OrbitalServicing, "On-orbit servicing", T, 3, 240, 12, "Tugs that refuel and repair your satellites: every new satellite lasts 20% longer.", Tech.CollisionAvoidance, Tech.AutonomousDocking);
            Add(Tech.LunarRelay, "Lunar relay network", T, 3, 300, 16, "Relay satellites around the Moon. Needed for Moon base communications work.", Tech.LaserLinks, Tech.DeepSpaceNavigation);

            // Payloads: what satellites carry, and the ground network they talk to.
            Add(Tech.GroundStations, "Ground stations", Y, 1, 30, 2, "Run your own ground network: imaging earns full income instead of 60%, network gateways cost less.");
            Add(Tech.ScienceRacks, "Microgravity science racks", Y, 1, 30, 2, "Experiment racks and small instruments for space stations. Needed for station science work.", Tech.CubeSats);
            Add(Tech.Imaging, "Imaging and weather payloads", Y, 2, 70, 5, "Earth observation satellites that sell images and weather data.", Tech.SmallBus);
            Add(Tech.Comms, "Communications payloads", Y, 2, 80, 5, "Communications satellites that sell connectivity through your network.", Tech.SmallBus);
            Add(Tech.NetworkSoftware, "Network operations software", Y, 2, 70, 4, "Self-service apps and automated fault finding: network customer support costs 25% less.", Tech.Comms);
            Add(Tech.FrequencyReuse, "Frequency reuse", Y, 2, 100, 6, "Neighbouring beams share frequencies: 10% more network capacity from every satellite.", Tech.Comms);
            Add(Tech.ImageryAnalytics, "Imagery analytics", Y, 2, 80, 5, "Sell answers, not just pictures: imaging satellites earn 20% more.", Tech.Imaging);
            Add(Tech.PhasedArrays, "Phased-array antennas", Y, 2, 100, 6, "Satellite part: beams steered electronically. 35% more capacity, and dishes work lower in the sky, so each satellite covers more ground.", Tech.Comms);
            Add(Tech.DigitalPayloads, "On-board processing", Y, 2, 110, 6, "Satellite part: a digital payload that routes traffic in orbit. 20% more capacity and a quicker connection.", Tech.Comms);
            Add(Tech.HighResOptics, "High-resolution optics", Y, 2, 90, 6, "Satellite part: a sharper telescope. Imaging satellites earn 45% more.", Tech.Imaging);
            Add(Tech.UserTerminals, "Mass-produced user terminals", Y, 2, 90, 5, "Flat-panel dishes off a production line: the dish you give each new customer costs 40% less.", Tech.PhasedArrays);
            Add(Tech.LaserLinks, "Laser inter-satellite links", Y, 3, 220, 12, "Satellite part: satellites pass traffic to each other by laser. The quickest connection, and 10% more capacity.", Tech.PhasedArrays);
            Add(Tech.MultibeamArrays, "Multibeam V-band arrays", Y, 3, 240, 12, "Satellite part: hundreds of narrow beams on new frequencies. 90% more capacity and the widest coverage.", Tech.PhasedArrays, Tech.DigitalPayloads);
            Add(Tech.Radar, "Synthetic aperture radar", Y, 3, 200, 10, "Satellite part: radar that sees through clouds and at night. Imaging satellites earn 90% more.", Tech.HighResOptics);

            // Human flight: what the big station and Moon programmes ask for.
            Add(Tech.LifeSupport, "Life support basics", H, 1, 40, 4, "Keep people alive in a sealed cabin. Needed for station life-support work.");
            Add(Tech.SuborbitalCapsule, "Suborbital capsule", H, 1, 70, 6, "Later: short tourist flights to the edge of space.", Tech.LifeSupport);
            Add(Tech.CargoSpacecraft, "Cargo spacecraft", H, 2, 140, 8, "Uncrewed supply ships that dock with a station. Needed for station and gateway cargo work.", Tech.AutonomousDocking);
            Add(Tech.CrewCapsule, "Orbital crew capsule", H, 2, 180, 12, "Fly crews to orbit. Needed for station crew transport work.", Tech.SuborbitalCapsule, Tech.AscentProfiles);
            Add(Tech.StationModules, "Station modules", H, 2, 180, 10, "Pressurised modules people live and work in. Needed to build station and gateway modules.", Tech.LifeSupport, Tech.MediumBus);
            Add(Tech.LunarLander, "Lunar lander", H, 3, 350, 20, "Land cargo on the Moon. Needed for Moon base lander work.", Tech.DeepSpaceNavigation, Tech.ThrottleRestart);
            Add(Tech.SurfaceHabitats, "Surface habitats", H, 3, 400, 24, "Shelters for crews on the Moon. Needed for the Moon base habitat.", Tech.LunarLander, Tech.StationModules);
            Add(Tech.InSituResources, "In-situ resource use", H, 3, 320, 18, "Make oxygen and water from lunar soil. Needed for the Moon base resource plant.", Tech.SurfaceHabitats);
            return nodes;
        }
    }
}
