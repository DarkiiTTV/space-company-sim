using System;
using SpaceCompany.Core.Math;

namespace SpaceCompany.Core.Orbits
{
    /// <summary>
    /// A two-body (Keplerian) orbit around Earth, described by classical orbital elements
    /// in the Earth-centred inertial frame. Supports elliptical orbits (0 ≤ e &lt; 1).
    /// </summary>
    public sealed class KeplerOrbit
    {
        public KeplerOrbit(
            double semiMajorAxisM,
            double eccentricity,
            double inclinationDeg,
            double raanDeg,
            double argumentOfPeriapsisDeg,
            double meanAnomalyAtEpochDeg,
            DateTime epochUtc)
        {
            if (semiMajorAxisM <= 0) throw new ArgumentOutOfRangeException(nameof(semiMajorAxisM));
            if (eccentricity < 0 || eccentricity >= 1) throw new ArgumentOutOfRangeException(nameof(eccentricity), "Only elliptical orbits are supported.");

            SemiMajorAxisM = semiMajorAxisM;
            Eccentricity = eccentricity;
            InclinationDeg = inclinationDeg;
            RaanDeg = raanDeg;
            ArgumentOfPeriapsisDeg = argumentOfPeriapsisDeg;
            MeanAnomalyAtEpochDeg = meanAnomalyAtEpochDeg;
            EpochUtc = DateTime.SpecifyKind(epochUtc, DateTimeKind.Utc);
        }

        public double SemiMajorAxisM { get; }
        public double Eccentricity { get; }
        public double InclinationDeg { get; }
        public double RaanDeg { get; }
        public double ArgumentOfPeriapsisDeg { get; }
        public double MeanAnomalyAtEpochDeg { get; }
        public DateTime EpochUtc { get; }

        public double PeriodSeconds => Angles.TwoPi / MeanMotionRadPerS;
        public double MeanMotionRadPerS => System.Math.Sqrt(Earth.Mu / (SemiMajorAxisM * SemiMajorAxisM * SemiMajorAxisM));
        public double PeriapsisAltitudeM => SemiMajorAxisM * (1 - Eccentricity) - Earth.RadiusM;
        public double ApoapsisAltitudeM => SemiMajorAxisM * (1 + Eccentricity) - Earth.RadiusM;

        /// <summary>A circular orbit at an altitude above the equatorial radius.</summary>
        public static KeplerOrbit Circular(double altitudeM, double inclinationDeg, double raanDeg, DateTime epochUtc, double meanAnomalyDeg = 0) =>
            new KeplerOrbit(Earth.RadiusM + altitudeM, 0, inclinationDeg, raanDeg, 0, meanAnomalyDeg, epochUtc);

        /// <summary>An elliptical orbit defined by its periapsis and apoapsis altitudes.</summary>
        public static KeplerOrbit FromApsides(double periapsisAltitudeM, double apoapsisAltitudeM, double inclinationDeg,
            double raanDeg, double argumentOfPeriapsisDeg, DateTime epochUtc, double meanAnomalyDeg = 0)
        {
            double rp = Earth.RadiusM + System.Math.Min(periapsisAltitudeM, apoapsisAltitudeM);
            double ra = Earth.RadiusM + System.Math.Max(periapsisAltitudeM, apoapsisAltitudeM);
            double a = (rp + ra) / 2;
            double e = (ra - rp) / (ra + rp);
            return new KeplerOrbit(a, e, inclinationDeg, raanDeg, argumentOfPeriapsisDeg, meanAnomalyDeg, epochUtc);
        }

        /// <summary>Mean anomaly in radians at a given time, wrapped into [0, 2π).</summary>
        public double MeanAnomalyAt(DateTime utc)
        {
            double dt = (DateTime.SpecifyKind(utc, DateTimeKind.Utc) - EpochUtc).TotalSeconds;
            return Angles.WrapTwoPi(MeanAnomalyAtEpochDeg * Angles.Deg2Rad + MeanMotionRadPerS * dt);
        }

        /// <summary>Solves Kepler's equation M = E − e·sin(E) for the eccentric anomaly E (radians).</summary>
        public static double SolveEccentricAnomaly(double meanAnomalyRad, double eccentricity)
        {
            double m = Angles.WrapTwoPi(meanAnomalyRad);
            double e = eccentricity;
            double ecc = e < 0.8 ? m : System.Math.PI;
            for (int i = 0; i < 50; i++)
            {
                double f = ecc - e * System.Math.Sin(ecc) - m;
                double fPrime = 1 - e * System.Math.Cos(ecc);
                double step = f / fPrime;
                ecc -= step;
                if (System.Math.Abs(step) < 1e-14) break;
            }
            return ecc;
        }

        /// <summary>Inertial position (m) and velocity (m/s) at a given time.</summary>
        public void StateAt(DateTime utc, out Vector3d position, out Vector3d velocity)
        {
            double e = Eccentricity;
            double a = SemiMajorAxisM;
            double ecc = SolveEccentricAnomaly(MeanAnomalyAt(utc), e);
            double cosE = System.Math.Cos(ecc);
            double sinE = System.Math.Sin(ecc);
            double sqrt1me2 = System.Math.Sqrt(1 - e * e);

            // Position and velocity in the perifocal frame (x towards periapsis).
            double r = a * (1 - e * cosE);
            var pPeri = new Vector3d(a * (cosE - e), a * sqrt1me2 * sinE, 0);
            double vFactor = System.Math.Sqrt(Earth.Mu * a) / r;
            var vPeri = new Vector3d(-vFactor * sinE, vFactor * sqrt1me2 * cosE, 0);

            position = PerifocalToInertial(pPeri);
            velocity = PerifocalToInertial(vPeri);
        }

        public Vector3d PositionAt(DateTime utc)
        {
            StateAt(utc, out var p, out _);
            return p;
        }

        private Vector3d PerifocalToInertial(Vector3d v) =>
            v.RotateZ(ArgumentOfPeriapsisDeg * Angles.Deg2Rad)
             .RotateX(InclinationDeg * Angles.Deg2Rad)
             .RotateZ(RaanDeg * Angles.Deg2Rad);

        /// <summary>Builds orbital elements from an inertial state vector.</summary>
        public static KeplerOrbit FromStateVector(Vector3d position, Vector3d velocity, DateTime epochUtc)
        {
            double mu = Earth.Mu;
            double r = position.Magnitude;
            double v2 = velocity.SqrMagnitude;

            var h = Vector3d.Cross(position, velocity);
            var nodeVector = Vector3d.Cross(Vector3d.UnitZ, h);
            var eVec = ((v2 - mu / r) * position - Vector3d.Dot(position, velocity) * velocity) / mu;
            double e = eVec.Magnitude;

            double energy = v2 / 2 - mu / r;
            if (energy >= 0) throw new ArgumentException("State vector is not on a bound (elliptical) orbit.");
            double a = -mu / (2 * energy);

            double inc = System.Math.Acos(Clamp(h.Z / h.Magnitude));
            double n = nodeVector.Magnitude;

            const double eps = 1e-11;
            double raan = 0;
            if (n > eps * h.Magnitude)
            {
                raan = System.Math.Acos(Clamp(nodeVector.X / n));
                if (nodeVector.Y < 0) raan = Angles.TwoPi - raan;
            }

            double argP;
            double trueAnomaly;
            if (e > 1e-9)
            {
                // Reference direction for the argument of periapsis: the node line, or +X for equatorial orbits.
                var reference = n > eps * h.Magnitude ? nodeVector / n : Vector3d.UnitX;
                argP = System.Math.Acos(Clamp(Vector3d.Dot(reference, eVec) / e));
                if (Vector3d.Dot(Vector3d.Cross(reference, eVec), h) < 0) argP = Angles.TwoPi - argP;

                trueAnomaly = System.Math.Acos(Clamp(Vector3d.Dot(eVec, position) / (e * r)));
                if (Vector3d.Dot(position, velocity) < 0) trueAnomaly = Angles.TwoPi - trueAnomaly;
            }
            else
            {
                // Circular: measure the position angle from the node line (argument of latitude).
                e = 0;
                argP = 0;
                var reference = n > eps * h.Magnitude ? nodeVector / n : Vector3d.UnitX;
                trueAnomaly = System.Math.Acos(Clamp(Vector3d.Dot(reference, position) / r));
                if (Vector3d.Dot(Vector3d.Cross(reference, position), h) < 0) trueAnomaly = Angles.TwoPi - trueAnomaly;
            }

            double eccAnomaly = 2 * System.Math.Atan2(
                System.Math.Sqrt(1 - e) * System.Math.Sin(trueAnomaly / 2),
                System.Math.Sqrt(1 + e) * System.Math.Cos(trueAnomaly / 2));
            double meanAnomaly = Angles.WrapTwoPi(eccAnomaly - e * System.Math.Sin(eccAnomaly));

            return new KeplerOrbit(a, e, inc * Angles.Rad2Deg, raan * Angles.Rad2Deg, argP * Angles.Rad2Deg,
                meanAnomaly * Angles.Rad2Deg, epochUtc);
        }

        private static double Clamp(double x) => x < -1 ? -1 : (x > 1 ? 1 : x);
    }
}
