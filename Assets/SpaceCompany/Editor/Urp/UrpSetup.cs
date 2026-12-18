#if SC_HAS_URP
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCompany.EditorTools
{
    /// <summary>
    /// Creates and assigns a Universal Render Pipeline asset. Only compiled once the URP package is installed;
    /// registers itself with <see cref="ProjectSetup"/>.
    /// </summary>
    [InitializeOnLoad]
    internal static class UrpSetup
    {
        private const string Folder = "Assets/SpaceCompany/Settings";
        private const string RendererPath = Folder + "/GlobeRenderer.asset";
        private const string PipelinePath = Folder + "/GlobeURP.asset";

        static UrpSetup()
        {
            ProjectSetup.ConfigureRenderPipeline = Configure;
        }

        private static void Configure()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset)
            {
                return;
            }

            ProjectSetup.EnsureFolder(Folder);

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            AssetDatabase.SaveAssets();
            Debug.Log("[Space Company] Universal Render Pipeline configured: " + PipelinePath);
        }
    }
}
#endif
