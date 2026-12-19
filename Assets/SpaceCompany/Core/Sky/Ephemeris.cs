using System;
using System.Collections.Generic;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Time;

namespace SpaceCompany.Core.Sky
{
    using Math = System.Math;

    /// <summary>The Sun, the Moon and the planets you can see without a telescope.</summary>
    public enum SkyBody
    {
        Sun,
        Moon,
        Mercury,
        Venus,
        Mars,
        Jupiter,
        Saturn,
    }

    /// <summary>Where a body is seen from Earth's centre at one instant.</summary>
    public readonly struct BodyPosition
    {
        public BodyPosition(SkyBody body, Vector3d direction, double distanceKm, double magnitude, double angularDiameterRad,
            double illuminatedFraction)
        {
            Body = body;
            Direction = direction;
            DistanceKm = distanceKm;
            Magnitude = magnitude;
            AngularDiameterRad = angularDiameterRad;
            IlluminatedFraction = illuminatedFraction;
        }

        public SkyBody Body { get; }
        /// <summary>Unit vector from Earth's centre, in the equatorial (inertial) frame.</summary>
        public Vector3d Direction { get; }
        public double DistanceKm { get; }
        /// <summary>Apparent visual magnitude (smaller is brighter).</summary>
        public double Magnitude { get; }
        public double AngularDiameterRad { get; }
        /// <summary>Share of the disc that is lit, 0 to 1 (the Moon's phase).</summary>
        public double IlluminatedFraction { get; }
        public Vector3d PositionKm => Direction * DistanceKm;
    }

    /// <summary>
    /// Low-precision positions good to a fraction of a degree between 1800 and 2050: planets from JPL's
    /// approximate Keplerian elements (E. M. Standish), the Moon from the Astronomical Almanac's
    /// low-precision formulae. Plenty for drawing the sky; not for navigation.
    /// </summary>
    public static class Ephemeris
    {
        public const double AuKm = 149_597_870.7;
        private const double SunRadiusKm = 696_000;
        private const double MoonRadiusKm = 1_737.4;
        private const double EarthRadiusKm = 6_378.14;

        public static readonly SkyBody[] Planets = { SkyBody.Mercury, SkyBody.Venus, SkyBody.Mars, SkyBody.Jupiter, SkyBody.Saturn };

        public static string NameOf(SkyBody body) => body.ToString();

        // a (au), e, I, L, longitude of perihelion, longitude of node (degrees), each with its rate per Julian century.
        private static readonly double[][] Elements =
        {
            // Mercury
            new[] { 0.38709927, 0.20563593, 7.00497902, 252.25032350, 77.45779628, 48.33076593,
                0.00000037, 0.00001906, -0.00594749, 149472.67411175, 0.16047689, -0.12534081 },
            // Venus
            new[] { 0.72333566, 0.00677672, 3.39467605, 181.97909950, 131.60246718, 76.67984255,
                0.00000390, -0.00004107, -0.00078890, 58517.81538729, 0.00268329, -0.27769418 },
            // Earth-Moon barycentre
            new[] { 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0,
                0.00000562, -0.00004392, -0.01294668, 35999.37244981, 0.32327364, 0.0 },
            // Mars
            new[] { 1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891,
                0.00001847, 0.00007882, -0.00813131, 19140.30268499, 0.44441088, -0.29257343 },
            // Jupiter
            new[] { 5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909,
                -0.00011607, -0.00013253, -0.00183714, 3034.74612775, 0.21252668, 0.20469106 },
            // Saturn
            new[] { 9.53667594, 0.05386179, 2.48599187, 49.95424423, 92.59887831, 113.66242448,
                -0.00125060, -0.00050991, 0.00193609, 1222.49362201, -0.41897216, -0.28867794 },
        };

        private static readonly Dictionary<SkyBody, double> PlanetRadiusKm = new Dictionary<SkyBody, double>
        {
            [SkyBody.Mercury] = 2_440,
            [SkyBody.Venus] = 6_052,
            [SkyBody.Mars] = 3_396,
            [SkyBody.Jupiter] = 71_492,
            [SkyBody.Saturn] = 60_268,
        };

        /// <summary>Every body, Sun first.</summary>
        public static List<BodyPosition> All(DateTime utc)
        {
            var list = new List<BodyPosition> { Sun(utc), Moon(utc) };
            foreach (var p in Planets) list.Add(Planet(p, utc));
            return list;
        }

        public static BodyPosition Of(SkyBody body, DateTime utc) => body switch
        {
            SkyBody.Sun => Sun(utc),
            SkyBody.Moon => Moon(utc),
            _ => Planet(body, utc),
        };

        public static BodyPosition Sun(DateTime utc)
        {
            double n = Astronomy.DaysSinceJ2000(utc);
            double g = (357.528 + 0.9856003 * n) * Angles.Deg2Rad;
            double distanceKm = (1.00014 - 0.01671 * Math.Cos(g) - 0.00014 * Math.Cos(2 * g)) * AuKm;
            return new BodyPosition(SkyBody.Sun, Astronomy.SunDirectionInertial(utc), distanceKm, -26.74,
                2 * Math.Asin(SunRadiusKm / distanceKm), 1);
        }

        public static BodyPosition Moon(DateTime utc)
        {
            double t = Astronomy.DaysSinceJ2000(utc) / 36525.0;
            double lambda = 218.32 + 481267.881 * t
                            + 6.29 * SinD(135.0 + 477198.87 * t) - 1.27 * SinD(259.3 - 413335.36 * t)
                            + 0.66 * SinD(235.7 + 890534.22 * t) + 0.21 * SinD(269.9 + 954397.74 * t)
                            - 0.19 * SinD(357.5 + 35999.05 * t) - 0.11 * SinD(186.5 + 966404.03 * t);
            double beta = 5.13 * SinD(93.3 + 483202.02 * t) + 0.28 * SinD(228.2 + 960400.89 * t)
                          - 0.28 * SinD(318.3 + 6003.15 * t) - 0.17 * SinD(217.6 - 407332.21 * t);
            double parallax = 0.9508 + 0.0518 * CosD(135.0 + 477198.87 * t) + 0.0095 * CosD(259.3 - 413335.36 * t)
                              + 0.0078 * CosD(235.7 + 890534.22 * t) + 0.0028 * CosD(269.9 + 954397.74 * t);

            double distanceKm = EarthRadiusKm / Math.Sin(parallax * Angles.Deg2Rad);
            double l = lambda * Angles.Deg2Rad, b = beta * Angles.Deg2Rad;
            var ecliptic = new Vector3d(Math.Cos(b) * Math.Cos(l), Math.Cos(b) * Math.Sin(l), Math.Sin(b));
            double obliquity = (23.439 - 0.013 * t) * Angles.Deg2Rad;
            var direction = SkyMath.EclipticToEquatorial(ecliptic, obliquity).Normalized;

            var sun = Sun(utc);
            double phaseAngle = PhaseAngle(direction * distanceKm, sun.PositionKm);
            double alphaDeg = phaseAngle * Angles.Rad2Deg;
            double magnitude = -12.73 + 0.026 * alphaDeg + 4e-9 * Math.Pow(alphaDeg, 4);
            return new BodyPosition(SkyBody.Moon, direction, distanceKm, magnitude, 2 * Math.Asin(MoonRadiusKm / distanceKm),
                (1 + Math.Cos(phaseAngle)) / 2);
        }

        public static BodyPosition Planet(SkyBody planet, DateTime utc)
        {
            int index = planet switch
            {
                SkyBody.Mercury => 0,
                SkyBody.Venus => 1,
                SkyBody.Mars => 3,
                SkyBody.Jupiter => 4,
                SkyBody.Saturn => 5,
                _ => throw new ArgumentException($"{planet} is not a planet.", nameof(planet)),
            };
            double t = Astronomy.DaysSinceJ2000(utc) / 36525.0;
            var heliocentric = HeliocentricEcliptic(Elements[index], t);
            var earth = HeliocentricEcliptic(Elements[2], t);
            var geocentric = heliocentric - earth;
            double deltaAu = geocentric.Magnitude;
            double rAu = heliocentric.Magnitude;

            // Phase angle at the planet, between the Sun and Earth.
            double cosAlpha = Vector3d.Dot(heliocentric, geocentric) / (rAu * deltaAu);
            double alpha = Math.Acos(SkyMath.Clamp(cosAlpha, -1, 1)) * Angles.Rad2Deg;
            double distanceTerm = 5 * Math.Log10(rAu * deltaAu);
            double magnitude = planet switch
            {
                SkyBody.Mercury => -0.42 + distanceTerm + 0.0380 * alpha - 0.000273 * alpha * alpha + 0.000002 * alpha * alpha * alpha,
                SkyBody.Venus => -4.40 + distanceTerm + 0.0009 * alpha + 0.000239 * alpha * alpha - 0.00000065 * alpha * alpha * alpha,
                SkyBody.Mars => -1.52 + distanceTerm + 0.016 * alpha,
                SkyBody.Jupiter => -9.40 + distanceTerm + 0.005 * alpha,
                _ => -8.88 + distanceTerm,
            };

            double distanceKm = deltaAu * AuKm;
            var direction = SkyMath.EclipticToEquatorial(geocentric).Normalized;
            return new BodyPosition(planet, direction, distanceKm, magnitude, 2 * Math.Asin(PlanetRadiusKm[planet] / distanceKm),
                (1 + cosAlpha) / 2);
        }

        /// <summary>Angle at a body between the Sun and the observer (0 = full, π = new).</summary>
        public static double PhaseAngle(Vector3d bodyFromObserverKm, Vector3d sunFromObserverKm)
        {
            var toObserver = -bodyFromObserverKm;
            var toSun = sunFromObserverKm - bodyFromObserverKm;
            return SkyMath.Separation(toObserver, toSun);
        }

        private static Vector3d HeliocentricEcliptic(double[] el, double t)
        {
            double a = el[0] + el[6] * t;
            double e = el[1] + el[7] * t;
            double i = (el[2] + el[8] * t) * Angles.Deg2Rad;
            double meanLongitude = el[3] + el[9] * t;
            double perihelion = el[4] + el[10] * t;
            double node = (el[5] + el[11] * t) * Angles.Deg2Rad;
            double argPerihelion = perihelion * Angles.Deg2Rad - node;
            double meanAnomaly = Angles.WrapTwoPi((meanLongitude - perihelion) * Angles.Deg2Rad);

            // Kepler's equation by Newton's method.
            double ecc = meanAnomaly + e * Math.Sin(meanAnomaly);
            for (int k = 0; k < 8; k++)
            {
                double delta = (ecc - e * Math.Sin(ecc) - meanAnomaly) / (1 - e * Math.Cos(ecc));
                ecc -= delta;
                if (Math.Abs(delta) < 1e-12) break;
            }

            double xp = a * (Math.Cos(ecc) - e);
            double yp = a * Math.Sqrt(1 - e * e) * Math.Sin(ecc);
            double cw = Math.Cos(argPerihelion), sw = Math.Sin(argPerihelion);
            double cn = Math.Cos(node), sn = Math.Sin(node);
            double ci = Math.Cos(i), si = Math.Sin(i);
            return new Vector3d(
                (cw * cn - sw * sn * ci) * xp + (-sw * cn - cw * sn * ci) * yp,
                (cw * sn + sw * cn * ci) * xp + (-sw * sn + cw * cn * ci) * yp,
                sw * si * xp + cw * si * yp);
        }

        private static double SinD(double deg) => Math.Sin(deg * Angles.Deg2Rad);
        private static double CosD(double deg) => Math.Cos(deg * Angles.Deg2Rad);
    }
}
