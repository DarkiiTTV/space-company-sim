using SpaceCompany.Core.Business;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>Turns a logo design into a texture for the interface and the globe.</summary>
    public static class LogoTextures
    {
        /// <summary>Renders into <paramref name="reuse"/> if it has the right size, otherwise into a new texture.</summary>
        public static Texture2D Render(LogoDesign design, int size, Texture2D reuse = null)
        {
            var texture = reuse;
            if (texture == null || texture.width != size || texture.height != size)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Company logo",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
            }
            texture.LoadRawTextureData(LogoRaster.RenderRgba(design, size));
            texture.Apply(false);
            return texture;
        }

        public static Color ToColor(Rgb rgb) => new Color32(rgb.R, rgb.G, rgb.B, 255);
    }
}
