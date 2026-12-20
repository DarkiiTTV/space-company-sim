using System.Text;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Quick payload figures for a rocket from a site, cached until the design or site changes.</summary>
    public sealed class Estimates
    {
        public const double LeoAltitudeM = 400_000;
        public const double SsoAltitudeM = 600_000;

        private string _key;

        public double LeoPayloadKg { get; private set; }
        public double SsoPayloadKg { get; private set; }
        public bool SsoReachable { get; private set; }

        /// <summary>Recalculates if needed. Returns false when the design isn't flyable.</summary>
        public bool Update(LaunchSite site, RocketBlueprint blueprint, double ascentLossesMps = LaunchBudget.DefaultAscentLossesMps)
        {
            if (site == null || blueprint == null || !blueprint.IsValid)
            {
                _key = null;
                return false;
            }

            string key = site.Id + "|" + Signature(blueprint) + "|" + ascentLossesMps;
            if (key == _key) return true;
            _key = key;

            var rocket = blueprint.ToDesign();
            double lat = site.Position.LatitudeDeg;
            var leo = LaunchBudget.ToCircularOrbit(lat, LeoAltitudeM, site.MinimumInclinationDeg, ascentLossesMps);
            LeoPayloadKg = PayloadCalculator.MaxPayloadKg(rocket, leo.DeltaVMps);
            var sso = LaunchBudget.ToCircularOrbit(lat, SsoAltitudeM, LaunchTarget.SunSynchronousInclinationDeg(SsoAltitudeM), ascentLossesMps);
            SsoReachable = sso.Reachable;
            SsoPayloadKg = sso.Reachable ? PayloadCalculator.MaxPayloadKg(rocket, sso.DeltaVMps) : 0;
            return true;
        }

        /// <summary>A string that changes whenever the design changes, used to cache calculations.</summary>
        public static string Signature(RocketBlueprint blueprint)
        {
            var sb = new StringBuilder(blueprint.Name).Append('|').Append(blueprint.Tech.Signature).Append(blueprint.RecoverFirstStage ? "|R" : "");
            foreach (var st in blueprint.Stages)
            {
                sb.Append('|').Append(st.EngineId).Append('x').Append(st.EngineCount)
                  .Append(':').Append(st.PropellantTonnes.ToString("F2"));
            }
            return sb.ToString();
        }
    }
}
