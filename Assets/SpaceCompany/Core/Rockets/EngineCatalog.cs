using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Rockets
{
    public enum PropellantType
    {
        /// <summary>Refined kerosene and liquid oxygen: dense, cheap, moderate efficiency.</summary>
        Kerolox,
        /// <summary>Liquid methane and liquid oxygen: good efficiency, reusable-friendly.</summary>
        Methalox,
        /// <summary>Liquid hydrogen and liquid oxygen: highest efficiency, bulky tanks.</summary>
        Hydrolox,
    }

    /// <summary>An engine model the player can put on a stage. Names and numbers are original.</summary>
    public sealed class EngineModel
    {
        public EngineModel(string id, string name, PropellantType propellant, double thrustSeaLevelN, double thrustVacuumN,
            double ispSeaLevelS, double ispVacuumS, double massKg, double costMillions, string description)
        {
            Id = id;
            Name = name;
            Propellant = propellant;
            ThrustSeaLevelN = thrustSeaLevelN;
            ThrustVacuumN = thrustVacuumN;
            IspSeaLevelS = ispSeaLevelS;
            IspVacuumS = ispVacuumS;
            MassKg = massKg;
            CostMillions = costMillions;
            Description = description;
        }

        public string Id { get; }
        public string Name { get; }
        public PropellantType Propellant { get; }
        public double ThrustSeaLevelN { get; }
        public double ThrustVacuumN { get; }
        public double IspSeaLevelS { get; }
        public double IspVacuumS { get; }
        public double MassKg { get; }
        public double CostMillions { get; }
        public string Description { get; }

        /// <summary>Vacuum-optimised engines have no useful thrust at sea level and can't be used on a first stage.</summary>
        public bool IsVacuumOnly => ThrustSeaLevelN <= 0;
    }

    public static class EngineCatalog
    {
        public static IReadOnlyList<EngineModel> All { get; } = new List<EngineModel>
        {
            new EngineModel("pip", "Pip", PropellantType.Kerolox, 75_000, 85_000, 270, 305, 120, 0.25,
                "Small pump-fed kerosene engine for light launchers."),
            new EngineModel("pip-v", "Pip-V", PropellantType.Kerolox, 0, 92_000, 0, 330, 140, 0.35,
                "Pip with a large vacuum nozzle for upper stages."),
            new EngineModel("corvid", "Corvid", PropellantType.Kerolox, 850_000, 930_000, 282, 311, 1_000, 1.2,
                "Workhorse kerosene booster engine."),
            new EngineModel("corvid-v", "Corvid-V", PropellantType.Kerolox, 0, 950_000, 0, 340, 1_100, 1.6,
                "Corvid with a vacuum nozzle for upper stages."),
            new EngineModel("halyard", "Halyard", PropellantType.Hydrolox, 0, 110_000, 0, 450, 300, 4.0,
                "Efficient hydrogen upper-stage engine for high-energy orbits."),
            new EngineModel("tempest", "Tempest", PropellantType.Methalox, 2_200_000, 2_450_000, 327, 350, 1_600, 3.0,
                "Large methane engine for heavy boosters."),
            new EngineModel("tempest-v", "Tempest-V", PropellantType.Methalox, 0, 2_500_000, 0, 375, 1_900, 3.6,
                "Tempest with a vacuum nozzle."),
        };

        public static EngineModel Get(string id)
        {
            foreach (var e in All)
            {
                if (e.Id == id) return e;
            }
            throw new ArgumentException("Unknown engine: " + id, nameof(id));
        }

        /// <summary>Tank structure as a fraction of the propellant it holds.</summary>
        public static double TankMassFraction(PropellantType propellant)
        {
            switch (propellant)
            {
                case PropellantType.Hydrolox: return 0.11;
                case PropellantType.Methalox: return 0.06;
                default: return 0.05;
            }
        }

        /// <summary>Tank cost in millions of dollars per tonne of propellant.</summary>
        public static double TankCostPerTonneMillions(PropellantType propellant)
        {
            switch (propellant)
            {
                case PropellantType.Hydrolox: return 0.012;
                case PropellantType.Methalox: return 0.005;
                default: return 0.004;
            }
        }
    }
}
