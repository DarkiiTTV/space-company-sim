using NUnit.Framework;
using SpaceCompany.Core.Geo;

namespace SpaceCompany.Tests
{
    public class Wgs84Tests
    {
        [Test]
        public void EquatorPrimeMeridianIsOnXAxis()
        {
            var ecef = Wgs84.ToEcef(new GeodeticPosition(0, 0, 0));
            Assert.That(ecef.X, Is.EqualTo(Wgs84.EquatorialRadiusM).Within(1e-6));
            Assert.That(ecef.Y, Is.EqualTo(0).Within(1e-6));
            Assert.That(ecef.Z, Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void NorthPoleIsAtPolarRadius()
        {
            var ecef = Wgs84.ToEcef(new GeodeticPosition(90, 0, 0));
            Assert.That(ecef.Z, Is.EqualTo(Wgs84.PolarRadiusM).Within(1e-6));
            Assert.That(Wgs84.PolarRadiusM, Is.EqualTo(6356752.314).Within(0.001));
        }

        [TestCase(28.49, -80.58, 0)]
        [TestCase(-39.26, 177.86, 120)]
        [TestCase(69.29, 16.02, 400_000)]
        [TestCase(-89.9, -179.9, 35_786_000)]
        public void EcefRoundTripIsSubMillimetre(double lat, double lon, double h)
        {
            var back = Wgs84.FromEcef(Wgs84.ToEcef(new GeodeticPosition(lat, lon, h)));
            Assert.That(back.LatitudeDeg, Is.EqualTo(lat).Within(1e-9));
            Assert.That(back.LongitudeDeg, Is.EqualTo(lon).Within(1e-9));
            Assert.That(back.HeightM, Is.EqualTo(h).Within(1e-3));
        }

        [Test]
        public void EquatorRotationSpeedIsAbout465()
        {
            Assert.That(Wgs84.SurfaceRotationSpeed(0), Is.EqualTo(465.1).Within(0.1));
            Assert.That(Wgs84.SurfaceRotationSpeed(28.5), Is.EqualTo(409).Within(1.5));
        }

        [Test]
        public void LocalAxesAreOrthonormal()
        {
            var up = Wgs84.Up(45, 30);
            var north = Wgs84.North(45, 30);
            var east = Wgs84.East(30);
            Assert.That(SpaceCompany.Core.Math.Vector3d.Dot(up, north), Is.EqualTo(0).Within(1e-12));
            Assert.That(SpaceCompany.Core.Math.Vector3d.Dot(up, east), Is.EqualTo(0).Within(1e-12));
            Assert.That(SpaceCompany.Core.Math.Vector3d.Dot(north, east), Is.EqualTo(0).Within(1e-12));
            // east × north = up (right-handed local frame)
            var cross = SpaceCompany.Core.Math.Vector3d.Cross(east, north);
            Assert.That((cross - up).Magnitude, Is.LessThan(1e-12));
        }
    }
}
