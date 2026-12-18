using System.Collections.Generic;
using SpaceCompany.Core.Orbits;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>Performance of one stage while carrying everything above it.</summary>
    public readonly struct StagePerformance
    {
        public StagePerformance(int stageIndex, double ignitionMassKg, double burnoutMassKg, double deltaVMps,
            double ignitionTwr, double burnTimeS)
        {
            StageIndex = stageIndex;
            IgnitionMassKg = ignitionMassKg;
            BurnoutMassKg = burnoutMassKg;
            DeltaVMps = deltaVMps;
            IgnitionTwr = ignitionTwr;
            BurnTimeS = burnTimeS;
        }

        public int StageIndex { get; }
        public double IgnitionMassKg { get; }
        public double BurnoutMassKg { get; }
        public double DeltaVMps { get; }
        /// <summary>Thrust-to-weight ratio at ignition (sea level for the first stage, vacuum for the rest).</summary>
        public double IgnitionTwr { get; }
        public double BurnTimeS { get; }
    }

    public sealed class RocketPerformanceReport
    {
        public RocketPerformanceReport(double payloadKg, IReadOnlyList<StagePerformance> stages, double totalDeltaVMps)
        {
            PayloadKg = payloadKg;
            Stages = stages;
            TotalDeltaVMps = totalDeltaVMps;
        }

        public double PayloadKg { get; }
        public IReadOnlyList<StagePerformance> Stages { get; }
        public double TotalDeltaVMps { get; }
        public double LiftoffTwr => Stages.Count > 0 ? Stages[0].IgnitionTwr : 0;
    }

    /// <summary>
    /// Rocket-equation analysis used by the design editor's live performance panel.
    /// </summary>
    public static class RocketPerformance
    {
        /// <summary>Tsiolkovsky rocket equation: Δv = Isp · g0 · ln(m0 / mf).</summary>
        public static double DeltaV(double ispS, double initialMassKg, double finalMassKg) =>
            ispS * Earth.G0 * System.Math.Log(initialMassKg / finalMassKg);

        /// <summary>
        /// Analyses every stage with a payload on top. The first stage uses the average of its sea-level
        /// and vacuum Isp to approximate flying through the atmosphere; upper stages use vacuum Isp.
        /// </summary>
        public static RocketPerformanceReport Analyze(RocketDesign rocket, double payloadKg)
        {
            var results = new List<StagePerformance>(rocket.Stages.Count);
            double total = 0;

            for (int i = 0; i < rocket.Stages.Count; i++)
            {
                double massAbove = payloadKg;
                for (int j = i + 1; j < rocket.Stages.Count; j++) massAbove += rocket.Stages[j].WetMassKg;

                var stage = rocket.Stages[i];
                double m0 = massAbove + stage.WetMassKg;
                double mf = m0 - stage.PropellantMassKg;

                bool firstStage = i == 0;
                double isp = firstStage && stage.IspSeaLevelS > 0
                    ? (stage.IspSeaLevelS + stage.IspVacuumS) / 2
                    : stage.IspVacuumS;
                double thrustAtIgnition = firstStage ? stage.ThrustSeaLevelN : stage.ThrustVacuumN;

                double dv = DeltaV(isp, m0, mf);
                double twr = thrustAtIgnition / (m0 * Earth.G0);
                double massFlow = stage.ThrustVacuumN / (stage.IspVacuumS * Earth.G0);
                double burnTime = stage.PropellantMassKg / massFlow;

                results.Add(new StagePerformance(i, m0, mf, dv, twr, burnTime));
                total += dv;
            }

            return new RocketPerformanceReport(payloadKg, results, total);
        }
    }
}
