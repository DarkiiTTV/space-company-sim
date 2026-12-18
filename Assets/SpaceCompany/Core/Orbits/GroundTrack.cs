using System;
using System.Collections.Generic;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Time;

namespace SpaceCompany.Core.Orbits
{
    public static class GroundTrack
    {
        /// <summary>Earth-fixed (ECEF) position of an orbiting object at a given time.</summary>
        public static Vector3d EarthFixedPosition(KeplerOrbit orbit, DateTime utc) =>
            Astronomy.InertialToEarthFixed(orbit.PositionAt(utc), utc);

        /// <summary>Sub-satellite point (latitude, longitude, altitude) at a given time.</summary>
        public static GeodeticPosition SubSatellitePoint(KeplerOrbit orbit, DateTime utc) =>
            Wgs84.FromEcef(EarthFixedPosition(orbit, utc));

        /// <summary>
        /// Samples the ground track from <paramref name="startUtc"/> over <paramref name="durationSeconds"/>.
        /// </summary>
        public static List<GeodeticPosition> Sample(KeplerOrbit orbit, DateTime startUtc, double durationSeconds, int samples)
        {
            if (samples < 2) throw new ArgumentOutOfRangeException(nameof(samples));
            var points = new List<GeodeticPosition>(samples);
            for (int i = 0; i < samples; i++)
            {
                double t = durationSeconds * i / (samples - 1);
                points.Add(SubSatellitePoint(orbit, startUtc.AddSeconds(t)));
            }
            return points;
        }
    }
}
