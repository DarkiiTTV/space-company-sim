using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Network
{
    using Math = System.Math;

    /// <summary>What a connectivity network sells.</summary>
    public enum NetworkProduct
    {
        /// <summary>Internet for homes, businesses, ships and aircraft: needs a satellite overhead nearly all the time.</summary>
        Broadband,
        /// <summary>Small messages from sensors, trackers and meters: works with a satellite passing now and then.</summary>
        IoT,
    }

    /// <summary>
    /// A part of the world where a network can sell connectivity: where its customers live (a few points, which
    /// decide which orbits reach them), how many could sign up, what they're used to paying, and what it costs to
    /// get a licence and run gateways there. Customer numbers are game estimates.
    /// </summary>
    public sealed class NetworkRegion
    {
        internal NetworkRegion(string id, string name, (double lat, double lon)[] points, double longitudeShare,
            double broadbandHomesThousands, double priceUsd, double iotDevicesThousands, double licenceMillions, double gatewayMillions)
        {
            Id = id;
            Name = name;
            Points = points;
            LongitudeShare = longitudeShare;
            BroadbandPotential = broadbandHomesThousands * 1000;
            ReferencePriceUsd = priceUsd;
            IotPotential = iotDevicesThousands * 1000;
            LicenceMillions = licenceMillions;
            GatewayMonthlyMillions = gatewayMillions;
            double min = 90, max = -90;
            foreach (var p in points)
            {
                min = Math.Min(min, p.lat);
                max = Math.Max(max, p.lat);
            }
            MinLatitudeDeg = Math.Max(-90, min - 5);
            MaxLatitudeDeg = Math.Min(90, max + 5);
        }

        public string Id { get; }
        public string Name { get; }

        /// <summary>Where its customers are, roughly (latitude, longitude in degrees), equally weighted.</summary>
        public IReadOnlyList<(double lat, double lon)> Points { get; }

        /// <summary>Share of each circle of latitude the region covers (its width east to west).</summary>
        public double LongitudeShare { get; }

        public double MinLatitudeDeg { get; }
        public double MaxLatitudeDeg { get; }

        /// <summary>Homes and businesses (or ships and aircraft) that would buy satellite broadband on day one, at a fair price.</summary>
        public double BroadbandPotential { get; }

        /// <summary>What broadband customers there are used to paying each month, in dollars.</summary>
        public double ReferencePriceUsd { get; }

        /// <summary>Sensors, trackers and meters that could use satellite messaging on day one.</summary>
        public double IotPotential { get; }

        /// <summary>Landing rights, spectrum and permits, paid once to start selling there.</summary>
        public double LicenceMillions { get; }

        /// <summary>Gateways and a local office, each month the region is open.</summary>
        public double GatewayMonthlyMillions { get; }

        /// <summary>A broadband customer here uses this many units of satellite capacity (a ship or aircraft uses more than a home).</summary>
        public double UnitsPerSubscriber { get; internal set; } = 1;

        /// <summary>How fast the number of would-be broadband customers grows each year.</summary>
        public double GrowthPerYear { get; internal set; } = 0.03;

        /// <summary>A sentence on who the customers are.</summary>
        public string About { get; internal set; } = "";

        /// <summary>What a typical customer pays for IoT messaging per device each month, in dollars.</summary>
        public double IotReferencePriceUsd => NetworkRegions.IotBasePriceUsd * IotPriceIndex;

        /// <summary>How local prices compare with the world average (IoT prices scale with it).</summary>
        public double IotPriceIndex => Math.Max(0.5, Math.Min(1.6, ReferencePriceUsd / 75));

        /// <summary>The lowest orbital inclination whose satellites pass over most of the region's customers.</summary>
        public double LowestUsefulInclinationDeg
        {
            get
            {
                var lats = new List<double>();
                foreach (var p in Points) lats.Add(Math.Abs(p.lat));
                lats.Sort();
                return lats[(int)Math.Floor((lats.Count - 1) * 0.75)];
            }
        }
    }

    /// <summary>The regions a network can sell in.</summary>
    public static class NetworkRegions
    {
        /// <summary>A world-average IoT plan per device each month, in dollars.</summary>
        public const double IotBasePriceUsd = 2;

        public const string Oceans = "oceans";

        public static IReadOnlyList<NetworkRegion> All { get; } = Build();

        public static NetworkRegion Get(string id)
        {
            foreach (var r in All)
            {
                if (r.Id == id) return r;
            }
            return null;
        }

        private static List<NetworkRegion> Build()
        {
            var list = new List<NetworkRegion>
            {
                new NetworkRegion("north-america", "North America",
                    new[] { (45.0, -75.0), (40.0, -88.0), (33.0, -97.0), (37.0, -120.0), (50.0, -105.0), (30.0, -84.0) },
                    0.16, 7_500, 110, 1_600, 6, 0.3) { GrowthPerYear = 0.03, About = "Rural homes, farms and remote work sites across the US and southern Canada." },
                new NetworkRegion("latin-america", "Latin America",
                    new[] { (20.0, -100.0), (5.0, -74.0), (-10.0, -55.0), (-23.0, -46.0), (-34.0, -60.0), (-15.0, -75.0) },
                    0.09, 3_400, 55, 1_000, 4, 0.2) { GrowthPerYear = 0.06, About = "Towns and farms beyond the cable networks, from Mexico to Patagonia." },
                new NetworkRegion("europe", "Europe",
                    new[] { (52.0, 0.0), (48.0, 10.0), (40.0, -4.0), (42.0, 13.0), (55.0, 25.0), (60.0, 15.0) },
                    0.11, 3_800, 80, 1_400, 5, 0.25) { GrowthPerYear = 0.03, About = "Villages, holiday homes and businesses waiting for fibre." },
                new NetworkRegion("africa", "Africa",
                    new[] { (30.0, 30.0), (12.0, 8.0), (5.0, -5.0), (-1.0, 37.0), (-8.0, 25.0), (-26.0, 28.0) },
                    0.12, 2_000, 40, 1_000, 3, 0.2) { GrowthPerYear = 0.12, About = "The fastest-growing market: whole regions with no wired internet at all." },
                new NetworkRegion("middle-east", "Middle East",
                    new[] { (24.0, 46.0), (33.0, 44.0), (35.0, 51.0), (25.0, 55.0), (39.0, 35.0) },
                    0.07, 700, 75, 400, 3, 0.15) { GrowthPerYear = 0.05, About = "Oil fields, desert towns and government networks." },
                new NetworkRegion("south-asia", "South Asia",
                    new[] { (28.0, 77.0), (19.0, 73.0), (23.0, 90.0), (13.0, 80.0), (31.0, 72.0) },
                    0.07, 3_000, 25, 1_000, 6, 0.25) { GrowthPerYear = 0.12, About = "Huge demand at low prices, and strict licensing." },
                new NetworkRegion("southeast-asia", "Southeast Asia",
                    new[] { (14.0, 100.0), (14.0, 121.0), (-6.0, 107.0), (3.0, 102.0), (10.0, 106.0), (-2.0, 118.0) },
                    0.10, 1_600, 40, 800, 3, 0.2) { GrowthPerYear = 0.08, About = "Thousands of islands that cables and towers can't reach." },
                new NetworkRegion("east-asia", "East Asia",
                    new[] { (36.0, 139.0), (37.0, 127.0), (24.0, 121.0), (35.0, 135.0), (47.0, 107.0), (34.0, 131.0) },
                    0.06, 900, 70, 600, 4, 0.2) { GrowthPerYear = 0.02, About = "Japan, Korea, Taiwan and Mongolia: backup links, mountains and islands." },
                new NetworkRegion("oceania", "Australia and Pacific",
                    new[] { (-34.0, 151.0), (-38.0, 145.0), (-27.0, 153.0), (-32.0, 116.0), (-41.0, 174.0), (-18.0, 178.0) },
                    0.12, 1_500, 90, 500, 2, 0.15) { GrowthPerYear = 0.02, About = "The outback, the islands and everyone far from a city." },
                new NetworkRegion("russia-central-asia", "Russia and Central Asia",
                    new[] { (55.0, 37.0), (55.0, 83.0), (43.0, 77.0), (41.0, 69.0), (56.0, 61.0), (53.0, 104.0) },
                    0.30, 2_000, 40, 400, 10, 0.25) { GrowthPerYear = 0.04, About = "Vast and under-served, but licences are expensive and slow." },
                new NetworkRegion("far-north", "Arctic and far north",
                    new[] { (64.0, -150.0), (62.0, -115.0), (65.0, -51.0), (68.0, 20.0), (69.0, 33.0), (67.0, 130.0) },
                    0.55, 380, 130, 150, 2, 0.15) { GrowthPerYear = 0.02, About = "Alaska, northern Canada, Greenland and the Nordic north: few customers who pay well." },
                new NetworkRegion(Oceans, "Ships and aircraft",
                    new[] { (30.0, -40.0), (0.0, -25.0), (-30.0, -10.0), (20.0, 65.0), (-20.0, 80.0), (30.0, 160.0), (0.0, -140.0), (-30.0, -120.0), (45.0, -170.0), (50.0, -30.0) },
                    0.55, 320, 500, 1_200, 3, 0.2)
                {
                    GrowthPerYear = 0.04,
                    UnitsPerSubscriber = 5,
                    About = "Cargo ships, cruise liners, fishing fleets and airliners. Each one uses a lot of capacity and pays a lot.",
                },
            };
            return list;
        }
    }
}
