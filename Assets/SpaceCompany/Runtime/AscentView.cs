using System;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Orbits;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>Shows a rocket climbing from its pad to orbit insertion, with a trail.</summary>
    public sealed class AscentView : MonoBehaviour
    {
        private const int TrailSamples = 64;

        private LineRenderer _trail;
        private Vector3[] _points;
        private Vector3d _siteUp;
        private Vector3d _insertionUp;
        private double _siteRadius;

        public LaunchPlan Plan { get; private set; }
        public string FlightName { get; private set; }
        public string PayloadName { get; private set; }
        public GlobeMarker Marker { get; private set; }
        public bool Finished { get; private set; }

        /// <summary>How the flight goes; a failed one stops where it was lost.</summary>
        public Core.Rockets.LaunchOutcome Outcome { get; private set; } = Core.Rockets.LaunchOutcome.Success;

        /// <summary>True once a failing rocket has got as far as it was going to.</summary>
        public bool Failed { get; private set; }

        public static AscentView Create(LaunchPlan plan, string flightName, string payloadName, Transform parent,
            Core.Rockets.LaunchOutcome outcome = null)
        {
            var go = new GameObject("Ascent: " + flightName);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<AscentView>();
            view.Plan = plan;
            view.FlightName = flightName;
            view.PayloadName = payloadName;
            view.Outcome = outcome ?? Core.Rockets.LaunchOutcome.Success;

            var siteEcef = Wgs84.ToEcef(plan.Site.Position);
            view._siteRadius = siteEcef.Magnitude;
            view._siteUp = siteEcef.Normalized;
            if (plan.Orbit != null)
            {
                view._insertionUp = GroundTrack.EarthFixedPosition(plan.Orbit, plan.InsertionUtc).Normalized;
            }
            else
            {
                // A hop lands a little east of the pad.
                var east = Vector3d.Cross(new Vector3d(0, 0, 1), view._siteUp);
                east = east.Magnitude < 1e-9 ? new Vector3d(1, 0, 0) : east.Normalized;
                view._insertionUp = (view._siteUp + east * SuborbitalDownrange).Normalized;
            }

            var color = new Color(1f, 0.85f, 0.5f);
            view.Marker = GlobeMarker.Create(flightName, color, go.transform, 0.01f);

            var lineObject = new GameObject("Trail");
            lineObject.transform.SetParent(go.transform, false);
            view._trail = lineObject.AddComponent<LineRenderer>();
            view._trail.useWorldSpace = true;
            view._trail.sharedMaterial = MaterialFactory.Unlit(Color.white);
            view._trail.startColor = new Color(1f, 0.6f, 0.2f, 0.9f);
            view._trail.endColor = color;
            view._trail.alignment = LineAlignment.View;
            view._trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view._points = new Vector3[TrailSamples];
            view._trail.positionCount = TrailSamples;
            return view;
        }

        /// <summary>Progress from liftoff (0) to orbit insertion (1).</summary>
        public double Progress(DateTime nowUtc) =>
            System.Math.Max(0, System.Math.Min(1, (nowUtc - Plan.LaunchUtc).TotalSeconds / System.Math.Max(1, Plan.AscentDurationS)));

        public void Refresh(DateTime nowUtc, Camera cam)
        {
            var globe = GlobeContext.Instance;
            if (globe == null || globe.Georeference == null) return;

            double s = Progress(nowUtc);
            if (!Outcome.Succeeded && s >= Outcome.FailedAtFraction)
            {
                s = Outcome.FailedAtFraction;
                Failed = true;
            }
            for (int i = 0; i < TrailSamples; i++)
            {
                _points[i] = globe.EcefToWorld(PathPoint(s * i / (TrailSamples - 1)));
            }
            _trail.SetPositions(_points);
            if (cam != null)
            {
                _trail.widthMultiplier = Vector3.Distance(cam.transform.position, globe.EarthCentreWorld) * 0.002f;
            }
            Marker.EcefPosition = PathPoint(s);
            Finished = s >= 1 || Failed;
        }

        /// <summary>How far east of the pad a hop comes down, as a fraction of the Earth's radius (about 25 km).</summary>
        private const double SuborbitalDownrange = 0.004;

        /// <summary>Point along the ascent: climbs steeply first, then turns towards horizontal flight. A hop goes up and comes back down.</summary>
        private Vector3d PathPoint(double s)
        {
            if (Plan.IsSuborbital)
            {
                double up = System.Math.Sin(s * System.Math.PI);
                double r = _siteRadius + (Plan.Target.AltitudeM + Earth.RadiusM - _siteRadius) * up;
                return Slerp(_siteUp, _insertionUp, s) * r;
            }
            double heightFraction = System.Math.Pow(System.Math.Sin(s * System.Math.PI / 2), 0.7);
            double radius = _siteRadius + (Plan.Target.AltitudeM + Earth.RadiusM - _siteRadius) * heightFraction;
            double along = s * s; // downrange distance grows slowly at first
            return Slerp(_siteUp, _insertionUp, along) * radius;
        }

        private static Vector3d Slerp(Vector3d a, Vector3d b, double t)
        {
            double dot = System.Math.Max(-1, System.Math.Min(1, Vector3d.Dot(a, b)));
            double theta = System.Math.Acos(dot);
            if (theta < 1e-9) return a;
            double sinTheta = System.Math.Sin(theta);
            return (a * System.Math.Sin((1 - t) * theta) + b * System.Math.Sin(t * theta)) / sinTheta;
        }
    }
}
