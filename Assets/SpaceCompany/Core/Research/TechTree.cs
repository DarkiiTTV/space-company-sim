using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Research
{
    /// <summary>The five branches of the science tree.</summary>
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
        public const string FullFlow = "full-flow";
        public const string NuclearThermal = "nuclear-thermal";

        public const string Staging = "staging";
        public const string SteelTanks = "steel-tanks";
        public const string AlLiTanks = "al-li-tanks";
        public const string CompositeTanks = "composite-tanks";
        public const string LandingLegs = "landing-legs";
        public const string RapidReuse = "rapid-reuse";
        public const string OrbitalRefuelling = "orbital-refuelling";

        public const string Telemetry = "telemetry";
        public const string AscentProfiles = "ascent-profiles";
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

        public const string LifeSupport = "life-support";
        public const string SuborbitalCapsule = "suborbital-capsule";
        public const string CrewCapsule = "crew-capsule";
        public const string StationModules = "station-modules";
        public const string LunarLander = "lunar-lander";
        public const string SurfaceHabitats = "surface-habitats";
    }

    /// <summary>
    /// The science tree from the design doc: five branches across three eras. Era 1 and 2 nodes change
    /// what the company can build today; most era 3 nodes are placeholders for later builds.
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

            Add(Tech.KeroseneEngines, "Small kerosene engines", P, 1, 25, 2, "Build the Pip engine for small launchers.");
            Add(Tech.VacuumNozzles, "Vacuum nozzles", P, 1, 30, 2, "Vacuum versions of your engines for upper stages.", Tech.KeroseneEngines);
            Add(Tech.MediumKerosene, "Medium kerosene engines", P, 1, 40, 3, "Build the Corvid booster engine.", Tech.KeroseneEngines);
            Add(Tech.HydrogenEngines, "Cryogenic hydrogen", P, 2, 90, 6, "Build the efficient Halyard hydrogen upper-stage engine.", Tech.VacuumNozzles);
            Add(Tech.MethaneEngines, "Methane engines", P, 2, 110, 6, "Build the big Tempest methane engines.", Tech.MediumKerosene);
            Add(Tech.ThrottleRestart, "Throttling and restarts", P, 2, 70, 4, "Engines throttle deep and relight: your rockets fail 20% less often and lose 50 m/s less on the way up.", Tech.MediumKerosene);
            Add(Tech.FullFlow, "Full-flow methane", P, 3, 260, 14, "Later: very high-pressure methane engines.", Tech.MethaneEngines);
            Add(Tech.NuclearThermal, "Nuclear thermal", P, 3, 400, 24, "Later: nuclear stages for deep space.", Tech.HydrogenEngines);

            Add(Tech.Staging, "Fairings and staging", S, 1, 20, 2, "Rockets with three or four stages (two without it).");
            Add(Tech.SteelTanks, "Welded steel tanks", S, 1, 25, 2, "Tanks cost 30% less to build.");
            Add(Tech.AlLiTanks, "Aluminium-lithium tanks", S, 2, 80, 5, "Tanks weigh 15% less.", Tech.SteelTanks);
            Add(Tech.CompositeTanks, "Carbon-composite tanks", S, 2, 100, 6, "Tanks weigh 25% less.", Tech.AlLiTanks);
            Add(Tech.LandingLegs, "Booster landing legs", S, 2, 120, 8, "Later: land and refly first stages.", Tech.AlLiTanks, Tech.ThrottleRestart);
            Add(Tech.RapidReuse, "Rapid full reuse", S, 3, 300, 18, "Later: fly whole rockets again within days.", Tech.LandingLegs);
            Add(Tech.OrbitalRefuelling, "Orbital refuelling", S, 3, 280, 16, "Later: top up stages in orbit.", Tech.CompositeTanks);

            Add(Tech.Telemetry, "Telemetry and range safety", G, 1, 15, 1, "Fly your own rockets from a launch site.");
            Add(Tech.AscentProfiles, "Optimised ascent profiles", G, 1, 35, 3, "Lose 100 m/s less on the way to orbit, so rockets carry more.", Tech.Telemetry);
            Add(Tech.AutonomousLanding, "Autonomous landing", G, 2, 110, 8, "Later: guide boosters back to a pad or a ship.", Tech.AscentProfiles, Tech.ThrottleRestart);
            Add(Tech.AutonomousDocking, "Autonomous docking", G, 3, 220, 12, "Later: servicing, refuelling and station visits.", Tech.AscentProfiles);
            Add(Tech.DeepSpaceNavigation, "Deep-space navigation", G, 3, 300, 18, "Later: missions to the Moon and beyond.", Tech.AutonomousDocking);

            // Satellites: the spacecraft itself. Each part node unlocks a choice in the satellite designer.
            Add(Tech.CubeSats, "CubeSats", T, 1, 15, 1, "Build satellites up to 50 kg.");
            Add(Tech.SmallBus, "Small satellite bus", T, 1, 35, 3, "Build satellites up to 500 kg.", Tech.CubeSats);
            Add(Tech.DeployableArrays, "Deployable solar arrays", T, 1, 30, 2, "Satellite part: solar wings that unfold in orbit. 15% more capacity, 10% more imaging income.", Tech.SmallBus);
            Add(Tech.MediumBus, "Medium satellite bus", T, 2, 90, 6, "Build satellites up to 3 tonnes.", Tech.SmallBus);
            Add(Tech.LargeBus, "Large satellite bus", T, 2, 140, 8, "Build satellites up to 8 tonnes, big enough for geostationary orbit.", Tech.MediumBus);
            Add(Tech.ElectricPropulsion, "Electric propulsion", T, 2, 85, 5, "Satellite part: Hall-effect thrusters keep a satellite in its slot for 10 years instead of 7.", Tech.SmallBus);
            Add(Tech.RadHard, "Radiation-hardened electronics", T, 2, 75, 5, "Satellite part: survives the radiation belts. Medium-orbit satellites live their full life instead of half, others 10% longer.", Tech.SmallBus);
            Add(Tech.HighEfficiencyPower, "High-efficiency power", T, 2, 90, 6, "Satellite part: triple-junction solar cells and better batteries. 30% more capacity, 20% more imaging income.", Tech.DeployableArrays);
            Add(Tech.IonEngines, "High-power ion engines", T, 3, 200, 10, "Satellite part: ion engines with fuel for 15 years of station keeping.", Tech.ElectricPropulsion);
            Add(Tech.LunarRelay, "Lunar relay network", T, 3, 300, 16, "Later: relay satellites around the Moon.", Tech.LaserLinks, Tech.DeepSpaceNavigation);

            // Payloads: what satellites carry, and the ground network they talk to.
            Add(Tech.GroundStations, "Ground stations", Y, 1, 30, 2, "Run your own ground network: imaging earns full income instead of 60%, network gateways cost less.");
            Add(Tech.Imaging, "Imaging and weather payloads", Y, 2, 70, 5, "Earth observation satellites that sell images and weather data.", Tech.SmallBus);
            Add(Tech.Comms, "Communications payloads", Y, 2, 80, 5, "Communications satellites that sell connectivity through your network.", Tech.SmallBus);
            Add(Tech.PhasedArrays, "Phased-array antennas", Y, 2, 100, 6, "Satellite part: beams steered electronically. 35% more capacity, and dishes work lower in the sky, so each satellite covers more ground.", Tech.Comms);
            Add(Tech.DigitalPayloads, "On-board processing", Y, 2, 110, 6, "Satellite part: a digital payload that routes traffic in orbit. 20% more capacity and a quicker connection.", Tech.Comms);
            Add(Tech.HighResOptics, "High-resolution optics", Y, 2, 90, 6, "Satellite part: a sharper telescope. Imaging satellites earn 45% more.", Tech.Imaging);
            Add(Tech.LaserLinks, "Laser inter-satellite links", Y, 3, 220, 12, "Satellite part: satellites pass traffic to each other by laser. The quickest connection, and 10% more capacity.", Tech.PhasedArrays);
            Add(Tech.MultibeamArrays, "Multibeam V-band arrays", Y, 3, 240, 12, "Satellite part: hundreds of narrow beams on new frequencies. 90% more capacity and the widest coverage.", Tech.PhasedArrays, Tech.DigitalPayloads);
            Add(Tech.Radar, "Synthetic aperture radar", Y, 3, 200, 10, "Satellite part: radar that sees through clouds and at night. Imaging satellites earn 90% more.", Tech.HighResOptics);

            Add(Tech.LifeSupport, "Life support basics", H, 1, 40, 4, "Later: keep people alive in a capsule.");
            Add(Tech.SuborbitalCapsule, "Suborbital capsule", H, 1, 70, 6, "Later: short tourist flights to the edge of space.", Tech.LifeSupport);
            Add(Tech.CrewCapsule, "Orbital crew capsule", H, 2, 180, 12, "Later: fly crews to orbit.", Tech.SuborbitalCapsule, Tech.AscentProfiles);
            Add(Tech.StationModules, "Station modules", H, 2, 220, 14, "Later: build your own space station.", Tech.CrewCapsule);
            Add(Tech.LunarLander, "Lunar lander", H, 3, 350, 20, "Later: land on the Moon.", Tech.CrewCapsule, Tech.DeepSpaceNavigation);
            Add(Tech.SurfaceHabitats, "Surface habitats", H, 3, 400, 24, "Later: stay on the Moon.", Tech.LunarLander);
            return nodes;
        }
    }
}
