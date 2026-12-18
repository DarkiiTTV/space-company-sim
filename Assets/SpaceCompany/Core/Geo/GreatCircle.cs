namespace SpaceCompany.Core.Geo
{
    /// <summary>Distances over the Earth's surface on a mean-radius sphere (good to about 0.5%).</summary>
    public static class GreatCircle
    {
        public const double MeanEarthRadiusM = 6_371_008.8;

        public static double DistanceM(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
        {
            const double d2r = System.Math.PI / 180;
            double dLat = (lat2Deg - lat1Deg) * d2r;
            double dLon = (lon2Deg - lon1Deg) * d2r;
            double a = System.Math.Sin(dLat / 2) * System.Math.Sin(dLat / 2) +
                       System.Math.Cos(lat1Deg * d2r) * System.Math.Cos(lat2Deg * d2r) *
                       System.Math.Sin(dLon / 2) * System.Math.Sin(dLon / 2);
            return 2 * MeanEarthRadiusM * System.Math.Asin(System.Math.Min(1, System.Math.Sqrt(a)));
        }

        public static double DistanceM(GeodeticPosition a, GeodeticPosition b) =>
            DistanceM(a.LatitudeDeg, a.LongitudeDeg, b.LatitudeDeg, b.LongitudeDeg);
    }
}
