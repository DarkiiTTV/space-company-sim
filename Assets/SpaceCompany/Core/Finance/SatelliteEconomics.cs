namespace SpaceCompany.Core.Finance
{
    /// <summary>
    /// Placeholder numbers for the company's own satellites until contracts and real services arrive:
    /// what one costs to build and what it earns selling capacity (imaging, connectivity, data).
    /// </summary>
    public static class SatelliteEconomics
    {
        public const double LifeYears = 10;

        /// <summary>Build cost in millions: a fixed $2M plus $9M per tonne.</summary>
        public static double BuildCostMillions(double massKg) => massKg <= 0 ? 0 : 2 + 9 * massKg / 1000;

        /// <summary>Service income per month in millions: $0.35M per tonne in orbit.</summary>
        public static double MonthlyRevenueMillions(double massKg) => massKg <= 0 ? 0 : 0.35 * massKg / 1000;
    }
}
