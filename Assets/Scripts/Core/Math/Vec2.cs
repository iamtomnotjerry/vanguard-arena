using System;

namespace VanguardArena.Core.Math
{
    /// <summary>
    /// Engine-independent 2D value-type vector used across simulation, spatial indexing, and tests.
    /// Kept as a readonly struct to avoid heap allocations inside hot gameplay loops.
    /// </summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public static readonly Vec2 Zero = new Vec2(0f, 0f);
        public static readonly Vec2 Right = new Vec2(1f, 0f);
        public static readonly Vec2 Up = new Vec2(0f, 1f);

        public readonly float X;
        public readonly float Y;

        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public float SqrMagnitude => (X * X) + (Y * Y);

        public float Magnitude => MathF.Sqrt(SqrMagnitude);

        public Vec2 Normalized
        {
            get
            {
                float magSq = SqrMagnitude;
                if (magSq < 1e-10f)
                {
                    return Zero;
                }

                float invMag = 1f / MathF.Sqrt(magSq);
                return new Vec2(X * invMag, Y * invMag);
            }
        }

        public static float DistanceSquared(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (dx * dx) + (dy * dy);
        }

        public static float Distance(Vec2 a, Vec2 b) => MathF.Sqrt(DistanceSquared(a, b));

        public static float Dot(Vec2 a, Vec2 b) => (a.X * b.X) + (a.Y * b.Y);

        public static Vec2 Clamp(Vec2 value, Vec2 min, Vec2 max)
        {
            float cx = value.X < min.X ? min.X : (value.X > max.X ? max.X : value.X);
            float cy = value.Y < min.Y ? min.Y : (value.Y > max.Y ? max.Y : value.Y);
            return new Vec2(cx, cy);
        }

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator *(float s, Vec2 a) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator /(Vec2 a, float s) => new Vec2(a.X / s, a.Y / s);

        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);

        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(X, Y);

        public override string ToString() => $"({X:0.###}, {Y:0.###})";
    }

    /// <summary>
    /// Integer 2D grid coordinate implementing IEquatable to prevent boxing in collections.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int X;
        public readonly int Y;

        public GridCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(GridCoord other) => X == other.X && Y == other.Y;

        public override bool Equals(object obj) => obj is GridCoord other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(X, Y);

        public static bool operator ==(GridCoord a, GridCoord b) => a.Equals(b);
        public static bool operator !=(GridCoord a, GridCoord b) => !a.Equals(b);

        public override string ToString() => $"[{X}, {Y}]";
    }
}
