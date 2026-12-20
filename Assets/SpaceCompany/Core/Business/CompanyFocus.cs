using System.Collections.Generic;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Business
{
    /// <summary>What kind of space company the player founds. Sets starting knowledge and strengths.</summary>
    public enum CompanyFocus
    {
        LaunchProvider,
        SatelliteManufacturer,
        SatelliteOperator,
        EarthObservation,
        PropulsionMaker,
        /// <summary>Sells seats on its own suborbital hops, later trips to orbit and station visits.</summary>
        SpaceTourism,
        /// <summary>Builds servicer spacecraft that clear debris, refuel satellites and keep old ones going.</summary>
        InSpaceServices,
        /// <summary>Builds ground stations around the world and rents antenna time to other companies' satellites.</summary>
        GroundNetwork,
    }

    /// <summary>Starting knowledge, strengths and kit for each company type.</summary>
    public sealed class CompanyFocusInfo
    {
        private CompanyFocusInfo(CompanyFocus focus, string name, string tagline, string strengths, bool playable)
        {
            Focus = focus;
            Name = name;
            Tagline = tagline;
            Strengths = strengths;
            IsPlayable = playable;
        }

        public CompanyFocus Focus { get; }
        public string Name { get; }
        public string Tagline { get; }
        /// <summary>One line on what the type is good at.</summary>
        public string Strengths { get; }
        public bool IsPlayable { get; }

        public List<string> StartingTech { get; } = new List<string>();
        public TechBranch? HomeBranch { get; private set; }
        public ResearchTeam Team { get; private set; } = ResearchTeam.Small;
        public double StartingScience { get; private set; } = 20;

        public double SatelliteCostMultiplier { get; private set; } = 1;
        public double CommsIncomeMultiplier { get; private set; } = 1;
        public double ImagingIncomeMultiplier { get; private set; } = 1;
        public double EngineCostMultiplier { get; private set; } = 1;
        public double LaunchOperationsMultiplier { get; private set; } = 1;
        public double SciencePerLaunch { get; private set; } = 5;

        /// <summary>People signing up for the company's crewed flights, against an ordinary company's.</summary>
        public double CrewDemandMultiplier { get; private set; } = 1;

        /// <summary>What a crewed flight costs to run besides the rocket (capsule, training, recovery), against an ordinary company's.</summary>
        public double CrewOperationsMultiplier { get; private set; } = 1;

        /// <summary>Share of the ticket a passenger pays when signing up (refunded if they give up), or 0 for none.</summary>
        public double CrewDepositShare { get; private set; }

        /// <summary>What servicer spacecraft cost to build, against an ordinary company's.</summary>
        public double ServicerCostMultiplier { get; private set; } = 1;

        /// <summary>What a ground station network charges stays the same; this is how much more passes its antennas fit in a day.</summary>
        public double AntennaPassMultiplier { get; private set; } = 1;

        /// <summary>
        /// The business only exists in the modern day (nobody bought a ticket to space, a satellite tow or rented antenna time in
        /// 1961): the type can't be picked for a space-race start.
        /// </summary>
        public bool ModernOnly { get; private set; }

        /// <summary>Why the type can't start in an era, or null if it can.</summary>
        public string EraProblem(World.GameEra era) =>
            ModernOnly && era == World.GameEra.SpaceRace ? $"{Name} is a modern business: pick it for a game that starts today." : null;

        /// <summary>Kit the company owns on day one besides its workshop.</summary>
        public List<StartingAsset> Assets { get; } = new List<StartingAsset>();

        /// <summary>Rocket designs it starts with (none for companies that hire launches).</summary>
        public List<RocketBlueprint> CreateRockets()
        {
            switch (Focus)
            {
                case CompanyFocus.LaunchProvider: return new List<RocketBlueprint> { RocketBlueprint.Skylark() };
                case CompanyFocus.PropulsionMaker:
                    var testVehicle = RocketBlueprint.Pathfinder();
                    testVehicle.Name = "Pathfinder test vehicle";
                    return new List<RocketBlueprint> { testVehicle };
                case CompanyFocus.SpaceTourism: return new List<RocketBlueprint> { RocketBlueprint.Wayfarer() };
                default: return new List<RocketBlueprint>();
            }
        }

        public static IReadOnlyList<CompanyFocusInfo> All { get; } = Build();

        public static CompanyFocusInfo Get(CompanyFocus focus)
        {
            foreach (var info in All)
            {
                if (info.Focus == focus) return info;
            }
            return All[0];
        }

        private static List<CompanyFocusInfo> Build()
        {
            var list = new List<CompanyFocusInfo>();

            var launch = new CompanyFocusInfo(CompanyFocus.LaunchProvider, "Launch provider",
                "Build rockets and fly payloads to orbit.",
                "Starts with a small launcher design, cheaper launch operations and extra science from every flight. " +
                "Earns money flying other companies' satellites; no satellites of its own to start with.", true)
            {
                HomeBranch = TechBranch.Structures, LaunchOperationsMultiplier = 0.5, SciencePerLaunch = 10,
            };
            launch.StartingTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.Staging, Tech.Telemetry });
            launch.Assets.Add(new StartingAsset("Engine test stand", AssetKind.LaunchInfrastructure, 12, 20));
            list.Add(launch);

            var maker = new CompanyFocusInfo(CompanyFocus.SatelliteManufacturer, "Satellite manufacturer",
                "Design and build satellites; buy rides on other companies' rockets.",
                "Builds satellites 30% cheaper and already knows small and medium satellite buses.", true)
            {
                HomeBranch = TechBranch.Satellites, SatelliteCostMultiplier = 0.7,
            };
            maker.StartingTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.MediumBus, Tech.Comms });
            maker.Assets.Add(new StartingAsset("Clean room and integration hall", AssetKind.Facility, 15, 20));
            list.Add(maker);

            var operatorInfo = new CompanyFocusInfo(CompanyFocus.SatelliteOperator, "Satellite operator",
                "Run a fleet of communications satellites and sell connectivity.",
                "Owns a ground station network and earns 25% more from communications satellites.", true)
            {
                HomeBranch = TechBranch.Payloads, CommsIncomeMultiplier = 1.25,
            };
            operatorInfo.StartingTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Comms });
            operatorInfo.Assets.Add(new StartingAsset("Ground station network", AssetKind.LaunchInfrastructure, 18, 15));
            list.Add(operatorInfo);

            var eo = new CompanyFocusInfo(CompanyFocus.EarthObservation, "Earth observation",
                "Photograph the planet and sell images and weather data.",
                "Knows imaging payloads, runs its own ground stations and earns 25% more from imaging satellites.", true)
            {
                HomeBranch = TechBranch.Payloads, ImagingIncomeMultiplier = 1.25,
            };
            eo.StartingTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Imaging });
            eo.Assets.Add(new StartingAsset("Ground stations and data centre", AssetKind.Equipment, 14, 10));
            list.Add(eo);

            var propulsion = new CompanyFocusInfo(CompanyFocus.PropulsionMaker, "Propulsion company",
                "Develop rocket engines, from small kerosene units to big boosters.",
                "Knows kerosene engines up to the Corvid, builds engines 25% cheaper and researches propulsion faster. " +
                "Needs Telemetry and range safety before flying its own rockets.", true)
            {
                HomeBranch = TechBranch.Propulsion, EngineCostMultiplier = 0.75, Team = ResearchTeam.Medium,
            };
            propulsion.StartingTech.AddRange(new[] { Tech.KeroseneEngines, Tech.VacuumNozzles, Tech.MediumKerosene, Tech.SteelTanks });
            propulsion.Assets.Add(new StartingAsset("Engine test complex", AssetKind.LaunchInfrastructure, 20, 20));
            list.Add(propulsion);

            var tourism = new CompanyFocusInfo(CompanyFocus.SpaceTourism, "Space tourism",
                "Fly paying passengers to the edge of space, and later to orbit and space stations.",
                "Starts with a suborbital capsule, a launch pad and the Wayfarer, a small hopper; three test flights human-rate " +
                "it. People sign up from day one and pay a 10% deposit; tickets sell 50% better and each crewed flight costs 25% " +
                "less to run. Research booster landing to fly the hopper again for a fraction of the price.", true)
            {
                HomeBranch = TechBranch.HumanFlight, CrewDemandMultiplier = 1.5, CrewOperationsMultiplier = 0.75, CrewDepositShare = 0.1,
                ModernOnly = true,
            };
            tourism.StartingTech.AddRange(new[]
            {
                Tech.KeroseneEngines, Tech.Telemetry, Tech.AscentProfiles, Tech.LifeSupport, Tech.SuborbitalCapsule,
            });
            tourism.Assets.Add(new StartingAsset("Passenger training centre", AssetKind.Facility, 12, 20));
            list.Add(tourism);

            var services = new CompanyFocusInfo(CompanyFocus.InSpaceServices, "In-space services",
                "Tow away debris, refuel satellites and dock with old ones to keep them working.",
                "Knows rendezvous and docking and builds servicers 25% cheaper. Its first debris remover is built and waiting for " +
                "a rocket. Agencies pay to clear debris; operators pay to remove dead satellites, refuel and extend their lives. " +
                "Hires launches; no rocket of its own.", true)
            {
                HomeBranch = TechBranch.Satellites, ServicerCostMultiplier = 0.75, ModernOnly = true,
            };
            services.StartingTech.AddRange(new[]
            {
                Tech.CubeSats, Tech.SmallBus, Tech.ElectricPropulsion, Tech.Telemetry, Tech.AscentProfiles, Tech.AutonomousDocking,
            });
            services.Assets.Add(new StartingAsset("Rendezvous and docking test lab", AssetKind.Equipment, 10, 12));
            list.Add(services);

            var ground = new CompanyFocusInfo(CompanyFocus.GroundNetwork, "Ground station network",
                "Build antennas around the world and rent their time to other companies' satellites.",
                "Starts with two ground stations, one near home and one in the far north where polar satellites pass every orbit. " +
                "Earns from every satellite that rents ground time, so it grows with the industry; its antennas fit 20% more passes " +
                "a day. Needs no rockets.", true)
            {
                HomeBranch = TechBranch.Payloads, AntennaPassMultiplier = 1.2, ModernOnly = true,
            };
            ground.StartingTech.AddRange(new[] { Tech.GroundStations, Tech.CubeSats, Tech.SmallBus });
            list.Add(ground);
            return list;
        }
    }
}
