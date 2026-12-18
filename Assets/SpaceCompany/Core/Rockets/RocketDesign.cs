using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>A rocket as a stack of stages. Stage 0 fires first (the booster).</summary>
    public sealed class RocketDesign
    {
        public RocketDesign(string name, IEnumerable<StageDesign> stages)
        {
            Name = name;
            Stages = stages?.ToList() ?? throw new ArgumentNullException(nameof(stages));
            if (Stages.Count == 0) throw new ArgumentException("A rocket needs at least one stage.", nameof(stages));
        }

        public string Name { get; }
        public IReadOnlyList<StageDesign> Stages { get; }

        public double WetMassKg => Stages.Sum(s => s.WetMassKg);

        /// <summary>An original two-stage medium launcher used as the prototype's starter rocket.</summary>
        public static RocketDesign Pathfinder() => new RocketDesign("Pathfinder", new[]
        {
            new StageDesign("Pathfinder booster", dryMassKg: 23_000, propellantMassKg: 300_000, engineCount: 7,
                thrustVacuumPerEngineN: 930_000, thrustSeaLevelPerEngineN: 850_000, ispVacuumS: 311, ispSeaLevelS: 282),
            new StageDesign("Pathfinder upper stage", dryMassKg: 4_500, propellantMassKg: 78_000, engineCount: 1,
                thrustVacuumPerEngineN: 950_000, thrustSeaLevelPerEngineN: 0, ispVacuumS: 340, ispSeaLevelS: 0),
        });
    }
}
