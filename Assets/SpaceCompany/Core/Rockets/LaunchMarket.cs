using System.Collections.Generic;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Rockets
{
    /// <summary>
    /// Launches any company can buy from other (fictional) launch providers: the way satellite makers and
    /// operators get to orbit before they build rockets of their own. Prices are typical list prices.
    /// </summary>
    public static class LaunchMarket
    {
        /// <summary>The launches on sale in a game of this era: in a space-race game, the young rocket firms of the 1960s.</summary>
        public static List<RocketBlueprint> Vehicles(GameEra era) => era == GameEra.SpaceRace ? SpaceRaceVehicles() : Vehicles();

        private static List<RocketBlueprint> SpaceRaceVehicles() => new List<RocketBlueprint>
        {
            new RocketBlueprint("Light launcher (hired)", new[]
            {
                new StageBlueprint("pip", 8, 17),
                new StageBlueprint("pip-v", 1, 3),
            }) { HirePriceMillions = 7, Provider = "Ashby Rocket Works" },
            new RocketBlueprint("Medium launcher (hired)", new[]
            {
                new StageBlueprint("corvid", 1, 40),
                new StageBlueprint("pip-v", 1, 3),
            }) { HirePriceMillions = 24, Provider = "Hartwell Rocket Company" },
            new RocketBlueprint("Heavy launcher (hired)", new[]
            {
                new StageBlueprint("corvid", 3, 150),
                new StageBlueprint("corvid-v", 1, 30),
            }) { HirePriceMillions = 75, Provider = "Calloway Astronautics" },
        };

        public static List<RocketBlueprint> Vehicles() => new List<RocketBlueprint>
        {
            new RocketBlueprint("Light launcher (hired)", new[]
            {
                new StageBlueprint("pip", 9, 22),
                new StageBlueprint("pip-v", 1, 4),
            }) { HirePriceMillions = 8.5, Provider = "Kestrel Launch Services" },
            new RocketBlueprint("Medium launcher (hired)", new[]
            {
                new StageBlueprint("corvid", 9, 396),
                new StageBlueprint("corvid-v", 1, 93),
            }) { HirePriceMillions = 62, Provider = "Meridian Orbital" },
            new RocketBlueprint("Heavy launcher (hired)", new[]
            {
                new StageBlueprint("tempest", 7, 900),
                new StageBlueprint("tempest-v", 1, 120),
            }) { HirePriceMillions = 115, Provider = "Atlas Ridge Heavy Lift" },
        };
    }
}
