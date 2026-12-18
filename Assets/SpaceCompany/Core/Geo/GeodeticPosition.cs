namespace SpaceCompany.Core.Geo
{
    /// <summary>A point on or above the Earth: latitude and longitude in degrees, height in metres above the WGS84 ellipsoid.</summary>
    public readonly struct GeodeticPosition
    {
        public readonly double LatitudeDeg;
        public readonly double LongitudeDeg;
        public readonly double HeightM;

        public GeodeticPosition(double latitudeDeg, double longitudeDeg, double heightM = 0)
        {
            LatitudeDeg = latitudeDeg;
            LongitudeDeg = longitudeDeg;
            HeightM = heightM;
        }

        public override string ToString() =>
            $"{System.Math.Abs(LatitudeDeg):F3}°{(LatitudeDeg >= 0 ? "N" : "S")} " +
            $"{System.Math.Abs(LongitudeDeg):F3}°{(LongitudeDeg >= 0 ? "E" : "W")}" +
            (HeightM != 0 ? $" {HeightM / 1000.0:F1} km" : "");
    }
}
