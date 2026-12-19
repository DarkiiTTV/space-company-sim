using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Sky;
using SpaceCompany.Core.Time;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// The sky behind the globe: the real naked-eye stars, a faint field of smaller ones, the Milky Way, the Sun,
    /// the Moon with its phase and the five bright planets where they really are on the game date, plus the blue
    /// glow of Earth's atmosphere. Everything sits on a sphere centred on the camera and is drawn before the Earth,
    /// so the Earth simply covers what is behind it. Pictures are drawn in code (Core/Sky/SkyTextures.cs).
    /// </summary>
    [DefaultExecutionOrder(50)] // after the camera has moved, before the HUD places labels
    public sealed class SkyView : MonoBehaviour
    {
        private const int FaintStarCount = 20_000;
        private const int MilkyWayWidth = 2048, MilkyWayHeight = 1024;
        private const int MoonTextureSize = 64;
        private const double MoonDiscFraction = 0.92;
        private const int SunTextureSize = 512;
        private const double SunQuadHalfDegrees = 12;
        private const double GlareHalfDegrees = 15;
        private const float HoverRadiusPixels = 10;
        private const double NamedStarMagnitude = 2.6;
        private const int QueueMilkyWay = 1000, QueueStars = 1001, QueuePlanets = 1002, QueueMoon = 1003, QueueSun = 1004;

        private static readonly Dictionary<SkyBody, Color> BodyColors = new Dictionary<SkyBody, Color>
        {
            [SkyBody.Mercury] = new Color(0.95f, 0.9f, 0.85f),
            [SkyBody.Venus] = new Color(1f, 0.98f, 0.92f),
            [SkyBody.Mars] = new Color(1f, 0.62f, 0.45f),
            [SkyBody.Jupiter] = new Color(1f, 0.95f, 0.85f),
            [SkyBody.Saturn] = new Color(1f, 0.92f, 0.75f),
        };

        private static Mesh _quad;

        private SpaceCompanyGame _game;
        private readonly SkyTurn _turn = new SkyTurn(2.0);
        private readonly BodyPosition[] _bodies = new BodyPosition[7];
        private readonly List<int> _namedStars = new List<int>();
        private bool _linear;

        private Transform _root;
        private Texture2D _dot, _glow, _sunTexture, _moonTexture;
        private Material _milkyWayMaterial, _starMaterial, _haloMaterial, _planetMaterial, _planetHaloMaterial;
        private Material _moonMaterial, _moonHaloMaterial, _sunMaterial, _glareMaterial;
        private Mesh _starCores, _starHalos, _planetCores, _planetHalos;
        private Transform _sun, _moon, _moonHalo, _glare;
        private AtmosphereGlow _atmosphere;
        private List<Star> _stars;
        private Task<byte[]> _milkyWayJob;
        private MeshRenderer _milkyWay;
        private float _milkyWayFade;
        private float _builtPixelAngle;
        private bool _mirrored;
        private float[] _moonAlbedo;
        private bool _moonAlbedoMirrored;
        private Vector3 _moonLight;

        /// <summary>Adds the sky to the scene; it follows the game's camera and clock.</summary>
        public static SkyView Create(SpaceCompanyGame game)
        {
            var host = new GameObject("Sky");
            host.transform.SetParent(game.transform, false);
            var sky = host.AddComponent<SkyView>();
            sky._game = game;
            return sky;
        }

        private void Start()
        {
            _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            // The sky frame. Its local axes are the inertial X, Z (celestial north) and Y, so that "up" is north
            // and Unity's left-handed axes line up with the right-handed sky without a mirror.
            _root = new GameObject("Sky dome").transform;

            _dot = MakeTexture(AlphaForBlending(SkyTextures.Dot(32)), 32, 32, true, "Star dot");
            _glow = MakeTexture(AlphaForBlending(SkyTextures.Glow(128)), 128, 128, true, "Glow");
            double sunDisc = System.Math.Tan(0.2666 * Angles.Deg2Rad) / System.Math.Tan(SunQuadHalfDegrees * Angles.Deg2Rad);
            _sunTexture = MakeTexture(AlphaForBlending(SkyTextures.Sun(SunTextureSize, sunDisc)), SunTextureSize, SunTextureSize, true, "Sun");
            _moonTexture = new Texture2D(MoonTextureSize, MoonTextureSize, TextureFormat.RGBA32, true, false)
            {
                name = "Moon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };

            _milkyWayMaterial = SkyMaterial(null, QueueMilkyWay);
            _milkyWayMaterial.color = new Color(1, 1, 1, 0);
            _starMaterial = SkyMaterial(_dot, QueueStars);
            _haloMaterial = SkyMaterial(_glow, QueueStars);
            _planetMaterial = SkyMaterial(_dot, QueuePlanets);
            _planetHaloMaterial = SkyMaterial(_glow, QueuePlanets);
            _moonHaloMaterial = SkyMaterial(_glow, QueueMoon);
            _moonMaterial = SkyMaterial(_moonTexture, QueueMoon);
            _sunMaterial = SkyMaterial(_sunTexture, QueueSun);
            _glareMaterial = SkyMaterial(_glow, 3100); // over the Earth, like glare in a camera lens

            _milkyWay = MakeRenderer("Milky Way", _root, SphereMesh(96, 48), _milkyWayMaterial);
            _milkyWay.enabled = false;

            _stars = LoadStars();
            for (int i = 0; i < _stars.Count; i++)
            {
                if (_stars[i].Name.Length > 0 && _stars[i].Magnitude < NamedStarMagnitude) _namedStars.Add(i);
            }
            _starCores = NewMesh("Stars");
            _starHalos = NewMesh("Star halos");
            MakeRenderer("Stars", _root, _starCores, _starMaterial);
            MakeRenderer("Star halos", _root, _starHalos, _haloMaterial);

            _planetCores = NewMesh("Planets");
            _planetHalos = NewMesh("Planet halos");
            _planetCores.MarkDynamic();
            _planetHalos.MarkDynamic();
            MakeRenderer("Planets", _root, _planetCores, _planetMaterial);
            MakeRenderer("Planet halos", _root, _planetHalos, _planetHaloMaterial);

            _moonHalo = MakeRenderer("Moon glow", _root, Quad(), _moonHaloMaterial).transform;
            _moon = MakeRenderer("Moon", _root, Quad(), _moonMaterial).transform;
            _sun = MakeRenderer("Sun", _root, Quad(), _sunMaterial).transform;
            _glare = MakeRenderer("Sun glare", null, Quad(), _glareMaterial).transform;
            _atmosphere = new AtmosphereGlow(_linear);

            int seed = 7;
            _milkyWayJob = Task.Run(() => SkyTextures.MilkyWay(MilkyWayWidth, MilkyWayHeight, seed));
        }

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
            if (_glare != null) Destroy(_glare.gameObject);
            _atmosphere?.Destroy();
        }

        private void LateUpdate()
        {
            var globe = GlobeContext.Instance;
            if (_root == null || _game == null || _game.Clock == null || globe == null || globe.Georeference == null) return;
            var cam = _game.GlobeCamera != null ? _game.GlobeCamera.Camera : Camera.main;
            if (cam == null) return;

            DateTime now = _game.Clock.NowUtc;
            _turn.Update(now, Time.unscaledDeltaTime);
            PlaceDome(globe, cam);

            float pixelAngle = cam.fieldOfView * Mathf.Deg2Rad / Mathf.Max(1, Screen.height);
            if (Mathf.Abs(pixelAngle - _builtPixelAngle) > _builtPixelAngle * 0.03f)
            {
                _builtPixelAngle = pixelAngle;
                BuildStars(pixelAngle);
            }

            _bodies[0] = Ephemeris.Sun(now);
            _bodies[1] = Ephemeris.Moon(now);
            for (int i = 0; i < Ephemeris.Planets.Length; i++) _bodies[2 + i] = Ephemeris.Planet(Ephemeris.Planets[i], now);
            PlaceSun(_bodies[0]);
            PlaceMoon(_bodies[1], _bodies[0]);
            PlacePlanets(pixelAngle);
            ShowMilkyWay();

            Vector3 earthCentre = globe.EarthCentreWorld;
            Vector3 trueSun = globe.EcefDirectionToWorld(Astronomy.SunDirectionEarthFixed(now));
            Vector3 north = globe.EcefDirectionToWorld(Vector3d.UnitZ);
            _atmosphere.Update(cam, earthCentre, trueSun, north);
            PlaceGlare(cam, earthCentre);
        }

        // ------------------------------------------------------------------ hover names

        /// <summary>
        /// The name of the planet, Moon, Sun or bright star under the mouse (if it isn't hidden by the Earth),
        /// with its screen position.
        /// </summary>
        public bool TryHover(Camera cam, Vector2 mouse, out string text, out Vector3 screen)
        {
            text = null;
            screen = default;
            var globe = GlobeContext.Instance;
            if (_root == null || cam == null || _stars == null || globe == null || globe.Georeference == null) return false;

            Vector3 camPos = cam.transform.position;
            Vector3 toEarth = globe.EarthCentreWorld - camPos;
            float earthDistance = toEarth.magnitude;
            float earthAngle = EarthAngle(earthDistance);
            Vector3 earthDir = toEarth / Mathf.Max(1, earthDistance);
            float best = HoverRadiusPixels * HoverRadiusPixels;
            string bestText = null;
            Vector3 bestScreen = default;

            void Consider(Vector3 local, string name)
            {
                Vector3 world = _root.TransformPoint(local);
                Vector3 dir = (world - camPos).normalized;
                if (Mathf.Acos(Mathf.Clamp(Vector3.Dot(dir, earthDir), -1, 1)) < earthAngle) return; // behind the Earth
                Vector3 s = cam.WorldToScreenPoint(world);
                if (s.z <= 0) return;
                float d2 = (new Vector2(s.x, s.y) - mouse).sqrMagnitude;
                if (d2 >= best) return;
                best = d2;
                bestText = name;
                bestScreen = s;
            }

            foreach (var body in _bodies)
            {
                string name = body.Body == SkyBody.Moon
                    ? "Moon, " + Mathf.RoundToInt((float)body.IlluminatedFraction * 100) + "% lit"
                    : Ephemeris.NameOf(body.Body);
                Consider(Local(body.Direction), name);
            }
            foreach (int i in _namedStars) Consider(Local(_stars[i].Direction), _stars[i].Name);

            text = bestText;
            screen = bestScreen;
            return text != null;
        }

        /// <summary>Angular radius of the Earth seen from a distance from its centre.</summary>
        private static float EarthAngle(float distance) =>
            distance > Wgs84.EquatorialRadiusM ? Mathf.Asin((float)(Wgs84.EquatorialRadiusM / distance)) : Mathf.PI;

        // ------------------------------------------------------------------ placing things

        /// <summary>Centres the sky on the camera, just inside the far clip plane, turned to the sky's angle.</summary>
        private void PlaceDome(GlobeContext globe, Camera cam)
        {
            double theta = _turn.AngleRad;
            Vector3 wx = globe.EcefDirectionToWorld(Vector3d.UnitX.RotateZ(-theta));
            Vector3 wy = globe.EcefDirectionToWorld(Vector3d.UnitY.RotateZ(-theta));
            Vector3 wz = globe.EcefDirectionToWorld(Vector3d.UnitZ);
            // Local X, Y, Z are the sky's X, Z (north) and Y.
            Quaternion rotation = Quaternion.LookRotation(wy, wz);
            _mirrored = Vector3.Dot(Vector3.Cross(wz, wy), wx) < 0;
            float radius = cam.farClipPlane * 0.92f;
            _root.SetPositionAndRotation(cam.transform.position, rotation);
            _root.localScale = new Vector3(_mirrored ? -radius : radius, radius, radius);
        }

        private void PlaceSun(BodyPosition sun)
        {
            Vector3 dir = Local(sun.Direction);
            float side = 2 * Mathf.Tan((float)(SunQuadHalfDegrees * Angles.Deg2Rad));
            _sun.localPosition = dir;
            _sun.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            _sun.localScale = new Vector3(side, side, 1);
        }

        private void PlaceMoon(BodyPosition moon, BodyPosition sun)
        {
            Vector3 dir = Local(moon.Direction);
            Quaternion facing = Quaternion.LookRotation(dir, Vector3.up);
            float side = (float)(moon.AngularDiameterRad / MoonDiscFraction);
            _moon.localPosition = dir;
            _moon.localRotation = facing;
            _moon.localScale = new Vector3(side, side, 1);

            float glowSide = side * 7;
            _moonHalo.localPosition = dir;
            _moonHalo.localRotation = facing;
            _moonHalo.localScale = new Vector3(glowSide, glowSide, 1);
            _moonHaloMaterial.color = MaterialTint(new Color(0.85f, 0.9f, 1f, 0.12f * (float)moon.IlluminatedFraction));

            // Light the picture from the Sun as seen from the Moon, in the picture's own frame.
            Vector3 toSun = Local((sun.PositionKm - moon.PositionKm).Normalized);
            var light = new Vector3(
                Vector3.Dot(toSun, facing * Vector3.right),
                Vector3.Dot(toSun, facing * Vector3.up),
                Vector3.Dot(toSun, -dir));
            if (_moonAlbedo == null || _moonAlbedoMirrored != _mirrored)
            {
                _moonAlbedo = SkyTextures.MoonAlbedoMap(MoonTextureSize, _mirrored, MoonDiscFraction);
                _moonAlbedoMirrored = _mirrored;
                _moonLight = Vector3.zero;
            }
            if (_moonLight == Vector3.zero || Vector3.Angle(light, _moonLight) > 0.5f)
            {
                _moonLight = light;
                _moonTexture.SetPixelData(AlphaForBlending(
                    SkyTextures.Moon(MoonTextureSize, light.x, light.y, light.z, _moonAlbedo, MoonDiscFraction), coverageOnly: true), 0);
                _moonTexture.Apply(true, false);
            }
        }

        private readonly List<Vector3> _pv = new List<Vector3>(), _hv = new List<Vector3>();
        private readonly List<Vector2> _puv = new List<Vector2>(), _huv = new List<Vector2>();
        private readonly List<Color> _pc = new List<Color>(), _hc = new List<Color>();
        private readonly List<int> _pi = new List<int>(), _hi = new List<int>();

        private void PlacePlanets(float pixelAngle)
        {
            _pv.Clear(); _puv.Clear(); _pc.Clear(); _pi.Clear();
            _hv.Clear(); _huv.Clear(); _hc.Clear(); _hi.Clear();
            for (int i = 2; i < _bodies.Length; i++)
            {
                var body = _bodies[i];
                Vector3 dir = Local(body.Direction);
                Color color = BodyColors[body.Body];
                float size = (float)(StarLook.DotPixels(body.Magnitude) + 0.8) * pixelAngle;
                AddQuad(_pv, _puv, _pc, _pi, dir, size * 0.5f, Tint(WithAlpha(color, (float)StarLook.DotAlpha(body.Magnitude))));
                var halo = StarLook.Halo(body.Magnitude, from: 1.0);
                if (halo.Alpha > 0)
                {
                    AddQuad(_hv, _huv, _hc, _hi, dir, (float)halo.Pixels * 1.2f * pixelAngle * 0.5f,
                        Tint(WithAlpha(color, (float)halo.Alpha + 0.05f)));
                }
            }
            Fill(_planetCores, _pv, _puv, _pc, _pi);
            Fill(_planetHalos, _hv, _huv, _hc, _hi);
        }

        private void ShowMilkyWay()
        {
            if (_milkyWayJob != null && _milkyWayJob.IsCompleted)
            {
                var job = _milkyWayJob;
                _milkyWayJob = null;
                if (job.Status == TaskStatus.RanToCompletion)
                {
                    var texture = MakeTexture(job.Result, MilkyWayWidth, MilkyWayHeight, true, "Milky Way");
                    texture.wrapModeU = TextureWrapMode.Repeat;
                    texture.wrapModeV = TextureWrapMode.Clamp;
                    texture.anisoLevel = 4;
                    _milkyWayMaterial.mainTexture = texture;
                    _milkyWay.enabled = true;
                }
                else
                {
                    Debug.LogWarning("Space Company: could not draw the Milky Way: " + job.Exception?.GetBaseException().Message);
                }
            }
            if (_milkyWay.enabled && _milkyWayFade < 1)
            {
                _milkyWayFade = Mathf.Min(1, _milkyWayFade + Time.unscaledDeltaTime / 2.5f);
                _milkyWayMaterial.color = new Color(1, 1, 1, _milkyWayFade);
            }
        }

        /// <summary>Sun glare spilling over the Earth's edge as the Sun comes out from behind it.</summary>
        private void PlaceGlare(Camera cam, Vector3 earthCentre)
        {
            Vector3 camPos = cam.transform.position;
            Vector3 sunDir = (_sun.position - camPos).normalized;
            Vector3 toEarth = earthCentre - camPos;
            float d = toEarth.magnitude;
            float earthAngle = EarthAngle(d);
            float separation = Mathf.Acos(Mathf.Clamp(Vector3.Dot(sunDir, toEarth / Mathf.Max(1, d)), -1, 1));
            const float sunRadius = 0.2666f * Mathf.Deg2Rad;
            float visible = Mathf.Clamp01((separation - (earthAngle - sunRadius)) / (2 * sunRadius));
            bool show = visible > 0.001f && Vector3.Dot(sunDir, cam.transform.forward) > 0;
            _glare.gameObject.SetActive(show);
            if (!show) return;

            float distance = Mathf.Max(cam.nearClipPlane * 2, (d - (float)Wgs84.EquatorialRadiusM) * 0.5f);
            float side = 2 * distance * Mathf.Tan((float)(GlareHalfDegrees * Angles.Deg2Rad));
            _glare.SetPositionAndRotation(camPos + sunDir * distance, Quaternion.LookRotation(sunDir, cam.transform.up));
            _glare.localScale = new Vector3(side, side, 1);
            _glareMaterial.color = MaterialTint(new Color(1f, 0.95f, 0.85f, 0.55f * visible));
        }

        // ------------------------------------------------------------------ building

        private List<Star> LoadStars()
        {
            var stars = new List<Star>();
            var asset = Resources.Load<TextAsset>("SpaceCompanyData/stars");
            if (asset == null)
            {
                Debug.LogError("Space Company: missing Resources/SpaceCompanyData/stars.bytes");
            }
            else
            {
                try
                {
                    stars.AddRange(StarCatalog.Load(asset.bytes));
                }
                catch (Exception e)
                {
                    Debug.LogError("Space Company: could not read stars.bytes: " + e.Message);
                }
                Resources.UnloadAsset(asset);
            }
            stars.AddRange(StarCatalog.FaintField(FaintStarCount, seed: 5));
            return stars;
        }

        private void BuildStars(float pixelAngle)
        {
            var v = new List<Vector3>(_stars.Count * 4);
            var uv = new List<Vector2>(_stars.Count * 4);
            var c = new List<Color>(_stars.Count * 4);
            var idx = new List<int>(_stars.Count * 6);
            var hv = new List<Vector3>();
            var huv = new List<Vector2>();
            var hc = new List<Color>();
            var hidx = new List<int>();
            foreach (var star in _stars)
            {
                Vector3 dir = Local(star.Direction);
                var tint = StarCatalog.ColorOf(star.TemperatureK);
                var color = new Color(tint.R, tint.G, tint.B, (float)StarLook.DotAlpha(star.Magnitude));
                AddQuad(v, uv, c, idx, dir, (float)StarLook.DotPixels(star.Magnitude) * pixelAngle * 0.5f, Tint(color));
                var halo = StarLook.Halo(star.Magnitude);
                if (halo.Alpha > 0)
                {
                    AddQuad(hv, huv, hc, hidx, dir, (float)halo.Pixels * pixelAngle * 0.5f, Tint(WithAlpha(color, (float)halo.Alpha)));
                }
            }
            Fill(_starCores, v, uv, c, idx);
            Fill(_starHalos, hv, huv, hc, hidx);
        }

        /// <summary>A square on the unit sphere around a direction, facing the centre.</summary>
        private static void AddQuad(List<Vector3> v, List<Vector2> uv, List<Color> c, List<int> idx, Vector3 dir, float half, Color color)
        {
            Vector3 t1 = Mathf.Abs(dir.y) > 0.999f ? Vector3.right : Vector3.Cross(dir, Vector3.up).normalized;
            Vector3 t2 = Vector3.Cross(t1, dir);
            int start = v.Count;
            v.Add(dir + (-t1 - t2) * half);
            v.Add(dir + (t1 - t2) * half);
            v.Add(dir + (t1 + t2) * half);
            v.Add(dir + (-t1 + t2) * half);
            uv.Add(new Vector2(0, 0));
            uv.Add(new Vector2(1, 0));
            uv.Add(new Vector2(1, 1));
            uv.Add(new Vector2(0, 1));
            for (int k = 0; k < 4; k++) c.Add(color);
            idx.Add(start);
            idx.Add(start + 1);
            idx.Add(start + 2);
            idx.Add(start);
            idx.Add(start + 2);
            idx.Add(start + 3);
        }

        private static void Fill(Mesh mesh, List<Vector3> v, List<Vector2> uv, List<Color> c, List<int> idx)
        {
            mesh.Clear();
            mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetColors(c);
            mesh.SetTriangles(idx, 0);
            // The whole sky surrounds the camera; never let it be culled.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
        }

        /// <summary>A sphere of radius 1 whose texture coordinates are right ascension (u) and declination (v).</summary>
        private static Mesh SphereMesh(int lonSegments, int latSegments)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var idx = new List<int>();
            for (int j = 0; j <= latSegments; j++)
            {
                double dec = -System.Math.PI / 2 + System.Math.PI * j / latSegments;
                for (int i = 0; i <= lonSegments; i++)
                {
                    double ra = 2 * System.Math.PI * i / lonSegments;
                    v.Add(Local(SkyMath.FromRaDec(ra, dec)));
                    uv.Add(new Vector2((float)i / lonSegments, (float)j / latSegments));
                }
            }
            int row = lonSegments + 1;
            for (int j = 0; j < latSegments; j++)
            {
                for (int i = 0; i < lonSegments; i++)
                {
                    int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                    idx.Add(a); idx.Add(c); idx.Add(b);
                    idx.Add(b); idx.Add(c); idx.Add(d);
                }
            }
            var mesh = NewMesh("Sky sphere");
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(idx, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            return mesh;
        }

        internal static Mesh Quad()
        {
            if (_quad != null) return _quad;
            _quad = NewMesh("Sky quad");
            _quad.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) });
            _quad.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            _quad.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0);
            _quad.RecalculateBounds();
            return _quad;
        }

        private static Mesh NewMesh(string name) => new Mesh { name = name };

        internal static MeshRenderer MakeRenderer(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        internal static Material SkyMaterial(Texture texture, int queue)
        {
            var material = MaterialFactory.Unlit(Color.white);
            material.mainTexture = texture;
            material.renderQueue = queue;
            return material;
        }

        private static Texture2D MakeTexture(byte[] rgba, int width, int height, bool mipmaps, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mipmaps, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear,
            };
            texture.SetPixelData(rgba, 0);
            texture.Apply(mipmaps, true);
            return texture;
        }

        /// <summary>Sky directions (inertial X, Y, Z) in the dome's local axes (X, Z, Y).</summary>
        private static Vector3 Local(Vector3d v) => new Vector3((float)v.X, (float)v.Z, (float)v.Y);

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>
        /// The pictures and colours are made to look right when blended in display (gamma) space. In a linear-space
        /// project blending happens on linear values, which would make every glow look far wider and brighter, so
        /// convert colours and opacities to match.
        /// </summary>
        private Color Tint(Color c) => _linear ? new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g),
            Mathf.GammaToLinearSpace(c.b), Mathf.Pow(c.a, 2.2f)) : c;

        /// <summary>For material colours: Unity converts their colour to linear itself, but not their opacity.</summary>
        private Color MaterialTint(Color c) => _linear ? new Color(c.r, c.g, c.b, Mathf.Pow(c.a, 2.2f)) : c;

        private byte[] AlphaForBlending(byte[] rgba, bool coverageOnly = false)
        {
            // Edge coverage (the Moon's outline) is already right in either space.
            if (!_linear || coverageOnly) return rgba;
            for (int i = 3; i < rgba.Length; i += 4) rgba[i] = AlphaTable[rgba[i]];
            return rgba;
        }

        private static readonly byte[] AlphaTable = BuildAlphaTable();

        private static byte[] BuildAlphaTable()
        {
            var table = new byte[256];
            for (int i = 0; i < 256; i++) table[i] = (byte)Mathf.RoundToInt(255 * Mathf.Pow(i / 255f, 2.2f));
            return table;
        }
    }
}
