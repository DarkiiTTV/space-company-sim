using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>Creates simple materials that render in both URP and the built-in pipeline.</summary>
    public static class MaterialFactory
    {
        private static Shader _unlit;

        /// <summary>An unlit, vertex-coloured material (used for markers and orbit lines).</summary>
        public static Material Unlit(Color color)
        {
            if (_unlit == null) _unlit = Shader.Find("Sprites/Default");
            var material = new Material(_unlit) { color = color };
            return material;
        }

        /// <summary>A lit material for solid objects such as the placeholder Earth.</summary>
        public static Material Lit(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.2f);
            return material;
        }
    }
}
