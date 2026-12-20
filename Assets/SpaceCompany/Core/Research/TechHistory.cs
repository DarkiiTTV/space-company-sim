using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Research
{
    using Math = System.Math;

    /// <summary>
    /// When each technology first became possible in the real world, roughly (game estimates). A space-race game only lets
    /// a company research a node once its year has come: nobody prints engine parts in 1962. A node is never earlier than the
    /// nodes it needs, and nothing is later than <see cref="LastYear"/>, so a space-race game reaching today has the whole tree.
    /// </summary>
    public static class TechHistory
    {
        /// <summary>From this year on, every node can be researched.</summary>
        public const int LastYear = 2027;

        private static readonly Dictionary<string, int> Years = new Dictionary<string, int>
        {
            // Propulsion
            [Tech.KeroseneEngines] = 1950, [Tech.VacuumNozzles] = 1950, [Tech.MediumKerosene] = 1955, [Tech.TurbopumpRefinements] = 1958,
            [Tech.HydrogenEngines] = 1962, [Tech.ThrottleRestart] = 1966, [Tech.StagedCombustion] = 1970, [Tech.MethaneEngines] = 2005,
            [Tech.PrintedEngines] = 2012, [Tech.DensifiedPropellants] = 2015, [Tech.FullFlow] = 2019, [Tech.NuclearThermal] = 2035,
            // Structures
            [Tech.Staging] = 1950, [Tech.SteelTanks] = 1950, [Tech.AlLiTanks] = 1993, [Tech.FrictionStirWelding] = 1998,
            [Tech.CompositeStructures] = 2000, [Tech.AutomatedProduction] = 2008, [Tech.CompositeTanks] = 2010, [Tech.LandingLegs] = 2015,
            [Tech.RapidReuse] = 2018, [Tech.OrbitalRefuelling] = 2026, [Tech.InSpaceManufacturing] = 2030, [Tech.InflatableHabitats] = 2030,
            // Guidance
            [Tech.Telemetry] = 1950, [Tech.AscentProfiles] = 1958, [Tech.DeepSpaceNavigation] = 1962, [Tech.ClosedLoopGuidance] = 1965,
            [Tech.AutonomousDocking] = 1964, [Tech.FaultTolerantAvionics] = 1975, [Tech.RangeAutomation] = 2015, [Tech.AutonomousLanding] = 2015,
            [Tech.MarsLanding] = 2030,
            // Satellites
            [Tech.CubeSats] = 1957, [Tech.SmallBus] = 1958, [Tech.DeployableArrays] = 1962, [Tech.MediumBus] = 1965, [Tech.RadHard] = 1965,
            [Tech.LargeBus] = 1972, [Tech.ElectricPropulsion] = 1975, [Tech.OrbitalServicing] = 1984, [Tech.HighEfficiencyPower] = 1990,
            [Tech.IonEngines] = 1998, [Tech.CollisionAvoidance] = 2010, [Tech.SatelliteProductionLine] = 2015, [Tech.LunarRelay] = 2018,
            [Tech.SolarElectricTugs] = 2030,
            // Payloads
            [Tech.GroundStations] = 1957, [Tech.Imaging] = 1960, [Tech.Comms] = 1960, [Tech.ScienceRacks] = 1971, [Tech.HighResOptics] = 1976,
            [Tech.Radar] = 1978, [Tech.FrequencyReuse] = 1980, [Tech.PhasedArrays] = 1990, [Tech.SpaceTelescopes] = 1990,
            [Tech.NetworkSoftware] = 1995, [Tech.ImageryAnalytics] = 2000, [Tech.DigitalPayloads] = 2000, [Tech.LaserLinks] = 2008,
            [Tech.UserTerminals] = 2015, [Tech.MultibeamArrays] = 2018, [Tech.PowerBeaming] = 2030, [Tech.DeepSpaceOptical] = 2030,
            // Human flight
            [Tech.LifeSupport] = 1959, [Tech.SuborbitalCapsule] = 1961, [Tech.CrewCapsule] = 1962, [Tech.LunarLander] = 1966,
            [Tech.StationModules] = 1971, [Tech.CargoSpacecraft] = 1978, [Tech.ClosedLoopLifeSupport] = 2008, [Tech.SurfaceHabitats] = 2030,
            [Tech.InSituResources] = 2030, [Tech.MarsPropellantPlant] = 2030, [Tech.ArtificialGravity] = 2035,
        };

        private static readonly Dictionary<string, int> Effective = new Dictionary<string, int>();

        /// <summary>The first year a company can research this node: its own year, and no earlier than what it needs.</summary>
        public static int YearOf(string id)
        {
            if (Effective.TryGetValue(id, out int known)) return known;
            var node = TechTree.Exists(id) ? TechTree.Get(id) : null;
            int year = Years.TryGetValue(id, out int y) ? y : DefaultYear(node?.Era ?? 4);
            if (node != null)
            {
                foreach (var r in node.Requires) year = Math.Max(year, YearOf(r));
            }
            year = Math.Min(LastYear, year);
            Effective[id] = year;
            return year;
        }

        private static int DefaultYear(int era) => era <= 1 ? 1957 : era == 2 ? 1985 : era == 3 ? 2010 : LastYear;

        /// <summary>Why a node can't be researched yet in this year, or null when its time has come.</summary>
        public static string NotYet(string id, int year)
        {
            int ready = YearOf(id);
            return year >= ready ? null : $"Not possible yet: engineers expect to manage it around {ready}.";
        }

        /// <summary>Engines a company could buy off the shelf in this year (makers' catalogues grow over the decades).</summary>
        public static int EngineYear(string engineId)
        {
            switch (engineId)
            {
                case "kite": case "kite-v": return 1958;
                case "lantern": return 1963;
                case "osprey": case "osprey-v": return 2005;
                default: return 0;
            }
        }
    }
}
