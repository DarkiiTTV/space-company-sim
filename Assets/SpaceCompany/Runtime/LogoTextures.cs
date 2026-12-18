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

        /// <summary>The full logo (badge and name) at the given height; the width follows the name.</summary>
        public static Texture2D RenderLockup(LogoDesign design, int height, Texture2D reuse = null)
        {
            var image = LogoLockup.Render(design, height);
            var texture = reuse;
            if (texture == null || texture.width != image.Width || texture.height != image.Height)
            {
                if (texture != null) Object.Destroy(texture);
                texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false)
                {
                    name = "Company logo with name",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
            }
            texture.LoadRawTextureData(image.Rgba);
            texture.Apply(false);
            return texture;
        }

        /// <summary>True when the name colour is too dark to read on the dark interface without a light plate.</summary>
        public static bool NeedsLightPlate(LogoDesign design) => design.ShowsName && design.NameColor.Luminance < 0.4;

        public static Color ToColor(Rgb rgb) => new Color32(rgb.R, rgb.G, rgb.B, 255);
    }
}
