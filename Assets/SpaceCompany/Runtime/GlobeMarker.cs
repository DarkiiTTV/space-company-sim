using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// A clickable dot on or above the globe that keeps a constant size on screen.
    /// </summary>
    public sealed class GlobeMarker : MonoBehaviour
    {
        [SerializeField] private float screenSize = 0.012f;

        private Renderer _renderer;
        private Color _baseColor;
        private bool _highlighted;
        private bool _billboard;

        public Vector3d EcefPosition { get; set; }
        public string Label { get; set; }
        public object Payload { get; set; }

        /// <summary>True when the marker is on the side of Earth facing the camera (or above the horizon).</summary>
        public bool IsVisibleFromCamera { get; private set; }

        public static GlobeMarker Create(string name, Color color, Transform parent, float screenSize = 0.012f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            // Selection is done in screen space, so the primitive's collider isn't needed.
            Object.Destroy(go.GetComponent<Collider>());
            var marker = go.AddComponent<GlobeMarker>();
            marker.screenSize = screenSize;
            marker._renderer = go.GetComponent<Renderer>();
            marker._renderer.sharedMaterial = MaterialFactory.Unlit(color);
            marker._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker._renderer.receiveShadows = false;
            marker._baseColor = color;
            marker.Label = name;
            return marker;
        }

        /// <summary>A flat picture (such as a company logo) that always faces the camera.</summary>
        public static GlobeMarker CreateBillboard(string name, Texture texture, Transform parent, float screenSize = 0.03f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            Object.Destroy(go.GetComponent<Collider>());
            var marker = go.AddComponent<GlobeMarker>();
            marker.screenSize = screenSize;
            marker._billboard = true;
            marker._renderer = go.GetComponent<Renderer>();
            var material = MaterialFactory.Unlit(Color.white);
            material.mainTexture = texture;
            marker._renderer.sharedMaterial = material;
            marker._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker._renderer.receiveShadows = false;
            marker._baseColor = Color.white;
            marker.Label = name;
            return marker;
        }

        /// <summary>Swaps the picture on a billboard marker.</summary>
        public void SetTexture(Texture texture)
        {
            if (_billboard) _renderer.sharedMaterial.mainTexture = texture;
        }

        /// <summary>Changes a dot's colour (a billboard keeps its picture).</summary>
        public void SetColor(Color color)
        {
            _baseColor = color;
            if (!_billboard && !_highlighted) _renderer.sharedMaterial.color = color;
        }

        public void SetHighlighted(bool highlighted)
        {
            if (_highlighted == highlighted) return;
            _highlighted = highlighted;
            if (!_billboard) _renderer.sharedMaterial.color = highlighted ? Color.white : _baseColor;
        }

        private void LateUpdate()
        {
            var globe = GlobeContext.Instance;
            var cam = Camera.main;
            if (globe == null || globe.Georeference == null || cam == null) return;

            Vector3 world = globe.EcefToWorld(EcefPosition);
            transform.position = world;

            float distance = Vector3.Distance(cam.transform.position, world);
            float scale = distance * screenSize * (_highlighted ? 1.6f : 1f) * (cam.fieldOfView / 60f);
            transform.localScale = new Vector3(scale, scale, scale);
            if (_billboard) transform.rotation = cam.transform.rotation;

            IsVisibleFromCamera = !IsBehindEarth(globe, cam.transform.position, world);
            _renderer.enabled = IsVisibleFromCamera;
        }

        /// <summary>Checks whether the straight line from the camera to a point passes through the Earth.</summary>
        public static bool IsBehindEarth(GlobeContext globe, Vector3 cameraWorld, Vector3 pointWorld)
        {
            Vector3 centre = globe.EarthCentreWorld;
            Vector3 toPoint = pointWorld - cameraWorld;
            float length = toPoint.magnitude;
            if (length < 1f) return false;
            Vector3 dir = toPoint / length;

            // Closest approach of the sight line to Earth's centre, using a slightly small sphere.
            float along = Vector3.Dot(centre - cameraWorld, dir);
            if (along <= 0 || along >= length) return false;
            Vector3 closest = cameraWorld + dir * along;
            float radius = (float)Wgs84.PolarRadiusM * 0.995f;
            return (closest - centre).sqrMagnitude < radius * radius;
        }
    }
}
