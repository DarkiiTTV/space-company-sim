using NUnit.Framework;
using SpaceCompany.Core.Graphics;

namespace SpaceCompany.Tests
{
    public class IconRasterTests
    {
        [Test]
        public void EveryIconDrawsSomethingAndLeavesTheCornersClear()
        {
            const int size = 32;
            foreach (var icon in IconRaster.All)
            {
                var rgba = IconRaster.RenderRgba(icon, size);
                Assert.AreEqual(size * size * 4, rgba.Length);
                int solid = 0;
                for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] > 200) solid++;
                Assert.That(solid, Is.GreaterThan(size * size / 12), $"{icon} is too faint");
                Assert.That(solid, Is.LessThan(size * size * 3 / 4), $"{icon} fills the whole square");
                foreach (int corner in new[] { 0, size - 1, size * (size - 1), size * size - 1 })
                {
                    Assert.AreEqual(0, rgba[corner * 4 + 3], $"{icon} touches a corner");
                }
            }
        }

        [Test]
        public void SlowerIsFasterMirrored()
        {
            for (double x = -0.9; x <= 0.9; x += 0.3)
            for (double y = -0.9; y <= 0.9; y += 0.3)
            {
                Assert.AreEqual(IconRaster.Distance(UiIcon.Faster, x, y), IconRaster.Distance(UiIcon.Slower, -x, y), 1e-12);
            }
        }
    }
}
