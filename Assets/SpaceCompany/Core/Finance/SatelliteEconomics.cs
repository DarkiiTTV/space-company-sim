namespace SpaceCompany.Core.Finance
{
    /// <summary>What a payload is for.</summary>
    public enum PayloadKind
    {
        /// <summary>A test mass or demonstrator: cheap, earns nothing.</summary>
        TestMass,
        /// <summary>Sells connectivity.</summary>
        Communications,
        /// <summary>Sells images and weather data.</summary>
        EarthImaging,
        /// <summary>A client's satellite flown under a launch contract: the client builds it and keeps it.</summary>
        Customer,
    }

    /// <summary>
    /// What the company's own satellites cost to build, and what an imaging satellite earns selling pictures.
    /// Communications satellites earn through the company's network.
    /// </summary>
    public static class SatelliteEconomics
    {
        public const double LifeYears = 10;

        /// <summary>Share of income a satellite earns when the company rents ground time instead of running ground stations.</summary>
        public const double RentedGroundShare = 0.6;

        /// <summary>Communications satellite build cost in millions: a fixed $2M plus $9M per tonne.</summary>
        public static double BuildCostMillions(double massKg) => BuildCostMillions(PayloadKind.Communications, massKg);

        /// <summary>Communications satellite income per month in millions: $0.35M per tonne in orbit.</summary>
        public static double MonthlyRevenueMillions(double massKg) => MonthlyRevenueMillions(PayloadKind.Communications, massKg);

        public static double BuildCostMillions(PayloadKind kind, double massKg)
        {
            if (massKg <= 0 || kind == PayloadKind.Customer) return 0;
            double tonnes = massKg / 1000;
            switch (kind)
            {
                case PayloadKind.TestMass: return 0.1 + 0.2 * tonnes;
                case PayloadKind.EarthImaging: return 2.5 + 11 * tonnes;
                default: return 2 + 9 * tonnes;
            }
        }

        public static double MonthlyRevenueMillions(PayloadKind kind, double massKg)
        {
            if (massKg <= 0 || kind == PayloadKind.Customer) return 0;
            double tonnes = massKg / 1000;
            switch (kind)
            {
                case PayloadKind.TestMass: return 0;
                case PayloadKind.EarthImaging: return 0.45 * tonnes;
                default: return 0.35 * tonnes;
            }
        }

        /// <summary>
        /// Share of the single-satellite price each satellite costs when several identical ones are built together:
        /// the line is set up once and parts are bought in bulk. 20 cost about half each.
        /// </summary>
        public static double BatchFactor(int count) => count <= 1 ? 1 : System.Math.Max(0.35, System.Math.Pow(count, -0.25));

        public static string Label(PayloadKind kind)
        {
            switch (kind)
            {
                case PayloadKind.TestMass: return "Test mass";
                case PayloadKind.Customer: return "Client satellite";
                case PayloadKind.EarthImaging: return "Earth imaging satellite";
                default: return "Communications satellite";
            }
        }
    }
}
