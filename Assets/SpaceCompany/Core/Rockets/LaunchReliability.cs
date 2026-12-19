using System;
using System.Linq;

namespace SpaceCompany.Core.Rockets
{
    using Math = System.Math;

    /// <summary>How a launch went: to orbit, or lost on the way and why.</summary>
    public sealed class LaunchOutcome
    {
        private LaunchOutcome(bool succeeded, int failedStage, double failedAt, string cause)
        {
            Succeeded = succeeded;
            FailedStage = failedStage;
            FailedAtFraction = failedAt;
            Cause = cause;
        }

        public static LaunchOutcome Success { get; } = new LaunchOutcome(true, 0, 1, null);

        public static LaunchOutcome Failure(int stage, double atFraction, string cause) =>
            new LaunchOutcome(false, stage, Math.Max(0.02, Math.Min(0.98, atFraction)), cause);

        public bool Succeeded { get; }

        /// <summary>The stage that failed, counted from 1, or 0.</summary>
        public int FailedStage { get; }

        /// <summary>How far through the climb to orbit it was lost: 0 at liftoff, 1 for a launch that made it.</summary>
        public double FailedAtFraction { get; }

        /// <summary>What went wrong, as a sentence fragment ("the second stage engine failed to light").</summary>
        public string Cause { get; }
    }

    /// <summary>
    /// The chance that a launch fails. A new design is the riskiest; every flight of it teaches something and makes the
    /// next one safer, down to a tenth of the first flight's risk. More stages and more engines mean more that can go wrong.
    /// </summary>
    public static class LaunchReliability
    {
        /// <summary>Each flight of a design multiplies its failure chance by this.</summary>
        public const double ExperienceFactor = 0.82;

        /// <summary>A mature design keeps this share of its first-flight risk.</summary>
        public const double MatureShare = 0.1;

        /// <summary>Launches bought from other companies fly proven rockets.</summary>
        public const double HiredFailureChance = 0.03;

        /// <summary>Failure chance of a design's very first flight.</summary>
        public static double FirstFlightFailureChance(RocketBlueprint rocket)
        {
            int stages = Math.Max(1, rocket.Stages.Count);
            int engines = Math.Max(1, rocket.Stages.Sum(s => s.EngineCount));
            return Math.Max(0.05, Math.Min(0.2, 0.07 + 0.02 * (stages - 1) + 0.002 * (engines - 1)));
        }

        /// <summary>Share of the first-flight risk left after some flights.</summary>
        public static double ExperienceShare(int flights) => Math.Max(MatureShare, Math.Pow(ExperienceFactor, Math.Max(0, flights)));

        /// <param name="flights">Flights of this design so far.</param>
        /// <param name="multiplier">The company's quality work and know-how (1 = none).</param>
        public static double FailureChance(RocketBlueprint rocket, int flights, double multiplier = 1)
        {
            if (rocket.IsHired) return HiredFailureChance;
            return Math.Max(0.002, FirstFlightFailureChance(rocket) * ExperienceShare(flights) * multiplier);
        }

        /// <summary>Flights a design needs before its risk stops falling.</summary>
        public static int FlightsToMature => (int)Math.Ceiling(Math.Log(MatureShare) / Math.Log(ExperienceFactor));

        /// <summary>Decides how a launch goes. Failures are likeliest on the first stage, with the most engines and the hardest ride.</summary>
        public static LaunchOutcome Roll(Random random, RocketBlueprint rocket, double failureChance)
        {
            if (random.NextDouble() >= failureChance) return LaunchOutcome.Success;
            int stages = Math.Max(1, rocket.Stages.Count);
            double[] weights = new double[stages];
            double total = 0;
            for (int i = 0; i < stages; i++)
            {
                int engines = i < rocket.Stages.Count ? rocket.Stages[i].EngineCount : 1;
                weights[i] = (i == 0 ? 2.0 : 1.0) + 0.15 * engines;
                total += weights[i];
            }
            double pick = random.NextDouble() * total;
            int stage = 0;
            while (stage < stages - 1 && pick > weights[stage])
            {
                pick -= weights[stage];
                stage++;
            }
            // The first stage burns for roughly the first 40% of the climb; upper stages share the rest.
            double from = stage == 0 ? 0.03 : 0.4 + 0.6 * (stage - 1) / Math.Max(1, stages - 1);
            double to = stage == 0 ? 0.4 : 0.4 + 0.6 * stage / Math.Max(1, stages - 1);
            double at = from + (to - from) * random.NextDouble();
            return LaunchOutcome.Failure(stage + 1, at, Cause(random, stage, stages));
        }

        private static string Cause(Random random, int stage, int stages)
        {
            string name = StageName(stage, stages);
            string[] causes = stage == 0
                ? new[]
                {
                    $"an engine on the {name} shut down early",
                    $"the {name} lost control and was destroyed by range safety",
                    $"a fire broke out in the {name} engine bay",
                    $"the {name} broke up under aerodynamic loads",
                }
                : new[]
                {
                    $"the {name} engine failed to light",
                    $"the {name} didn't separate cleanly",
                    $"a propellant leak cut the {name} burn short",
                    $"the {name} engine shut down early",
                };
            return causes[random.Next(causes.Length)];
        }

        private static string StageName(int stage, int stages)
        {
            if (stage == 0) return "first stage";
            if (stage == stages - 1 && stages > 2) return "upper stage";
            return stage == 1 ? "second stage" : stage == 2 ? "third stage" : "fourth stage";
        }
    }
}
