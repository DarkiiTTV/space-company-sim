using System;
using System.Collections.Generic;
using SpaceCompany.Core.Orbits;

namespace SpaceCompany.Core.World
{
    /// <summary>A satellite shown on the globe.</summary>
    public sealed class SatelliteInfo
    {
        public SatelliteInfo(string name, string owner, KeplerOrbit orbit)
        {
            Name = name;
            Owner = owner;
            Orbit = orbit;
        }

        public string Name { get; }
        public string Owner { get; }
        public KeplerOrbit Orbit { get; }
    }

    /// <summary>Demo satellites for the globe prototype, one per common orbit type.</summary>
    public static class SatelliteCatalog
    {
        /// <summary>The first year the demo satellite at this place in <see cref="Demo"/> could be up there (for a game set in the past).</summary>
        public static int DemoYear(int index) => index == 0 ? 1971 : index == 1 ? 1972 : 1964;

        public static List<SatelliteInfo> Demo(DateTime epochUtc) => new List<SatelliteInfo>
        {
            new SatelliteInfo("Demo station (LEO, 51.6°)", "Demo client",
                KeplerOrbit.Circular(420_000, 51.6, raanDeg: 40, epochUtc)),
            new SatelliteInfo("Demo imager (sun-synchronous)", "Demo client",
                KeplerOrbit.Circular(700_000, 98.2, raanDeg: 200, epochUtc, meanAnomalyDeg: 120)),
            new SatelliteInfo("Demo comsat (transfer orbit)", "Demo client",
                KeplerOrbit.FromApsides(250_000, 35_786_000, 27.0, raanDeg: 300, argumentOfPeriapsisDeg: 180, epochUtc)),
            new SatelliteInfo("Demo comsat (geostationary)", "Demo client",
                KeplerOrbit.Circular(35_786_000, 0.0, raanDeg: 0, epochUtc, meanAnomalyDeg: 250)),
        };
    }
}
