namespace SpaceCompany.Core.Rockets
{
    public static class PayloadCalculator
    {
        /// <summary>Minimum liftoff thrust-to-weight ratio for a rocket to clear the tower.</summary>
        public const double MinimumLiftoffTwr = 1.15;

        /// <summary>
        /// Heaviest payload (kg) the rocket can deliver with at least <paramref name="requiredDeltaVMps"/>,
        /// while still lifting off. Returns 0 when the rocket cannot make it even empty.
        /// </summary>
        public static double MaxPayloadKg(RocketDesign rocket, double requiredDeltaVMps)
        {
            if (!Feasible(rocket, 0, requiredDeltaVMps)) return 0;

            double low = 0;
            double high = 1_000;
            while (Feasible(rocket, high, requiredDeltaVMps))
            {
                low = high;
                high *= 2;
                if (high > 1e9) return low;
            }

            for (int i = 0; i < 60 && high - low > 1; i++)
            {
                double mid = (low + high) / 2;
                if (Feasible(rocket, mid, requiredDeltaVMps)) low = mid; else high = mid;
            }

            return low;
        }

        private static bool Feasible(RocketDesign rocket, double payloadKg, double requiredDeltaVMps)
        {
            var report = RocketPerformance.Analyze(rocket, payloadKg);
            return report.LiftoffTwr >= MinimumLiftoffTwr && report.TotalDeltaVMps >= requiredDeltaVMps;
        }
    }
}
