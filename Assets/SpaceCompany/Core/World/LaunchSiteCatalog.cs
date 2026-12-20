using System.Collections.Generic;
using SpaceCompany.Core.Geo;

namespace SpaceCompany.Core.World
{
    /// <summary>
    /// Real-world spaceport locations the player can lease land at. Coordinates are approximate
    /// (within a few kilometres); land costs are placeholder gameplay values.
    /// </summary>
    public static class LaunchSiteCatalog
    {
        public static IReadOnlyList<LaunchSite> All { get; } = new List<LaunchSite>
        {
            new LaunchSite("cape-canaveral", "Cape Canaveral", "United States", 28.49, -80.58, DownrangeSafety.OpenSea, 120),
            new LaunchSite("vandenberg", "Vandenberg", "United States", 34.63, -120.61, DownrangeSafety.PartialSea, 110),
            new LaunchSite("kourou", "Kourou", "France (French Guiana)", 5.24, -52.77, DownrangeSafety.OpenSea, 140),
            new LaunchSite("alcantara", "Alcântara", "Brazil", -2.37, -44.40, DownrangeSafety.OpenSea, 60),
            new LaunchSite("baikonur", "Baikonur", "Kazakhstan", 45.92, 63.34, DownrangeSafety.Inland, 50),
            new LaunchSite("wenchang", "Wenchang", "China", 19.61, 110.95, DownrangeSafety.OpenSea, 90),
            new LaunchSite("sriharikota", "Sriharikota", "India", 13.72, 80.23, DownrangeSafety.OpenSea, 70),
            new LaunchSite("tanegashima", "Tanegashima", "Japan", 30.40, 130.97, DownrangeSafety.OpenSea, 100),
            new LaunchSite("mahia", "Mahia Peninsula", "New Zealand", -39.26, 177.86, DownrangeSafety.OpenSea, 40),
            new LaunchSite("andoya", "Andøya", "Norway", 69.29, 16.02, DownrangeSafety.OpenSea, 45),
            new LaunchSite("saxavord", "Unst, Shetland", "United Kingdom", 60.82, -0.77, DownrangeSafety.OpenSea, 45),
            new LaunchSite("naro", "Goheung", "South Korea", 34.43, 127.53, DownrangeSafety.PartialSea, 65),
            new LaunchSite("wallops", "Wallops Island", "United States", 37.94, -75.47, DownrangeSafety.OpenSea, 50),
        };

        public static LaunchSite Get(string id)
        {
            foreach (var site in All)
            {
                if (site.Id == id) return site;
            }
            return null;
        }

        /// <summary>The launch site closest to a place.</summary>
        public static LaunchSite Nearest(GeodeticPosition position) => Nearest(position, int.MaxValue);

        /// <summary>The launch site closest to a place among those open in a year.</summary>
        public static LaunchSite Nearest(GeodeticPosition position, int year)
        {
            LaunchSite best = null;
            double bestM = double.MaxValue;
            foreach (var site in All)
            {
                if (!site.IsOpenIn(year)) continue;
                double m = GreatCircle.DistanceM(position, site.Position);
                if (m < bestM)
                {
                    bestM = m;
                    best = site;
                }
            }
            return best;
        }
    }
}
