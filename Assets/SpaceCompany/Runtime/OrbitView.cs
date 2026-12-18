using System;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Time;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Draws one satellite: its marker, its orbit (as it sits in space right now) and, when
    /// selected, its ground track for the next orbit.
    /// </summary>
    public sealed class OrbitView : MonoBehaviour
    {
        private const int OrbitSamples = 256;
        private const int TrackSamples = 360;
        private const double TrackHeightM = 15_000;

        private LineRenderer _orbitLine;
        private LineRenderer _trackLine;
        private Vector3[] _orbitPoints;
        private Vector3[] _trackPoints;

        public SatelliteInfo Satellite { get; private set; }
        public GlobeMarker Marker { get; private set; }
        public bool ShowOrbit { get; set; } = true;
        public bool ShowGroundTrack { get; set; }

        public static OrbitView Create(SatelliteInfo satellite, Color color, Transform parent)
        {
            var go = new GameObject("Orbit: " + satellite.Name);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<OrbitView>();
            view.Satellite = satellite;
            view._orbitLine = CreateLine("Orbit", go.transform, color, OrbitSamples + 1, loop: false);
            view._trackLine = CreateLine("Ground track", go.transform, new Color(color.r, color.g, color.b, 0.8f), TrackSamples, loop: false);
            view._orbitPoints = new Vector3[OrbitSamples + 1];
            view._trackPoints = new Vector3[TrackSamples];
            view.Marker = GlobeMarker.Create(satellite.Name, color, go.transform, 0.009f);
            view.Marker.Payload = satellite;
            return view;
        }

        public void Refresh(DateTime nowUtc, Camera cam)
        {
            var globe = GlobeContext.Instance;
            if (globe == null || globe.Georeference == null) return;

            var orbit = Satellite.Orbit;
            Marker.EcefPosition = GroundTrack.EarthFixedPosition(orbit, nowUtc);

            float width = cam != null ? Vector3.Distance(cam.transform.position, globe.EarthCentreWorld) * 0.0015f : 10_000f;

            _orbitLine.enabled = ShowOrbit;
            if (ShowOrbit)
            {
                // The orbit is fixed in inertial space; draw it rotated into today's Earth-fixed frame.
                double period = orbit.PeriodSeconds;
                for (int i = 0; i <= OrbitSamples; i++)
                {
                    var eci = orbit.PositionAt(nowUtc.AddSeconds(period * i / OrbitSamples));
                    _orbitPoints[i] = globe.EcefToWorld(Astronomy.InertialToEarthFixed(eci, nowUtc));
                }
                _orbitLine.SetPositions(_orbitPoints);
                _orbitLine.widthMultiplier = width;
            }

            _trackLine.enabled = ShowGroundTrack;
            if (ShowGroundTrack)
            {
                double period = orbit.PeriodSeconds;
                for (int i = 0; i < TrackSamples; i++)
                {
                    var sub = GroundTrack.SubSatellitePoint(orbit, nowUtc.AddSeconds(period * i / (TrackSamples - 1)));
                    _trackPoints[i] = globe.GeodeticToWorld(new GeodeticPosition(sub.LatitudeDeg, sub.LongitudeDeg, TrackHeightM));
                }
                _trackLine.SetPositions(_trackPoints);
                _trackLine.widthMultiplier = width * 0.8f;
            }
        }

        private static LineRenderer CreateLine(string name, Transform parent, Color color, int count, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = count;
            line.sharedMaterial = MaterialFactory.Unlit(Color.white);
            line.startColor = color;
            line.endColor = color;
            line.numCapVertices = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            return line;
        }
    }
}
