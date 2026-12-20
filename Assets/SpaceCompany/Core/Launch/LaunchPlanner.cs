using System;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Time;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Launch
{
    public sealed class LaunchPlan
    {
        internal LaunchPlan(LaunchSite site, RocketDesign rocket, double payloadKg, LaunchTarget target, DateTime launchUtc,
            AscentRequirement ascent, RocketPerformanceReport performance, double ascentDurationS, KeplerOrbit orbit, string problem,
            bool suborbital = false)
        {
            IsSuborbital = suborbital;
            Site = site;
            Rocket = rocket;
            PayloadKg = payloadKg;
            Target = target;
            LaunchUtc = launchUtc;
            Ascent = ascent;
            Performance = performance;
            AscentDurationS = ascentDurationS;
            Orbit = orbit;
            Problem = problem;
        }

        public LaunchSite Site { get; }
        public RocketDesign Rocket { get; }
        public double PayloadKg { get; }
        public LaunchTarget Target { get; }
        public DateTime LaunchUtc { get; }
        public AscentRequirement Ascent { get; }
        public RocketPerformanceReport Performance { get; }
        public double AscentDurationS { get; }
        public DateTime InsertionUtc => LaunchUtc.AddSeconds(AscentDurationS);

        /// <summary>The orbit the payload ends up in, if the launch can succeed.</summary>
        public KeplerOrbit Orbit { get; }

        /// <summary>
        /// A hop up past the edge of space and straight back down (no orbit): <see cref="Target"/>'s altitude is the highest point,
        /// <see cref="Orbit"/> is null and <see cref="AscentDurationS"/> covers the whole flight, landing included.
        /// </summary>
        public bool IsSuborbital { get; }

        /// <summary>Why the launch can't reach orbit (or, for a hop, its highest point), or null when it can.</summary>
        public string Problem { get; }
        public bool CanReachOrbit => Problem == null;

        public double DeltaVMarginMps => Performance.TotalDeltaVMps - Ascent.DeltaVMps;
    }

    /// <summary>Works out whether a rocket can put a payload into a target orbit from a site, and which orbit results.</summary>
    public static class LaunchPlanner
    {
        /// <summary>Downrange arc flown during ascent before orbit insertion, in degrees of orbit.</summary>
        public const double AscentDownrangeDeg = 18;

        /// <param name="ascentLossesMps">Gravity and drag losses on the way up; better ascent profiles lower them.</param>
        public static LaunchPlan Plan(LaunchSite site, RocketDesign rocket, double payloadKg, LaunchTarget target, DateTime launchUtc,
            double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps)
        {
            double lat = site.Position.LatitudeDeg;
            var ascent = LaunchBudget.ToCircularOrbit(lat, target.AltitudeM, target.InclinationDeg, ascentLossesMps);
            var performance = RocketPerformance.Analyze(rocket, payloadKg);

            double ascentDuration = 0;
            foreach (var stage in performance.Stages) ascentDuration += stage.BurnTimeS;

            string problem = null;
            if (!ascent.Reachable)
            {
                problem = $"{site.Name} can't launch directly into {target.InclinationDeg:F1}°; the lowest is {site.MinimumInclinationDeg:F1}°.";
            }
            else if (performance.LiftoffTwr < PayloadCalculator.MinimumLiftoffTwr)
            {
                problem = $"Too heavy to lift off: thrust-to-weight is {performance.LiftoffTwr:F2}, needs {PayloadCalculator.MinimumLiftoffTwr:F2}.";
            }
            else if (performance.TotalDeltaVMps < ascent.DeltaVMps)
            {
                problem = $"Not enough delta-v: {performance.TotalDeltaVMps:N0} m/s of {ascent.DeltaVMps:N0} m/s needed.";
            }

            KeplerOrbit orbit = null;
            if (ascent.Reachable)
            {
                orbit = InsertionOrbit(site, target, launchUtc, ascentDuration);
            }

            return new LaunchPlan(site, rocket, payloadKg, target, launchUtc, ascent, performance, ascentDuration, orbit, problem);
        }

        /// <summary>Gravity and drag losses of a hop, as a share of an orbital ascent's: it climbs nearly straight up and doesn't
        /// have to turn over and build up speed sideways.</summary>
        public const double SuborbitalLossShare = 0.35;

        /// <summary>A capsule's ride down under parachutes, after it falls back into the air, in seconds.</summary>
        public const double ParachuteDescentS = 240;

        /// <summary>The speed a rocket must reach to coast up to an altitude: no orbit, just up and back down.</summary>
        public static double SuborbitalDeltaVMps(double apogeeM, double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps) =>
            System.Math.Sqrt(2 * Orbits.Earth.Mu * (1 / Orbits.Earth.RadiusM - 1 / (Orbits.Earth.RadiusM + apogeeM))) +
            ascentLossesMps * SuborbitalLossShare;

        /// <summary>Plans a hop straight up to <paramref name="apogeeM"/> and back down under parachutes, from a site.</summary>
        public static LaunchPlan PlanSuborbital(LaunchSite site, RocketDesign rocket, double payloadKg, double apogeeM, DateTime launchUtc,
            double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps)
        {
            var ascent = new AscentRequirement(true, SuborbitalDeltaVMps(apogeeM, ascentLossesMps), 0, 0);
            var performance = RocketPerformance.Analyze(rocket, payloadKg);
            double burn = 0;
            foreach (var stage in performance.Stages) burn += stage.BurnTimeS;
            // Up and back down on a ballistic arc, then the parachutes.
            double coast = 2 * System.Math.Sqrt(2 * apogeeM / Orbits.Earth.G0);
            double duration = burn + coast + ParachuteDescentS;

            string problem = null;
            if (performance.LiftoffTwr < PayloadCalculator.MinimumLiftoffTwr)
            {
                problem = $"Too heavy to lift off: thrust-to-weight is {performance.LiftoffTwr:F2}, needs {PayloadCalculator.MinimumLiftoffTwr:F2}.";
            }
            else if (performance.TotalDeltaVMps < ascent.DeltaVMps)
            {
                problem = $"Not enough delta-v: {performance.TotalDeltaVMps:N0} m/s of {ascent.DeltaVMps:N0} m/s needed to reach {apogeeM / 1000:N0} km.";
            }
            var target = new LaunchTarget("Suborbital", apogeeM, System.Math.Abs(site.Position.LatitudeDeg));
            return new LaunchPlan(site, rocket, payloadKg, target, launchUtc, ascent, performance, duration, null, problem, suborbital: true);
        }

        /// <summary>
        /// The orbit whose ground track passes over the site at launch time (on its northbound pass),
        /// with the payload placed a little downrange at insertion.
        /// </summary>
        public static KeplerOrbit InsertionOrbit(LaunchSite site, LaunchTarget target, DateTime launchUtc, double ascentDurationS)
        {
            double inc = target.InclinationDeg * Angles.Deg2Rad;
            double lat = site.Position.LatitudeDeg * Angles.Deg2Rad;

            // Argument of latitude of the site along the orbit at launch.
            double sinU = System.Math.Abs(System.Math.Sin(inc)) < 1e-9 ? 0 : System.Math.Sin(lat) / System.Math.Sin(inc);
            double u0 = System.Math.Asin(System.Math.Max(-1, System.Math.Min(1, sinU)));

            // Right ascension of the site at launch and the node that puts the orbit over it.
            double siteRightAscension = Astronomy.GreenwichSiderealAngle(launchUtc) + site.Position.LongitudeDeg * Angles.Deg2Rad;
            double nodeOffset = System.Math.Atan2(System.Math.Cos(inc) * System.Math.Sin(u0), System.Math.Cos(u0));
            double raan = Angles.WrapTwoPi(siteRightAscension - nodeOffset);

            double insertionU = u0 * Angles.Rad2Deg + AscentDownrangeDeg;
            return KeplerOrbit.Circular(target.AltitudeM, target.InclinationDeg, raan * Angles.Rad2Deg,
                launchUtc.AddSeconds(ascentDurationS), insertionU);
        }
    }
}
