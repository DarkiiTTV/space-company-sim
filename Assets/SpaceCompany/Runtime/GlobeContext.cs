using CesiumForUnity;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Converts between the simulation's Earth-fixed (ECEF) coordinates and Unity world space,
    /// through the scene's <see cref="CesiumGeoreference"/>. The georeference uses a true origin,
    /// so Earth's centre sits at the georeference's position in the Unity scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GlobeContext : MonoBehaviour
    {
        [SerializeField] private CesiumGeoreference georeference;

        public static GlobeContext Instance { get; private set; }

        public CesiumGeoreference Georeference => georeference;

        private void Awake()
        {
            if (georeference == null)
            {
                georeference = FindFirstObjectByType<CesiumGeoreference>();
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetGeoreference(CesiumGeoreference value) => georeference = value;

        public Vector3 EcefToWorld(Vector3d ecef)
        {
            double3 local = georeference.TransformEarthCenteredEarthFixedPositionToUnity(new double3(ecef.X, ecef.Y, ecef.Z));
            return georeference.transform.TransformPoint(new Vector3((float)local.x, (float)local.y, (float)local.z));
        }

        public Vector3 EcefDirectionToWorld(Vector3d direction)
        {
            double3 local = georeference.TransformEarthCenteredEarthFixedDirectionToUnity(new double3(direction.X, direction.Y, direction.Z));
            return georeference.transform.TransformDirection(new Vector3((float)local.x, (float)local.y, (float)local.z)).normalized;
        }

        public Vector3d WorldToEcef(Vector3 world)
        {
            Vector3 local = georeference.transform.InverseTransformPoint(world);
            double3 ecef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(local.x, local.y, local.z));
            return new Vector3d(ecef.x, ecef.y, ecef.z);
        }

        public Vector3 GeodeticToWorld(GeodeticPosition position) => EcefToWorld(Wgs84.ToEcef(position));

        /// <summary>World-space position of Earth's centre.</summary>
        public Vector3 EarthCentreWorld => EcefToWorld(Vector3d.Zero);
    }
}
