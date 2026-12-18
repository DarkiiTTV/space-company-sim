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

        public bool IsBaseline =>
            TankMassMultiplier == 1 && TankCostMultiplier == 1 && EngineCostMultiplier == 1 && LaunchOperationsMultiplier == 1 &&
            ProductionCostMultiplier == 1;

        /// <summary>A short key for caches that depend on technology.</summary>
        public string Signature => $"{TankMassMultiplier:0.###}/{TankCostMultiplier:0.###}/{EngineCostMultiplier:0.###}/{LaunchOperationsMultiplier:0.###}/{ProductionCostMultiplier:0.###}";
    }
}
