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

        // Not playable yet: shown as "coming later" in the setup.
        SpaceTourism,
        InSpaceServices,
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
                HomeBranch = TechBranch.Satellites, CommsIncomeMultiplier = 1.25,
            };
            operatorInfo.StartingTech.AddRange(new[] { Tech.CubeSats, Tech.SmallBus, Tech.GroundStations, Tech.Comms });
            operatorInfo.Assets.Add(new StartingAsset("Ground station network", AssetKind.LaunchInfrastructure, 18, 15));
            list.Add(operatorInfo);

            var eo = new CompanyFocusInfo(CompanyFocus.EarthObservation, "Earth observation",
                "Photograph the planet and sell images and weather data.",
                "Knows imaging payloads, runs its own ground stations and earns 25% more from imaging satellites.", true)
            {
                HomeBranch = TechBranch.Satellites, ImagingIncomeMultiplier = 1.25,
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

            list.Add(new CompanyFocusInfo(CompanyFocus.SpaceTourism, "Space tourism",
                "Fly paying passengers to the edge of space and later to orbit.", "Coming later.", false));
            list.Add(new CompanyFocusInfo(CompanyFocus.InSpaceServices, "In-space services",
                "Refuel, repair and move satellites, and clear debris.", "Coming later.", false));
            list.Add(new CompanyFocusInfo(CompanyFocus.GroundNetwork, "Ground station network",
                "Rent antenna time to other companies' satellites.", "Coming later.", false));
            return list;
        }
    }
}
