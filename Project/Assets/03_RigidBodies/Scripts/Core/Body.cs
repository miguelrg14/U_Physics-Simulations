// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.RigidBodies
{
    public abstract class Shape
    {
        /// <summary> Mass and moment of inertia about the centroid, which every shape keeps at its local origin </summary>
        public abstract void ComputeMass(float density, out float mass, out float inertia);
        /// <summary> Distance from the origin to the farthest point, for bounding boxes </summary>
        public abstract float BoundingRadius { get; }
    }

    public sealed class Circle : Shape
    {
        public readonly float Radius;

        public Circle(float radius) => Radius = radius;

        public override float BoundingRadius => Radius;

        public override void ComputeMass(float density, out float mass, out float inertia)
        {
            mass = density * MathF.PI * Radius * Radius;
            inertia = 0.5f * mass * Radius * Radius;
        }
    }

    /// <summary> Convex polygon, vertices counter-clockwise around its centroid </summary>
    public sealed class Polygon : Shape
    {
        public readonly Vec2[] Vertices;
        /// <summary> Outward normal of the edge from vertex i to vertex i + 1 </summary>
        public readonly Vec2[] Normals;
        readonly float boundingRadius;

        public Polygon(Vec2[] vertices)
        {
            if (vertices.Length < 3) throw new ArgumentException("a polygon needs at least three vertices");
            Vertices = vertices;
            Normals = new Vec2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vec2 edge = vertices[(i + 1) % vertices.Length] - vertices[i];
                Normals[i] = edge.RightPerp.Normalized;
                boundingRadius = MathF.Max(boundingRadius, vertices[i].Length);
            }
        }

        public static Polygon Box(float halfWidth, float halfHeight) => new Polygon(new[]
        {
            new Vec2(-halfWidth, -halfHeight), new Vec2(halfWidth, -halfHeight),
            new Vec2(halfWidth, halfHeight), new Vec2(-halfWidth, halfHeight),
        });

        public static Polygon Regular(int sides, float radius)
        {
            var vertices = new Vec2[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = (i + 0.5f) * 2f * MathF.PI / sides;
                vertices[i] = new Vec2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
            }
            return new Polygon(vertices);
        }

        public override float BoundingRadius => boundingRadius;

        public override void ComputeMass(float density, out float mass, out float inertia)
        {
            // Triangle fan from the origin: each triangle adds its area and its second moment about the origin
            float area = 0, second = 0;
            for (int i = 0; i < Vertices.Length; i++)
            {
                Vec2 p1 = Vertices[i], p2 = Vertices[(i + 1) % Vertices.Length];
                float cross = Vec2.Cross(p1, p2);
                area += 0.5f * cross;
                second += cross * (Vec2.Dot(p1, p1) + Vec2.Dot(p1, p2) + Vec2.Dot(p2, p2)) / 12f;
            }
            mass = density * area;
            inertia = density * second;
        }
    }

    public sealed class Body
    {
        public readonly Shape Shape;
        public Vec2 Position;
        public float Angle;
        public Vec2 Velocity;
        public float AngularVelocity;
        public Vec2 Force;
        public float Torque;

        public float Friction = 0.5f;
        public float Restitution;

        public float Mass { get; private set; }
        public float InvMass { get; private set; }
        public float Inertia { get; private set; }
        public float InvInertia { get; private set; }
        public bool IsStatic => InvMass == 0;
        /// <summary> Index in the world, also the order of the pair key </summary>
        public int Id { get; internal set; }
        /// <summary> Free tag for the demo (colour, mirror object…) </summary>
        public int Tag;

        public Rot Rotation { get; private set; } = new Rot(0);

        /// <param name="density">0 makes the body static: infinite mass, it never moves</param>
        public Body(Shape shape, Vec2 position, float density, float angle = 0)
        {
            Shape = shape;
            Position = position;
            Angle = angle;
            if (density > 0)
            {
                shape.ComputeMass(density, out float m, out float i);
                Mass = m;
                Inertia = i;
                InvMass = 1f / m;
                InvInertia = 1f / i;
            }
            UpdateRotation();
        }

        public void UpdateRotation() => Rotation = new Rot(Angle);

        public Vec2 ToWorld(Vec2 local) => Position + Rotation.Apply(local);
        public Vec2 ToLocal(Vec2 world) => Rotation.ApplyInverse(world - Position);

        /// <summary> Velocity of the material point at world position p </summary>
        public Vec2 VelocityAt(Vec2 p) => Velocity + Vec2.Cross(AngularVelocity, p - Position);

        public void ApplyImpulse(Vec2 impulse, Vec2 r)
        {
            Velocity += impulse * InvMass;
            AngularVelocity += InvInertia * Vec2.Cross(r, impulse);
        }

        public void ApplyForceAt(Vec2 force, Vec2 worldPoint)
        {
            Force += force;
            Torque += Vec2.Cross(worldPoint - Position, force);
        }

        public float KineticEnergy() => 0.5f * Mass * Velocity.LengthSquared + 0.5f * Inertia * AngularVelocity * AngularVelocity;

        public bool Contains(Vec2 world)
        {
            Vec2 local = ToLocal(world);
            if (Shape is Circle c) return local.LengthSquared <= c.Radius * c.Radius;
            var poly = (Polygon)Shape;
            for (int i = 0; i < poly.Vertices.Length; i++)
                if (Vec2.Dot(poly.Normals[i], local - poly.Vertices[i]) > 0) return false;
            return true;
        }
    }
}
