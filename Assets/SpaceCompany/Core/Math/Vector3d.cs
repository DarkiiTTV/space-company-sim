using System;

namespace SpaceCompany.Core.Math
{
    /// <summary>
    /// Double-precision 3D vector. The simulation never uses Unity's float vectors,
    /// so positions stay accurate at planetary distances (millions of metres).
    /// </summary>
    public readonly struct Vector3d : IEquatable<Vector3d>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vector3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static readonly Vector3d Zero = new Vector3d(0, 0, 0);
        public static readonly Vector3d UnitX = new Vector3d(1, 0, 0);
        public static readonly Vector3d UnitY = new Vector3d(0, 1, 0);
        public static readonly Vector3d UnitZ = new Vector3d(0, 0, 1);

        public double Magnitude => System.Math.Sqrt(X * X + Y * Y + Z * Z);
        public double SqrMagnitude => X * X + Y * Y + Z * Z;

        public Vector3d Normalized
        {
            get
            {
                double m = Magnitude;
                return m > 0 ? this / m : Zero;
            }
        }

        public static double Dot(Vector3d a, Vector3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vector3d Cross(Vector3d a, Vector3d b) => new Vector3d(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

        /// <summary>Rotates the vector about the Z axis by <paramref name="angleRad"/> (right-handed).</summary>
        public Vector3d RotateZ(double angleRad)
        {
            double c = System.Math.Cos(angleRad);
            double s = System.Math.Sin(angleRad);
            return new Vector3d(c * X - s * Y, s * X + c * Y, Z);
        }

        /// <summary>Rotates the vector about the X axis by <paramref name="angleRad"/> (right-handed).</summary>
        public Vector3d RotateX(double angleRad)
        {
            double c = System.Math.Cos(angleRad);
            double s = System.Math.Sin(angleRad);
            return new Vector3d(X, c * Y - s * Z, s * Y + c * Z);
        }

        public static Vector3d operator +(Vector3d a, Vector3d b) => new Vector3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3d operator -(Vector3d a, Vector3d b) => new Vector3d(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3d operator -(Vector3d a) => new Vector3d(-a.X, -a.Y, -a.Z);
        public static Vector3d operator *(Vector3d a, double s) => new Vector3d(a.X * s, a.Y * s, a.Z * s);
        public static Vector3d operator *(double s, Vector3d a) => new Vector3d(a.X * s, a.Y * s, a.Z * s);
        public static Vector3d operator /(Vector3d a, double s) => new Vector3d(a.X / s, a.Y / s, a.Z / s);

        public bool Equals(Vector3d other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is Vector3d other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3})";
    }
}
