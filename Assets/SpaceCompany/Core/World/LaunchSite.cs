using SpaceCompany.Core.Geo;

namespace SpaceCompany.Core.World
{
    public enum DownrangeSafety
    {
        /// <summary>Open sea downrange: stages can fall safely in most directions.</summary>
        OpenSea,
        /// <summary>Sea in some directions only: some inclinations need doglegs or are forbidden.</summary>
        PartialSea,
        /// <summary>Inland site: spent stages fall on land, which limits launch rate and raises insurance.</summary>
        Inland,
    }

    /// <summary>A place on the globe where a company can build launch pads.</summary>
    public sealed class LaunchSite
    {
        public LaunchSite(string id, string name, string country, double latitudeDeg, double longitudeDeg,
            DownrangeSafety downrange, double landCostMillions)
        {
            Id = id;
            Name = name;
            Country = country;
            Position = new GeodeticPosition(latitudeDeg, longitudeDeg, 0);
            Downrange = downrange;
            LandCostMillions = landCostMillions;
        }

        public string Id { get; }
        public string Name { get; }
        public string Country { get; }
        public GeodeticPosition Position { get; }
        public DownrangeSafety Downrange { get; }
        /// <summary>Placeholder price to lease land and permits here, in millions of US dollars.</summary>
        public double LandCostMillions { get; }

        public double RotationBonusMps => Wgs84.SurfaceRotationSpeed(Position.LatitudeDeg);
        public double MinimumInclinationDeg => System.Math.Abs(Position.LatitudeDeg);

        /// <summary>
        /// The first year companies could fly from here (roughly when the range opened to launches like ours). Only a game
        /// that starts in the past waits for it.
        /// </summary>
        public int OpenedYear
        {
            get
            {
                switch (Id)
                {
                    case "cape-canaveral": return 1950;
                    case "vandenberg": return 1958;
                    case "wallops": return 1960;
                    case "kourou": return 1968;
                    case "tanegashima": return 1969;
                    case "sriharikota": return 1971;
                    case "alcantara": return 1990;
                    case "baikonur": return 1993;
                    case "naro": return 2009;
                    case "wenchang": return 2014;
                    case "mahia": return 2016;
                    case "andoya": return 2023;
                    case "saxavord": return 2024;
                    default: return 1950;
                }
            }
        }

        public bool IsOpenIn(int year) => year >= OpenedYear;
    }
}
