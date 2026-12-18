using System;
using System.IO;
using CesiumForUnity;
using SpaceCompany.Core.Geo;
using SpaceCompany.Runtime;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SpaceCompany.EditorTools
{
    /// <summary>
    /// One-click setup for the globe prototype: installs the Universal Render Pipeline,
    /// configures it, and builds the Globe scene with Cesium World Terrain.
    /// Runs automatically the first time the project is opened; also under the Space Company menu.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/SpaceCompany/Scenes/Globe.unity";
        private const string MaterialsFolder = "Assets/SpaceCompany/Materials";
        private const string UrpPackage = "com.unity.render-pipelines.universal";
        private const string PendingKey = "SpaceCompany.SetupPending";
        private const string UrpAttemptedKey = "SpaceCompany.UrpInstallAttempted";

        /// <summary>Cesium ion asset IDs: Cesium World Terrain and Bing Maps Aerial imagery.</summary>
        private const long WorldTerrainAssetId = 1;
        private const long AerialImageryAssetId = 2;

        /// <summary>Set by the URP-only assembly once the URP package is installed.</summary>
        public static Action ConfigureRenderPipeline;

        private static AddRequest _addRequest;

        private static string DeclinedKey => "SpaceCompany.SetupDeclined." + Application.dataPath.GetHashCode();

        static ProjectSetup()
        {
            EditorApplication.delayCall += OnEditorReady;
        }

        private static void OnEditorReady()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;

            if (SessionState.GetBool(PendingKey, false))
            {
                Run();
                return;
            }

            if (!File.Exists(ScenePath) && !EditorPrefs.GetBool(DeclinedKey, false))
            {
                bool build = EditorUtility.DisplayDialog(
                    "Space Company setup",
                    "Set up the globe prototype now?\n\nThis installs the Universal Render Pipeline (if needed) and builds the Globe scene. " +
                    "You can run it later from the Space Company menu.",
                    "Set up", "Later");
                if (build) Run(); else EditorPrefs.SetBool(DeclinedKey, true);
            }
        }

        [MenuItem("Space Company/Set Up Globe Scene", priority = 0)]
        public static void Run()
        {
            SessionState.SetBool(PendingKey, true);

            if (!IsUrpInstalled() && !SessionState.GetBool(UrpAttemptedKey, false))
            {
                SessionState.SetBool(UrpAttemptedKey, true);
                Debug.Log("[Space Company] Installing the Universal Render Pipeline. Setup continues after Unity recompiles.");
                _addRequest = Client.Add(UrpPackage);
                EditorApplication.update += WaitForPackage;
                return;
            }

            SessionState.SetBool(PendingKey, false);

            if (ConfigureRenderPipeline != null)
            {
                ConfigureRenderPipeline();
            }
            else if (GraphicsSettings.defaultRenderPipeline == null)
            {
                Debug.LogWarning("[Space Company] URP is not available; the scene will use the built-in render pipeline.");
            }

            BuildGlobeScene();
            PromptForCesiumToken();
        }

        private static void WaitForPackage()
        {
            if (_addRequest == null || !_addRequest.IsCompleted) return;
            EditorApplication.update -= WaitForPackage;

            if (_addRequest.Status == StatusCode.Failure)
            {
                Debug.LogError("[Space Company] Could not install URP: " + _addRequest.Error?.message +
                               ". Continuing with the built-in render pipeline.");
                Run();
            }
            // On success Unity recompiles and reloads; OnEditorReady picks the setup up again.
            _addRequest = null;
        }

        private static bool IsUrpInstalled() =>
            Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime") != null;

        [MenuItem("Space Company/Open Globe Scene", priority = 1)]
        public static void OpenGlobeScene()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else Run();
        }

        [MenuItem("Space Company/Rebuild Globe Scene", priority = 20)]
        public static void RebuildGlobeScene()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild Globe scene",
                    "This replaces Assets/SpaceCompany/Scenes/Globe.unity with a fresh copy. Continue?", "Rebuild", "Cancel"))
            {
                return;
            }
            BuildGlobeScene();
        }

        public static void BuildGlobeScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Georeference with a true origin: Earth's centre sits at the scene origin.
            var georeferenceObject = new GameObject("CesiumGeoreference");
            var georeference = georeferenceObject.AddComponent<CesiumGeoreference>();
            georeference.originPlacement = CesiumGeoreferenceOriginPlacement.TrueOrigin;

            var terrainObject = new GameObject("Cesium World Terrain");
            terrainObject.transform.SetParent(georeferenceObject.transform, false);
            var tileset = terrainObject.AddComponent<Cesium3DTileset>();
            tileset.ionAssetID = WorldTerrainAssetId;
            tileset.createPhysicsMeshes = false;
            var imagery = terrainObject.AddComponent<CesiumIonRasterOverlay>();
            imagery.ionAssetID = AerialImageryAssetId;

            CreatePlaceholderEarth(georeferenceObject.transform);

            // Sun
            var sunObject = new GameObject("Sun");
            var light = sunObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.shadows = LightShadows.None;
            var sun = sunObject.AddComponent<SunLight>();
            RenderSettings.sun = light;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.07f, 0.1f);

            // Camera, starting over the Atlantic from 20,000 km
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.005f, 0.006f, 0.012f);
            camera.fieldOfView = 45;
            camera.nearClipPlane = 1_000;
            camera.farClipPlane = 100_000_000;
            cameraObject.AddComponent<AudioListener>();
            var controller = cameraObject.AddComponent<GlobeCameraController>();
            var start = Wgs84.ToEcef(new GeodeticPosition(20, -40, 20_000_000));
            var startLocal = georeference.TransformEarthCenteredEarthFixedPositionToUnity(
                new Unity.Mathematics.double3(start.X, start.Y, start.Z));
            cameraObject.transform.position = new Vector3((float)startLocal.x, (float)startLocal.y, (float)startLocal.z);
            cameraObject.transform.LookAt(georeferenceObject.transform.position);

            // Game root
            var root = new GameObject("Space Company");
            var context = root.AddComponent<GlobeContext>();
            context.SetGeoreference(georeference);
            var game = root.AddComponent<SpaceCompanyGame>();
            game.Configure(controller, sun);
            root.AddComponent<PrototypeHud>();

            EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Selection.activeGameObject = root;
            Debug.Log("[Space Company] Globe scene saved to " + ScenePath + ". Press Play to try it.");
        }

        private static void CreatePlaceholderEarth(Transform parent)
        {
            // A plain sphere just inside the ellipsoid, visible only where terrain tiles haven't loaded yet.
            var earth = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            earth.name = "Earth placeholder";
            UnityEngine.Object.DestroyImmediate(earth.GetComponent<Collider>());
            earth.transform.SetParent(parent, false);
            float diameter = (float)(2 * (Wgs84.PolarRadiusM - 25_000));
            earth.transform.localScale = new Vector3(diameter, diameter, diameter);

            EnsureFolder(MaterialsFolder);
            string materialPath = MaterialsFolder + "/EarthPlaceholder.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = MaterialFactory.Lit(new Color(0.05f, 0.12f, 0.25f));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            earth.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void PromptForCesiumToken()
        {
            var server = CesiumIonServer.defaultServer;
            if (server != null && !string.IsNullOrEmpty(server.defaultIonAccessToken)) return;

            bool open = EditorUtility.DisplayDialog(
                "Connect to Cesium ion",
                "The globe's terrain and satellite imagery stream from Cesium ion, which needs a free account.\n\n" +
                "In the Cesium panel: click \"Connect to Cesium ion\", sign in, then click \"Token\" and " +
                "\"Create New Project Default Token\".",
                "Open Cesium panel", "Later");
            if (open) CesiumEditorWindow.ShowWindow();
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
