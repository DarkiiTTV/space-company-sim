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
    }
}
