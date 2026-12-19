using System;

namespace SpaceCompany.Core.Finance
{
    public enum AssetKind
    {
        Satellite,
        Facility,
        LaunchInfrastructure,
        Equipment,
    }

    /// <summary>
    /// Something the company owns that keeps its value for years: a satellite, a factory, a launch pad.
    /// Bought with cash, then written down in a straight line over its useful life.
    /// </summary>
    public sealed class CompanyAsset
    {
        public CompanyAsset(string name, AssetKind kind, DateTime acquiredUtc, double costMillions, double usefulLifeYears,
            double monthlyRevenueMillions = 0)
        {
            if (costMillions < 0) throw new ArgumentOutOfRangeException(nameof(costMillions));
            if (usefulLifeYears <= 0) throw new ArgumentOutOfRangeException(nameof(usefulLifeYears));
            Name = name;
            Kind = kind;
            AcquiredUtc = acquiredUtc;
            CostMillions = costMillions;
            UsefulLifeYears = usefulLifeYears;
            MonthlyRevenueMillions = monthlyRevenueMillions;
        }

        public string Name { get; }
        public AssetKind Kind { get; }
        public DateTime AcquiredUtc { get; }
        public double CostMillions { get; }
        public double UsefulLifeYears { get; }

        /// <summary>Service income while in use (satellites sell capacity). Zero for most assets.</summary>
        public double MonthlyRevenueMillions { get; internal set; }

        public double AccumulatedDepreciation { get; internal set; }
        public double BookValue => System.Math.Max(0, CostMillions - AccumulatedDepreciation);

        /// <summary>Written down to nothing: a satellite at end of life stops earning.</summary>
        public bool IsRetired { get; internal set; }

        public DateTime EndOfLifeUtc => AcquiredUtc.AddDays(UsefulLifeYears * 365.25);

        public double QuarterlyDepreciation => CostMillions / (UsefulLifeYears * 4);

        public static string KindLabel(AssetKind kind)
        {
            switch (kind)
            {
                case AssetKind.Satellite: return "Satellite";
                case AssetKind.Facility: return "Facility";
                case AssetKind.LaunchInfrastructure: return "Launch infrastructure";
                default: return "Equipment";
            }
        }
    }
}
