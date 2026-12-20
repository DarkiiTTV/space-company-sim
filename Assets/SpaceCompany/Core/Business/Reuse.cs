using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Business
{
    /// <summary>One recovered first stage: it flies again and again until it wears out or is lost on landing.</summary>
    public sealed class Booster
    {
        public Booster(int serial, string rocketName, int flights = 0, bool lost = false)
        {
            Serial = serial;
            RocketName = rocketName;
            Flights = flights;
            Lost = lost;
        }

        /// <summary>The company's number for it ("B7").</summary>
        public int Serial { get; }

        /// <summary>The design it was built for.</summary>
        public string RocketName { get; }

        public int Flights { get; internal set; }

        /// <summary>Lost on landing (or with its rocket): it won't fly again.</summary>
        public bool Lost { get; internal set; }

        public string Name => "B" + Serial;
    }

    public sealed partial class Company
    {
        /// <summary>One-off science for the company's first booster landing.</summary>
        public const double FirstLandingScience = 25;

        /// <summary>Flights a booster is good for, before and after rapid reuse.</summary>
        public const int BoosterLifeFlights = 15, RapidReuseBoosterLifeFlights = 40;

        /// <summary>Refurbishing a landed booster for its next flight, as a share of building a new one (before rapid reuse).</summary>
        public const double RefurbishmentShare = 0.1;

        /// <summary>
        /// Recovery ships and crews for each flight with a booster landing, in millions of dollars: a big booster lands on a ship
        /// at sea. A small one flies back to the pad, and costs at most <see cref="SmallRecoveryShare"/> of the booster.
        /// </summary>
        public const double RecoveryOperationsMillions = 1.0, SmallRecoveryShare = 0.1;

        /// <summary>Recovering this design's booster on one flight.</summary>
        public static double RecoveryCostMillions(RocketBlueprint rocket) =>
            System.Math.Min(RecoveryOperationsMillions, SmallRecoveryShare * rocket.BoosterCostMillions) * rocket.Tech.LaunchOperationsMultiplier;

        private readonly List<Booster> _boosters = new List<Booster>();

        /// <summary>Every booster the company has flown, lost or retired ones included.</summary>
        public IReadOnlyList<Booster> Boosters => _boosters;

        /// <summary>Booster landing know-how: the Hangar offers first-stage recovery.</summary>
        public bool CanRecoverBoosters => Research.Knows(Tech.LandingLegs) && Research.Knows(Tech.AutonomousLanding);

        public int BoosterLife => Research.Knows(Tech.RapidReuse) ? RapidReuseBoosterLifeFlights : BoosterLifeFlights;

        /// <summary>Refurbishment as a share of a new booster: rapid reuse cuts it, more so once mastered.</summary>
        public double BoosterRefurbishmentShare => RefurbishmentShare * Research.Effect(Tech.RapidReuse, 0.4);

        public void RestoreBooster(Booster booster) => _boosters.Add(booster);

        /// <summary>Puts a real company's fleet in its hangar on day one (flights already flown).</summary>
        public void AddBooster(string rocketName, int serial, int flights) => _boosters.Add(new Booster(serial, rocketName, flights));

        /// <summary>Boosters of a design that can still fly, most flown first.</summary>
        public IEnumerable<Booster> FlyableBoosters(string rocketName) =>
            _boosters.Where(b => !b.Lost && b.RocketName == rocketName && b.Flights < BoosterLife).OrderByDescending(b => b.Flights);

        /// <summary>The booster the design's next flight would use (the fleet leader), or null when a new one has to be built.</summary>
        public Booster NextBooster(RocketBlueprint rocket) =>
            rocket == null || rocket.IsHired || !rocket.RecoverFirstStage ? null : FlyableBoosters(rocket.Name).FirstOrDefault();

        /// <summary>Why the company can't fly this design as it is, or null (a recovered booster needs landing know-how).</summary>
        public string RecoveryProblem(RocketBlueprint rocket) =>
            rocket != null && !rocket.IsHired && rocket.RecoverFirstStage && !CanRecoverBoosters
                ? "This design lands its first stage: research Booster landing legs first, or switch recovery off in the Hangar."
                : null;

        /// <summary>
        /// What the next flight of a design costs the company: the whole rocket, or with a landed booster, the upper stages,
        /// refurbishing the booster and the recovery ships.
        /// </summary>
        public double FlightCostMillions(RocketBlueprint rocket)
        {
            if (rocket == null) return 0;
            if (rocket.IsHired) return rocket.CostMillions;
            // Parts shortages and a good head of structures change what building the rocket costs.
            double factor = WorldCostFactor * StaffRocketCostFactor;
            if (!rocket.RecoverFirstStage) return rocket.CostMillions * factor;
            double cost = rocket.CostMillions + RecoveryCostMillions(rocket);
            if (NextBooster(rocket) != null) cost -= rocket.BoosterCostMillions * (1 - BoosterRefurbishmentShare);
            return cost * factor;
        }

        /// <summary>A flight with a brand-new booster, whatever the fleet holds.</summary>
        public double NewBoosterFlightCostMillions(RocketBlueprint rocket) =>
            rocket == null || rocket.IsHired || !rocket.RecoverFirstStage
                ? rocket?.CostMillions ?? 0
                : rocket.CostMillions + RecoveryCostMillions(rocket);

        /// <summary>A flight with a landed booster.</summary>
        public double ReflightCostMillions(RocketBlueprint rocket) =>
            NewBoosterFlightCostMillions(rocket) - (rocket != null && rocket.RecoverFirstStage && !rocket.IsHired
                ? rocket.BoosterCostMillions * (1 - BoosterRefurbishmentShare)
                : 0);

        /// <summary>Booster landings so far: the company's own and a real company's record before the game.</summary>
        public int Landings => _launches.Count(l => l.BoosterLanded == true) + CompanyPresets.HeritageLandings(PresetId);

        /// <summary>
        /// Chance a booster fails to land: high for the first attempts, falling with every landing, and lower with autonomous
        /// landing expertise.
        /// </summary>
        public double LandingFailureChance =>
            System.Math.Max(0.015, System.Math.Max(0.02, 0.3 * System.Math.Pow(0.8, Landings)) * Research.Effect(Tech.AutonomousLanding, 0.6));

        /// <summary>
        /// Takes the booster for a flight (building a new one when none can fly), and brings it back, or not. The dice depend
        /// on the game and the flight number, like the launch itself.
        /// </summary>
        private (int serial, int flight, bool? landed) FlyBooster(RocketBlueprint rocket, LaunchOutcome outcome)
        {
            if (rocket == null || rocket.IsHired || !rocket.RecoverFirstStage || !CanRecoverBoosters) return (0, 0, null);
            var booster = NextBooster(rocket);
            if (booster == null)
            {
                booster = new Booster(_boosters.Count == 0 ? 1 : _boosters.Max(b => b.Serial) + 1, rocket.Name);
                _boosters.Add(booster);
            }
            booster.Flights++;
            // A first stage that failed takes the booster with it; a later stage failing leaves it free to fly home.
            bool landed = outcome.FailedStage != 1 && !RollLandingFailure(rocket);
            if (!landed) booster.Lost = true;
            return (booster.Serial, booster.Flights, landed);
        }

        private bool RollLandingFailure(RocketBlueprint rocket)
        {
            unchecked
            {
                int seed = Finances.Seed * 6007 + (_launches.Count + 1) * 92821;
                foreach (char ch in rocket.Name ?? "") seed = seed * 37 + ch;
                return new Random(seed).NextDouble() < LandingFailureChance;
            }
        }
    }
}
