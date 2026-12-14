// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.RigidBodies
{
    /// <summary> 2D vector for the solver core, which stays free of UnityEngine so it can run and be tested anywhere </summary>
    public readonly struct Vec2
    {
        public readonly float X, Y;

        public Vec2(float x, float y) { X = x; Y = y; }

        public static readonly Vec2 Zero = new Vec2(0, 0);

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator *(float s, Vec2 a) => new Vec2(a.X * s, a.Y * s);

        public float Length => MathF.Sqrt(X * X + Y * Y);
        public float LengthSquared => X * X + Y * Y;

        public Vec2 Normalized
        {
            get
            {
                float length = Length;
                return length > 1e-12f ? new Vec2(X / length, Y / length) : Zero;
            }
        }

        public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        /// <summary> z component of the 3D cross product </summary>
        public static float Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        /// <summary> ω × r for an angular velocity ω about z </summary>
        public static Vec2 Cross(float w, Vec2 r) => new Vec2(-w * r.Y, w * r.X);
        /// <summary> Clockwise perpendicular: the outward normal of a counter-clockwise edge with this direction </summary>
        public Vec2 RightPerp => new Vec2(Y, -X);

        public override string ToString() => $"({X:0.###}, {Y:0.###})";
    }

    /// <summary> Rotation stored as cosine and sine </summary>
    public readonly struct Rot
    {
        public readonly float C, S;

        public Rot(float angle) { C = MathF.Cos(angle); S = MathF.Sin(angle); }

        public Vec2 Apply(Vec2 v) => new Vec2(C * v.X - S * v.Y, S * v.X + C * v.Y);
        public Vec2 ApplyInverse(Vec2 v) => new Vec2(C * v.X + S * v.Y, -S * v.X + C * v.Y);
    }
}
