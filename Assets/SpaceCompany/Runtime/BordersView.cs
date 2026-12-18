using System.Collections.Generic;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Thin lines along the land borders between countries, plus an optional highlighted
    /// outline (your home country). Lines float slightly above the ground so terrain doesn't
    /// hide them; the float height shrinks as the camera comes closer.
    /// </summary>
    public sealed class BordersView : MonoBehaviour
    {
        private static readonly Color BorderColor = new Color(1f, 1f, 1f, 0.5f);

        private MeshRenderer _borders;
        private MeshRenderer _highlight;
        private bool _built;
        private Country _highlightCountry;
        private Color _highlightColor;

        public bool ShowBorders { get; set; } = true;

        public static BordersView Create(Transform parent)
        {
            var go = new GameObject("Country borders");
            go.transform.SetParent(parent, false);
            return go.AddComponent<BordersView>();
        }

        /// <summary>Outlines one country (coasts included) in a colour, or clears it with null.</summary>
        public void Highlight(Country country, Color color)
        {
            _highlightCountry = country;
            _highlightColor = color;
            if (_highlight != null)
            {
                Destroy(_highlight.gameObject);
                _highlight = null;
            }
            if (_built && country != null) _highlight = BuildMesh("Home country", country.Rings, color, closed: true);
        }

        private void LateUpdate()
        {
            var globe = GlobeContext.Instance;
            if (globe == null || globe.Georeference == null) return;

            if (!_built)
            {
                _built = true;
                transform.SetPositionAndRotation(globe.EarthCentreWorld, Quaternion.identity);
                var lines = WorldAtlas.Borders;
                if (lines != null) _borders = BuildMesh("Land borders", lines, BorderColor, closed: false);
                if (_highlightCountry != null) Highlight(_highlightCountry, _highlightColor);
            }

            if (_borders != null) _borders.enabled = ShowBorders;

            // Lift the lines above the terrain: higher when seen from far away.
            var cam = Camera.main;
            if (cam != null)
            {
                double altitude = Vector3.Distance(cam.transform.position, transform.position) - Wgs84.EquatorialRadiusM;
                double lift = System.Math.Max(2_500, System.Math.Min(9_000, altitude * 0.06));
                float scale = (float)(1 + lift / Wgs84.EquatorialRadiusM);
                transform.localScale = new Vector3(scale, scale, scale);
            }
        }

        private MeshRenderer BuildMesh(string name, IReadOnlyList<GeoLine> lines, Color color, bool closed)
        {
            var globe = GlobeContext.Instance;
            Vector3 centre = transform.position;
            var vertices = new List<Vector3>();
            var indices = new List<int>();

            foreach (var line in lines)
            {
                int start = vertices.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    vertices.Add(globe.GeodeticToWorld(new GeodeticPosition(line.Latitudes[i], line.Longitudes[i])) - centre);
                    if (i > 0)
                    {
                        indices.Add(start + i - 1);
                        indices.Add(start + i);
                    }
                }
                if (closed && line.Count > 2)
                {
                    indices.Add(start + line.Count - 1);
                    indices.Add(start);
                }
            }

            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            var white = new Color[vertices.Count];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            mesh.colors = white;
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (float)(Wgs84.EquatorialRadiusM * 2.2));

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFactory.Unlit(color);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
