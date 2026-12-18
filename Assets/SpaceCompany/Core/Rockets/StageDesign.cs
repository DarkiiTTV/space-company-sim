using System;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>One stage of a rocket: its structure, propellant and engines.</summary>
    public sealed class StageDesign
    {
        public StageDesign(
            string name,
            double dryMassKg,
            double propellantMassKg,
            int engineCount,
            double thrustVacuumPerEngineN,
            double thrustSeaLevelPerEngineN,
            double ispVacuumS,
            double ispSeaLevelS)
        {
            if (dryMassKg <= 0) throw new ArgumentOutOfRangeException(nameof(dryMassKg));
            if (propellantMassKg < 0) throw new ArgumentOutOfRangeException(nameof(propellantMassKg));
            if (engineCount < 1) throw new ArgumentOutOfRangeException(nameof(engineCount));
            if (thrustVacuumPerEngineN <= 0) throw new ArgumentOutOfRangeException(nameof(thrustVacuumPerEngineN));
            if (ispVacuumS <= 0) throw new ArgumentOutOfRangeException(nameof(ispVacuumS));

            Name = name;
            DryMassKg = dryMassKg;
            PropellantMassKg = propellantMassKg;
            EngineCount = engineCount;
            ThrustVacuumPerEngineN = thrustVacuumPerEngineN;
            ThrustSeaLevelPerEngineN = thrustSeaLevelPerEngineN;
            IspVacuumS = ispVacuumS;
            IspSeaLevelS = ispSeaLevelS;
        }

        public string Name { get; }
        public double DryMassKg { get; }
        public double PropellantMassKg { get; }
        public int EngineCount { get; }
        public double ThrustVacuumPerEngineN { get; }
        public double ThrustSeaLevelPerEngineN { get; }
        public double IspVacuumS { get; }
        public double IspSeaLevelS { get; }

        public double WetMassKg => DryMassKg + PropellantMassKg;
        public double ThrustVacuumN => ThrustVacuumPerEngineN * EngineCount;
        public double ThrustSeaLevelN => ThrustSeaLevelPerEngineN * EngineCount;
    }
}
