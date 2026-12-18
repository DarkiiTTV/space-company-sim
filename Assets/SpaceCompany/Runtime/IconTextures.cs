using System.Collections.Generic;
using SpaceCompany.Core.Graphics;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>The interface icons as textures, drawn once and shared. They're white; the style sheet tints them.</summary>
    public static class IconTextures
    {
        private const int Size = 64;
        private static readonly Dictionary<UiIcon, Texture2D> Cache = new Dictionary<UiIcon, Texture2D>();

        public static Texture2D Get(UiIcon icon)
        {
            if (Cache.TryGetValue(icon, out var texture) && texture != null) return texture;
            // Mipmaps keep the small sizes smooth when the screen is scaled down.
            texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = "Icon " + icon,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixelData(IconRaster.RenderRgba(icon, Size), 0);
            texture.Apply(true, true);
            Cache[icon] = texture;
            return texture;
        }
    }
}
