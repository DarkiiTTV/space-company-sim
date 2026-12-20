using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>One stage as the player designs it: an engine model, how many, and how much propellant.</summary>
    public sealed class StageBlueprint
    {
        /// <summary>Avionics, interstage and plumbing for a large stage, in kg. Small stages need less.</summary>
        public const double FixedStructureKg = 500;

        public const double MinPropellantTonnes = 1;
        public const double MaxPropellantTonnes = 1_500;
        public const int MaxEngines = 30;

        private int _engineCount = 1;
        private double _propellantTonnes = 10;

        public StageBlueprint(string engineId, int engineCount, double propellantTonnes)
        {
            EngineId = engineId;
            EngineCount = engineCount;
            PropellantTonnes = propellantTonnes;
        }

        public string EngineId { get; set; }

        public int EngineCount
        {
            get => _engineCount;
            set => _engineCount = System.Math.Max(1, System.Math.Min(MaxEngines, value));
        }

        public double PropellantTonnes
        {
            get => _propellantTonnes;
            set => _propellantTonnes = System.Math.Max(MinPropellantTonnes, System.Math.Min(MaxPropellantTonnes, value));
        }

        public EngineModel Engine => EngineCatalog.Get(EngineId);

        public double PropellantKg => PropellantTonnes * 1000;

        /// <summary>Dry mass with baseline technology.</summary>
        public double DryMassKg => DryMass(RocketTech.Baseline);

        public double DryMass(RocketTech tech) =>
            Engine.MassKg * EngineCount
            + PropellantKg * EngineCatalog.TankMassFraction(Engine.Propellant) * tech.TankMassMultiplier
            + StructureKg * tech.StructureMassMultiplier;

        /// <summary>Avionics, interstage and plumbing: 500 kg for big stages, scaled down for small ones.</summary>
        public double StructureKg => System.Math.Min(FixedStructureKg, 100 + 0.04 * PropellantKg);

        /// <summary>Build cost in millions of dollars with baseline technology: engines, tanks and integration.</summary>
        public double CostMillions => Cost(RocketTech.Baseline);

        public double Cost(RocketTech tech) =>
            Engine.CostMillions * EngineCount * tech.EngineCostShare(Engine)
            + PropellantTonnes * EngineCatalog.TankCostPerTonneMillions(Engine.Propellant) * tech.TankCostMultiplier
            + 0.5;

        public StageBlueprint Clone() => new StageBlueprint(EngineId, EngineCount, PropellantTonnes);

        public StageDesign ToStageDesign(string name) => ToStageDesign(name, RocketTech.Baseline);

        public StageDesign ToStageDesign(string name, RocketTech tech) => ToStageDesign(name, tech, recovered: false);

        /// <param name="recovered">A booster that lands after staging: it carries legs and grid fins, and keeps some
        /// propellant back for the boostback and landing burns, so less of it pushes the rocket upward.</param>
        public StageDesign ToStageDesign(string name, RocketTech tech, bool recovered)
        {
            var e = Engine;
            double dry = DryMass(tech), propellant = PropellantKg;
            if (recovered)
            {
                double reserve = propellant * RocketBlueprint.RecoveryReserveShare;
                dry = dry * (1 + RocketBlueprint.LandingHardwareShare) + reserve;
                propellant -= reserve;
            }
            return new StageDesign(name, dry, propellant, EngineCount,
                e.ThrustVacuumN, e.ThrustSeaLevelN, e.IspVacuumS * tech.IspMultiplier, e.IspSeaLevelS * tech.IspMultiplier);
        }
    }

    /// <summary>
    /// An editable rocket design. <see cref="Stages"/>[0] is the first stage (fires at liftoff).
    /// </summary>
    public sealed class RocketBlueprint
    {
        public const int MaxStages = 4;

        /// <summary>Launch operations (pad, range, recovery crews) per flight, in millions of dollars.</summary>
        public const double LaunchOperationsMillions = 2.0;

        /// <summary>Share of a recovered booster's propellant held back for the landing burns (tuned so a recovered Falcon 9 lifts
        /// about its published 17.5 t to low orbit, against about 20 t expendable).</summary>
        public const double RecoveryReserveShare = 0.04;

        /// <summary>Legs, grid fins and their systems, as a share of the booster's dry mass.</summary>
        public const double LandingHardwareShare = 0.04;

        public RocketBlueprint(string name, IEnumerable<StageBlueprint> stages)
        {
            Name = name;
            Stages = stages.ToList();
        }

        public string Name { get; set; }
        public List<StageBlueprint> Stages { get; }

        /// <summary>The builder's technology: lighter or cheaper tanks, cheaper engines. Baseline by default.</summary>
        public RocketTech Tech { get; set; } = RocketTech.Baseline;

        /// <summary>Set for a launch bought from another company: the price replaces the build cost.</summary>
        public double? HirePriceMillions { get; set; }

        /// <summary>A launch bought from another company, not one of the player's own designs.</summary>
        public bool IsHired => HirePriceMillions.HasValue;

        /// <summary>Who sells a hired launch.</summary>
        public string Provider { get; set; }

        /// <summary>
        /// Land the first stage after staging and fly it again (needs booster landing know-how). Costs payload; a reflown
        /// booster costs only its refurbishment. A single-stage rocket can land too: a suborbital hopper that flies the capsule
        /// up, then comes back to the pad (it is too small to reach orbit anyway).
        /// </summary>
        public bool RecoverFirstStage { get; set; }

        /// <summary>Building the first stage alone, with the factory's savings: what a reflight saves.</summary>
        public double BoosterCostMillions => IsHired || Stages.Count == 0 ? 0 : Stages[0].Cost(Tech) * Tech.ProductionCostMultiplier;

        public double CostMillions => HirePriceMillions
            ?? (Stages.Sum(s => s.Cost(Tech)) + LaunchOperationsMillions * Tech.LaunchOperationsMultiplier) * Tech.ProductionCostMultiplier;

        public IEnumerable<string> ValidationErrors()
        {
            if (Stages.Count == 0) yield return "The rocket needs at least one stage.";
            if (Stages.Count > MaxStages) yield return $"At most {MaxStages} stages.";
            if (Stages.Count > 0 && Stages[0].Engine.IsVacuumOnly)
                yield return "The first stage needs sea-level engines; vacuum engines can't lift off.";
        }

        public bool IsValid => !ValidationErrors().Any();

        public RocketDesign ToDesign()
        {
            if (!IsValid) throw new InvalidOperationException(string.Join(" ", ValidationErrors()));
            var stages = new List<StageDesign>();
            for (int i = 0; i < Stages.Count; i++)
            {
                stages.Add(Stages[i].ToStageDesign($"{Name} stage {i + 1}", Tech, recovered: i == 0 && RecoverFirstStage));
            }
            return new RocketDesign(Name, stages);
        }

        public RocketBlueprint Clone() => new RocketBlueprint(Name, Stages.Select(s => s.Clone()))
        {
            Tech = Tech,
            HirePriceMillions = HirePriceMillions,
            Provider = Provider,
            RecoverFirstStage = RecoverFirstStage,
        };

        /// <summary>The starter two-stage medium launcher.</summary>
        public static RocketBlueprint Pathfinder() => new RocketBlueprint("Pathfinder", new[]
        {
            new StageBlueprint("corvid", 7, 300),
            new StageBlueprint("corvid-v", 1, 78),
        });

        /// <summary>
        /// A small single-stage hopper for space tourism: three Pip engines push a six-seat capsule past 100 km. With booster
        /// landing researched it can land on its legs and fly again.
        /// </summary>
        public static RocketBlueprint Wayfarer() => new RocketBlueprint("Wayfarer", new[]
        {
            new StageBlueprint("pip", 3, 8),
        });

        /// <summary>A small launcher for light satellites.</summary>
        public static RocketBlueprint Skylark() => new RocketBlueprint("Skylark", new[]
        {
            new StageBlueprint("pip", 9, 22),
            new StageBlueprint("pip-v", 1, 4),
        });
    }
}
