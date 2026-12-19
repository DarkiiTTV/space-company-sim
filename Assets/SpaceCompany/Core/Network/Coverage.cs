using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Network
{
    using Math = System.Math;

    /// <summary>
    /// A group of identical communications satellites in the same kind of orbit: spread evenly around it, so
    /// over a day they pass over every longitude between the latitudes their inclination reaches. A satellite in
    /// geostationary orbit instead hangs over one longitude for good.
    /// </summary>
    public readonly struct Shell
    {
        public Shell(double altitudeKm, double inclinationDeg, int count, double massKg, double longitudeDeg = 0,
            double capacityFactor = 1, double elevationReliefDeg = 0, double latencyBonus = 0)
        {
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
            Count = count;
            MassKg = massKg;
            LongitudeDeg = longitudeDeg;
            CapacityFactor = capacityFactor;
            ElevationReliefDeg = elevationReliefDeg;
            LatencyBonus = latencyBonus;
        }

        public double AltitudeKm { get; }
        public double InclinationDeg { get; }
        public int Count { get; }

        /// <summary>Mass of each satellite.</summary>
        public double MassKg { get; }

        /// <summary>For a geostationary satellite, the longitude it hangs over.</summary>
        public double LongitudeDeg { get; }

        /// <summary>From the satellites' design: capacity per tonne relative to a basic satellite.</summary>
        public double CapacityFactor { get; }

        /// <summary>From the design: how many degrees lower in the sky dishes still work, so each satellite covers more ground.</summary>
        public double ElevationReliefDeg { get; }

        /// <summary>From the design: added to how customers rate the delay (laser links, on-board processing).</summary>
        public double LatencyBonus { get; }

        public bool IsGeostationary => AltitudeKm >= Coverage.GeostationaryAltitudeKm - 500;

        public Shell WithCount(int count) =>
            new Shell(AltitudeKm, InclinationDeg, count, MassKg, LongitudeDeg, CapacityFactor, ElevationReliefDeg, LatencyBonus);

        /// <summary>"Low orbit", "Medium orbit" or "Geostationary".</summary>
        public string OrbitClass => IsGeostationary ? "Geostationary" : AltitudeKm <= Coverage.LowOrbitMaxKm ? "Low orbit" : "Medium orbit";

        public string Describe() =>
            IsGeostationary ? $"Geostationary at {Math.Abs(LongitudeDeg):0}\u00b0{(LongitudeDeg < 0 ? "W" : "E")}" : $"{AltitudeKm:N0} km at {InclinationDeg:0.#}\u00b0";
    }

    /// <summary>How well an orbit serves a place: the same for a player's network and a rival's.</summary>
    public readonly struct ServiceLevel
    {
        public ServiceLevel(double availability, double latencyFactor)
        {
            Availability = availability;
            LatencyFactor = latencyFactor;
        }

        /// <summary>Share of the time a satellite is in view, 0 to 1.</summary>
        public double Availability { get; }

        /// <summary>How customers rate the delay: up to 1 in low orbit, less in medium orbit, much less from geostationary.</summary>
        public double LatencyFactor { get; }
    }

    /// <summary>
    /// Coverage geometry. A satellite serves the ground within a circle whose size depends on its altitude and on
    /// how low over the horizon a dish can still use it. Satellites spread around an orbit of inclination i spend
    /// their time at latitudes between -i and +i, most of it near the edges, so the expected number in view of a
    /// place depends on its latitude: none beyond the inclination plus the footprint, most just inside it.
    /// </summary>
    public static class Coverage
    {
        public const double EarthRadiusKm = 6378.137;
        public const double GeostationaryAltitudeKm = 35_786;
        public const double LowOrbitMaxKm = 2_000;

        /// <summary>Capacity of one tonne of communications satellite in low orbit, in units (one unit serves one home).</summary>
        public const double UnitsPerTonne = 25_000;

        /// <summary>A geostationary satellite has big antennas and a lot of power: this many times the capacity per tonne.</summary>
        public const double GeostationaryCapacityFactor = 2;

        /// <summary>An IoT device uses this much capacity.</summary>
        public const double UnitsPerIotDevice = 0.002;

        /// <summary>Lowest elevation a user's dish works at: broadband needs satellites higher in the sky than IoT does.</summary>
        public static double MinElevationDeg(NetworkProduct product, double altitudeKm)
        {
            if (product == NetworkProduct.IoT) return altitudeKm >= GeostationaryAltitudeKm - 500 ? 5 : 10;
            if (altitudeKm >= GeostationaryAltitudeKm - 500) return 10;
            return altitudeKm <= LowOrbitMaxKm ? 25 : 20;
        }

        /// <summary>
        /// Lowest elevation for a design with better antennas: dishes work this much lower in the sky, but never below
        /// 10 degrees for broadband or 5 for IoT (IoT gains half as much: its antennas were never the limit).
        /// </summary>
        public static double MinElevationDeg(NetworkProduct product, double altitudeKm, double reliefDeg)
        {
            double basic = MinElevationDeg(product, altitudeKm);
            return product == NetworkProduct.IoT ? Math.Max(Math.Min(basic, 5), basic - reliefDeg / 2) : Math.Max(Math.Min(basic, 10), basic - reliefDeg);
        }

        public static double MinElevationDeg(NetworkProduct product, Shell shell) =>
            MinElevationDeg(product, shell.AltitudeKm, shell.ElevationReliefDeg);

        /// <summary>Radius of the ground a satellite serves, as an angle at the Earth's centre (radians).</summary>
        public static double FootprintRad(double altitudeKm, double minElevationDeg)
        {
            double e = minElevationDeg * Math.PI / 180;
            double ratio = EarthRadiusKm / (EarthRadiusKm + Math.Max(1, altitudeKm));
            return Math.Max(0, Math.Acos(Clamp(ratio * Math.Cos(e), -1, 1)) - e);
        }

        public static double FootprintDeg(double altitudeKm, NetworkProduct product, double reliefDeg = 0) =>
            FootprintRad(altitudeKm, MinElevationDeg(product, altitudeKm, reliefDeg)) * 180 / Math.PI;

        public static double FootprintDeg(Shell shell, NetworkProduct product) =>
            FootprintDeg(shell.AltitudeKm, product, shell.ElevationReliefDeg);

        /// <summary>Capacity per satellite falls off above about 600 km: the signal has further to go.</summary>
        public static double ThroughputFactor(double altitudeKm)
        {
            if (altitudeKm >= GeostationaryAltitudeKm - 500) return GeostationaryCapacityFactor;
            return altitudeKm <= 600 ? 1 : Math.Max(0.25, Math.Sqrt(600 / altitudeKm));
        }

        /// <summary>
        /// How customers rate the delay of a connection through a satellite at this altitude: a basic low-orbit satellite
        /// relaying through ground gateways rates 0.92, and laser links and on-board processing (<paramref name="bonus"/>)
        /// bring it to 1. Medium orbit starts at 0.8, geostationary at 0.35.
        /// </summary>
        public static double LatencyFactor(double altitudeKm, double bonus = 0)
        {
            double basic = altitudeKm >= GeostationaryAltitudeKm - 500 ? 0.35 : altitudeKm <= LowOrbitMaxKm ? 0.92 : 0.8;
            return Math.Min(1, basic + bonus);
        }

        public static double LatencyFactor(Shell shell) => LatencyFactor(shell.AltitudeKm, shell.LatencyBonus);

        /// <summary>Capacity of a whole shell, in units, before any of it is wasted over empty ocean.</summary>
        public static double CapacityUnits(Shell shell) =>
            shell.Count * shell.MassKg / 1000 * UnitsPerTonne * ThroughputFactor(shell.AltitudeKm) * shell.CapacityFactor;

        /// <summary>
        /// Expected number of a shell's satellites in view of a place at this latitude (not for geostationary
        /// satellites). The satellites are spread evenly in time along the orbit and over every longitude.
        /// </summary>
        public static double SatellitesInView(Shell shell, double latitudeDeg, double minElevationDeg)
        {
            if (shell.Count <= 0 || shell.IsGeostationary) return 0;
            double lambda = FootprintRad(shell.AltitudeKm, minElevationDeg);
            if (lambda <= 0) return 0;
            double sinI = Math.Abs(Math.Sin(shell.InclinationDeg * Math.PI / 180));
            double phi = latitudeDeg * Math.PI / 180;
            const int steps = 90;
            double sum = 0;
            for (int s = 0; s < steps; s++)
            {
                // Argument of latitude, evenly spread: the satellite's latitude follows from it.
                double u = (s + 0.5) / steps * 2 * Math.PI;
                double satLat = Math.Asin(Clamp(sinI * Math.Sin(u), -1, 1));
                sum += LongitudeShareInView(phi, satLat, lambda);
            }
            return shell.Count * sum / steps;
        }

        /// <summary>Share of the circle of latitude <paramref name="satLat"/> within <paramref name="lambda"/> of a place at <paramref name="phi"/>.</summary>
        private static double LongitudeShareInView(double phi, double satLat, double lambda)
        {
            double denominator = Math.Cos(phi) * Math.Cos(satLat);
            if (denominator < 1e-9) return Math.Abs(phi - satLat) <= lambda ? 1 : 0;
            double c = (Math.Cos(lambda) - Math.Sin(phi) * Math.Sin(satLat)) / denominator;
            if (c <= -1) return 1;
            if (c >= 1) return 0;
            return Math.Acos(c) / Math.PI;
        }

        /// <summary>Whether a geostationary satellite is above the horizon (and high enough) from a place.</summary>
        public static bool GeostationaryInView(Shell shell, double latitudeDeg, double longitudeDeg, double minElevationDeg)
        {
            if (!shell.IsGeostationary || shell.Count <= 0) return false;
            double lambda = FootprintRad(shell.AltitudeKm, minElevationDeg);
            double phi = latitudeDeg * Math.PI / 180;
            double dLon = (longitudeDeg - shell.LongitudeDeg) * Math.PI / 180;
            double central = Math.Acos(Clamp(Math.Cos(phi) * Math.Cos(dLon), -1, 1));
            return central <= lambda;
        }

        /// <summary>How well a set of shells serves one place with a product.</summary>
        public static ServiceLevel AtPoint(IReadOnlyList<Shell> shells, double latitudeDeg, double longitudeDeg, NetworkProduct product)
        {
            double k = 0, kLatency = 0;
            bool geo = false;
            double geoLatency = 0;
            foreach (var shell in shells)
            {
                double elevation = MinElevationDeg(product, shell);
                if (shell.IsGeostationary)
                {
                    if (GeostationaryInView(shell, latitudeDeg, longitudeDeg, elevation))
                    {
                        geo = true;
                        geoLatency = Math.Max(geoLatency, LatencyFactor(shell));
                    }
                    continue;
                }
                double n = SatellitesInView(shell, latitudeDeg, elevation);
                k += n;
                kLatency += n * LatencyFactor(shell);
            }
            double moving = 1 - Math.Exp(-k);
            double g = geo ? 1 : 0;
            double availability = 1 - (1 - moving) * (1 - g);
            if (availability <= 1e-9) return new ServiceLevel(0, 0);
            double movingLatency = k > 0 ? kLatency / k : 1;
            double latency = (moving * movingLatency + (1 - moving) * g * geoLatency) / availability;
            return new ServiceLevel(availability, latency);
        }

        /// <summary>How well a set of shells serves a region's customers, averaged over where they live.</summary>
        public static ServiceLevel InRegion(IReadOnlyList<Shell> shells, NetworkRegion region, NetworkProduct product)
        {
            if (shells.Count == 0) return new ServiceLevel(0, 0);
            double a = 0, l = 0;
            foreach (var p in region.Points)
            {
                var s = AtPoint(shells, p.lat, p.lon, product);
                a += s.Availability;
                l += s.Availability * s.LatencyFactor;
            }
            return new ServiceLevel(a / region.Points.Count, a > 0 ? l / a : 0);
        }

        /// <summary>
        /// Share of a moving shell's time (and so of its capacity) spent where it can serve a region's customers,
        /// before the overlap between regions is taken out. Zero for geostationary satellites.
        /// </summary>
        public static double RawTimeShare(Shell shell, NetworkRegion region)
        {
            if (shell.IsGeostationary || shell.Count <= 0) return 0;
            double lambda = FootprintDeg(shell, NetworkProduct.Broadband);
            double low = Math.Max(-90, region.MinLatitudeDeg - lambda);
            double high = Math.Min(90, region.MaxLatitudeDeg + lambda);
            return Math.Max(0, LatitudeFraction(shell.InclinationDeg, high) - LatitudeFraction(shell.InclinationDeg, low)) * region.LongitudeShare;
        }

        /// <summary>Share of the time a satellite in this orbit spends south of a latitude.</summary>
        public static double LatitudeFraction(double inclinationDeg, double latitudeDeg)
        {
            double sinI = Math.Abs(Math.Sin(inclinationDeg * Math.PI / 180));
            double sinPhi = Math.Sin(latitudeDeg * Math.PI / 180);
            if (sinI < 1e-6) return latitudeDeg < 0 ? 0 : 1;
            return 0.5 + Math.Asin(Clamp(sinPhi / sinI, -1, 1)) / Math.PI;
        }

        /// <summary>
        /// A moving shell's capacity in each region, in units: its time over each region, scaled down where the regions
        /// overlap so the shares never add up to more than the whole.
        /// </summary>
        public static Dictionary<string, double> CapacityByRegion(Shell shell, IReadOnlyList<NetworkRegion> regions, double multiplier = 1)
        {
            var result = new Dictionary<string, double>();
            if (shell.IsGeostationary) return result;
            double total = 0;
            var shares = new double[regions.Count];
            for (int i = 0; i < regions.Count; i++)
            {
                shares[i] = RawTimeShare(shell, regions[i]);
                total += shares[i];
            }
            double scale = total > 1 ? 1 / total : 1;
            double capacity = CapacityUnits(shell) * multiplier;
            for (int i = 0; i < regions.Count; i++) result[regions[i].Id] = capacity * shares[i] * scale;
            return result;
        }

        /// <summary>Whether a geostationary satellite sees enough of a region (a third of its customer spots) to sell there.</summary>
        public static bool GeostationaryServes(Shell shell, NetworkRegion region)
        {
            int seen = 0;
            foreach (var p in region.Points)
            {
                if (GeostationaryInView(shell, p.lat, p.lon, MinElevationDeg(NetworkProduct.Broadband, shell))) seen++;
            }
            return seen * 3 >= region.Points.Count;
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
