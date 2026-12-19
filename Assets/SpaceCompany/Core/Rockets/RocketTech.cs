namespace SpaceCompany.Core.Rockets
{
    /// <summary>How the builder's technology changes a rocket's mass and cost.</summary>
    public sealed class RocketTech
    {
        public static readonly RocketTech Baseline = new RocketTech();

        public double TankMassMultiplier { get; set; } = 1;
        public double TankCostMultiplier { get; set; } = 1;
        public double EngineCostMultiplier { get; set; } = 1;
        public double LaunchOperationsMultiplier { get; set; } = 1;

        /// <summary>The rocket factory: a bigger factory builds the whole rocket for less.</summary>
        public double ProductionCostMultiplier { get; set; } = 1;

        /// <summary>Interstages, plumbing and avionics bays (stage mass other than engines and tanks).</summary>
        public double StructureMassMultiplier { get; set; } = 1;

        /// <summary>Better engine cycles: every engine's specific impulse (how much push it gets from its propellant).</summary>
        public double IspMultiplier { get; set; } = 1;

        /// <summary>Engine makers the builder owns: their engines are built in-house at cost instead of bought.</summary>
        public System.Collections.Generic.IReadOnlyCollection<string> OwnEngineMakers { get; set; }

        public bool MakesOwnEngines(string maker) =>
            maker != null && OwnEngineMakers != null && System.Linq.Enumerable.Contains(OwnEngineMakers, maker);

        /// <summary>
        /// What one engine costs the builder as a share of its list price: bought engines cost the list price; engines the
        /// builder makes get its engine discounts (and an owned maker's engines cost only what they take to build).
        /// </summary>
        public double EngineCostShare(EngineModel engine)
        {
            if (engine == null || !engine.SoldToAll) return EngineCostMultiplier;
            return MakesOwnEngines(engine.Maker) ? EngineCatalog.InHouseShare * EngineCostMultiplier : 1;
        }

        public bool IsBaseline =>
            TankMassMultiplier == 1 && TankCostMultiplier == 1 && EngineCostMultiplier == 1 && LaunchOperationsMultiplier == 1 &&
            ProductionCostMultiplier == 1 && StructureMassMultiplier == 1 && IspMultiplier == 1 && (OwnEngineMakers == null || OwnEngineMakers.Count == 0);

        /// <summary>A short key for caches that depend on technology.</summary>
        public string Signature => $"{TankMassMultiplier:0.###}/{TankCostMultiplier:0.###}/{EngineCostMultiplier:0.###}/{LaunchOperationsMultiplier:0.###}/{ProductionCostMultiplier:0.###}/{StructureMassMultiplier:0.###}/{IspMultiplier:0.####}" +
                                   (OwnEngineMakers == null || OwnEngineMakers.Count == 0 ? "" : "/" + string.Join(",", System.Linq.Enumerable.OrderBy(OwnEngineMakers, m => m, System.StringComparer.Ordinal)));
    }
}
