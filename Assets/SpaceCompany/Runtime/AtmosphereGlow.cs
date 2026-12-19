using SpaceCompany.Core.Geo;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// The thin blue glow of the atmosphere around the Earth's edge: bright on the day side, warm at sunrise and
    /// sunset, dark at night, and a lit ring when the Sun is behind the Earth. A flat ring mesh facing the camera,
    /// placed between the camera and the Earth and shaped to the Earth's outline, recoloured every frame.
    /// </summary>
    public sealed class AtmosphereGlow
    {
        private const int Segments = 180;
        private const float Flattening = 1f / 298.257f;

        // Ring radii as a share of the Earth's outline: haze inside the edge, glow outside it.
        private static readonly float[] Radii =
            { 0.86f, 0.92f, 0.95f, 0.97f, 0.983f, 0.992f, 0.997f, 1f, 1.003f, 1.008f, 1.015f, 1.025f, 1.04f, 1.06f, 1.09f, 1.13f, 1.18f };

        private static readonly Color Day = new Color(0.35f, 0.6f, 1f);
        private static readonly Color Dusk = new Color(1f, 0.55f, 0.3f);

        private readonly bool _linear;
        private readonly GameObject _object;
        private readonly Mesh _mesh;
        private readonly Vector3[] _vertices;
        private readonly Color[] _colors;
        private readonly float[] _profile;
        private float _builtSquash = -1;

        public AtmosphereGlow(bool linearColorSpace)
        {
            _linear = linearColorSpace;
            int rings = Radii.Length;
            _vertices = new Vector3[rings * (Segments + 1)];
            _colors = new Color[_vertices.Length];
            _profile = new float[rings];
            for (int r = 0; r < rings; r++) _profile[r] = Profile(Radii[r]);

            var uv = new Vector2[_vertices.Length];
            var triangles = new int[(rings - 1) * Segments * 6];
            int t = 0;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s <= Segments; s++) uv[r * (Segments + 1) + s] = new Vector2(0.5f, 0.5f); // the plain white middle of the default texture
            }
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < Segments; s++)
                {
                    int a = r * (Segments + 1) + s, b = a + 1, c = a + Segments + 1, d = c + 1;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            _mesh = new Mesh { name = "Atmosphere glow" };
            _mesh.MarkDynamic();
            Shape(1);
            _mesh.vertices = _vertices;
            _mesh.uv = uv;
            _mesh.colors = _colors;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(3, 3, 1));

            // Drawn with the see-through objects, after the Earth.
            var material = SkyView.SkyMaterial(null, 3050);
            _object = SkyView.MakeRenderer("Atmosphere glow", null, _mesh, material).gameObject;
        }

        public void Destroy()
        {
            if (_object != null) Object.Destroy(_object);
        }

        /// <param name="toSun">Unit vector towards the Sun (world space), the same one that lights the globe.</param>
        /// <param name="north">Unit vector along the Earth's axis towards the North Pole (world space).</param>
        public void Update(Camera cam, Vector3 earthCentre, Vector3 toSun, Vector3 north)
        {
            Vector3 camPos = cam.transform.position;
            Vector3 toEarth = earthCentre - camPos;
            float d = toEarth.magnitude;
            float radius = (float)Wgs84.EquatorialRadiusM;
            bool show = d > radius * 1.002f;
            if (_object.activeSelf != show) _object.SetActive(show);
            if (!show) return;

            Vector3 v = toEarth / d;
            float cosB = radius / d;               // angle at the Earth's centre between the camera and the edge
            float sinB = Mathf.Sqrt(1 - cosB * cosB);
            float edgeAngle = Mathf.Asin(cosB);    // how big the Earth looks from here

            // Lay the ring in a plane halfway to the Earth's surface, sized so its radius 1 is the Earth's edge.
            float distance = Mathf.Max(cam.nearClipPlane * 1.5f, (d - radius) * 0.5f);
            float edge = distance * Mathf.Tan(edgeAngle);

            // Up in the ring's plane is the Earth's axis as seen from here; the outline is a little squashed along it.
            Vector3 axis = north - Vector3.Dot(north, v) * v;
            Vector3 e1 = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.Cross(v, Mathf.Abs(v.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Quaternion rotation = Quaternion.LookRotation(v, e1);
            Vector3 e2 = rotation * Vector3.right;
            float alongAxis = Vector3.Dot(north, v);
            float squash = 1 - Flattening * (1 - alongAxis * alongAxis);

            _object.transform.SetPositionAndRotation(camPos + v * distance, rotation);
            _object.transform.localScale = new Vector3(edge, edge, 1);
            if (Mathf.Abs(squash - _builtSquash) > 1e-5f)
            {
                Shape(squash);
                _mesh.vertices = _vertices;
            }

            // Colour round the ring from the sunlight on that stretch of the edge.
            Vector3 sunInPlane = toSun - Vector3.Dot(toSun, v) * v;
            float sunInPlaneLength = sunInPlane.magnitude;
            Vector3 sunAcross = sunInPlaneLength > 1e-6f ? sunInPlane / sunInPlaneLength : Vector3.zero;
            float behind = Mathf.Pow(Mathf.Max(0, Vector3.Dot(toSun, v)), 8); // Sun behind the Earth: back-lit ring
            int count = Segments + 1;
            for (int s = 0; s <= Segments; s++)
            {
                float angle = 2 * Mathf.PI * s / Segments;
                Vector3 u = Mathf.Cos(angle) * e2 + Mathf.Sin(angle) * e1;
                Vector3 normal = -cosB * v + sinB * u;
                float light = Vector3.Dot(normal, toSun);
                float day = Smooth(-0.25f, 0.35f, light);
                float backLit = behind * (0.6f + 0.4f * Mathf.Max(0, Vector3.Dot(u, sunAcross))) * 0.8f;
                float strength = Mathf.Min(1.2f, day + backLit);
                float warm = Mathf.Exp(-(light / 0.14f) * (light / 0.14f)) * 0.42f;
                Color color = Color.Lerp(Day, Dusk, warm);
                for (int r = 0; r < Radii.Length; r++)
                {
                    float alpha = Mathf.Clamp01(_profile[r] * strength);
                    _colors[r * count + s] = _linear
                        ? new Color(Mathf.GammaToLinearSpace(color.r), Mathf.GammaToLinearSpace(color.g), Mathf.GammaToLinearSpace(color.b), Mathf.Pow(alpha, 2.2f))
                        : new Color(color.r, color.g, color.b, alpha);
                }
            }
            _mesh.colors = _colors;
        }

        private void Shape(float squash)
        {
            _builtSquash = squash;
            int count = Segments + 1;
            for (int r = 0; r < Radii.Length; r++)
            {
                for (int s = 0; s <= Segments; s++)
                {
                    float angle = 2 * Mathf.PI * s / Segments;
                    _vertices[r * count + s] = new Vector3(Mathf.Cos(angle) * Radii[r], Mathf.Sin(angle) * Radii[r] * squash, 0);
                }
            }
        }

        /// <summary>How thick the haze looks at a radius (1 = the Earth's edge): rising to the edge, then a thin glowing shell.</summary>
        private static float Profile(float rho) => rho < 1
            ? 0.55f * Mathf.Exp(-(1 - rho) / 0.025f)
            : 0.55f * Mathf.Exp(-(rho - 1) / 0.012f) + 0.08f * Mathf.Exp(-(rho - 1) / 0.05f);

        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }
    }
}
