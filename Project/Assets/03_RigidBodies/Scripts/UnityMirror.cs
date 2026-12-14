// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.RigidBodies
{
    /// <summary>
    ///     The same bodies in Unity's built-in 2D physics (Box2D), stepped by hand with the same time step, so the
    ///     two solvers can be watched side by side. Global 2D physics settings are restored when it is disposed.
    /// </summary>
    public sealed class UnityMirror : IDisposable
    {
        public readonly List<(Body source, Rigidbody2D rb, Shape shape)> Bodies = new List<(Body, Rigidbody2D, Shape)>();

        readonly GameObject root;
        readonly SimulationMode2D previousMode;
        readonly Vector2 previousGravity;
        readonly int previousIterations;
        readonly Dictionary<(float, float), PhysicsMaterial2D> materials = new Dictionary<(float, float), PhysicsMaterial2D>();
        TargetJoint2D grab;

        public UnityMirror()
        {
            previousMode = Physics2D.simulationMode;
            previousGravity = Physics2D.gravity;
            previousIterations = Physics2D.velocityIterations;
            Physics2D.simulationMode = SimulationMode2D.Script;
            root = new GameObject("Unity Physics 2D mirror");
        }

        public void Dispose()
        {
            Physics2D.simulationMode = previousMode;
            Physics2D.gravity = previousGravity;
            Physics2D.velocityIterations = previousIterations;
            if (root != null) UnityEngine.Object.Destroy(root);
            foreach (var m in materials.Values) UnityEngine.Object.Destroy(m);
        }

        public void Clear()
        {
            Release();
            foreach (var (_, rb, _) in Bodies) UnityEngine.Object.Destroy(rb.gameObject);
            Bodies.Clear();
        }

        public void Add(Body body)
        {
            var go = new GameObject("Body " + body.Id);
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(new Vector3(body.Position.X, body.Position.Y), Quaternion.Euler(0, 0, body.Angle * Mathf.Rad2Deg));

            var rb = go.AddComponent<Rigidbody2D>();
            Collider2D collider;
            if (body.Shape is Circle circle)
            {
                var c = go.AddComponent<CircleCollider2D>();
                c.radius = circle.Radius;
                collider = c;
            }
            else
            {
                var poly = (Polygon)body.Shape;
                var c = go.AddComponent<PolygonCollider2D>();
                var points = new Vector2[poly.Vertices.Length];
                for (int i = 0; i < points.Length; i++) points[i] = new Vector2(poly.Vertices[i].X, poly.Vertices[i].Y);
                c.SetPath(0, points);
                collider = c;
            }
            collider.sharedMaterial = Material(body.Friction, body.Restitution);

            if (body.IsStatic)
            {
                rb.bodyType = RigidbodyType2D.Static;
            }
            else
            {
                // Same mass and inertia as the custom solver, so only the solvers differ
                rb.useAutoMass = false;
                rb.mass = body.Mass;
                rb.inertia = body.Inertia;
                rb.linearVelocity = new Vector2(body.Velocity.X, body.Velocity.Y);
                rb.angularVelocity = body.AngularVelocity * Mathf.Rad2Deg;
            }
            Bodies.Add((body, rb, body.Shape));
        }

        PhysicsMaterial2D Material(float friction, float bounciness)
        {
            if (materials.TryGetValue((friction, bounciness), out var m)) return m;
            m = new PhysicsMaterial2D { friction = friction, bounciness = bounciness };
            // Box2D's defaults, which the custom solver copies: geometric mean of the friction, largest restitution.
            // Parsed by name so the demo still compiles if the enum changes between Unity versions
            if (Enum.TryParse("Mean", out PhysicsMaterialCombine2D mean)) m.frictionCombine = mean;
            if (Enum.TryParse("Maximum", out PhysicsMaterialCombine2D maximum)) m.bounceCombine = maximum;
            materials.Add((friction, bounciness), m);
            return m;
        }

        public void Step(float dt, Vec2 gravity, int iterations)
        {
            Physics2D.gravity = new Vector2(gravity.X, gravity.Y);
            Physics2D.velocityIterations = iterations;
            Physics2D.Simulate(dt);
        }

        public Rigidbody2D BodyAt(Vector2 point)
        {
            var hit = Physics2D.OverlapPoint(point);
            return hit != null && hit.attachedRigidbody != null && hit.attachedRigidbody.bodyType == RigidbodyType2D.Dynamic
                ? hit.attachedRigidbody
                : null;
        }

        /// <summary> Unity's own mouse joint </summary>
        public void Grab(Rigidbody2D rb, Vector2 point)
        {
            Release();
            grab = rb.gameObject.AddComponent<TargetJoint2D>();
            grab.anchor = rb.transform.InverseTransformPoint(point);
            grab.target = point;
            grab.maxForce = 1000f * rb.mass;
            grab.frequency = 2f;
            grab.dampingRatio = 1f;
        }

        public void MoveGrab(Vector2 target)
        {
            if (grab != null) grab.target = target;
        }

        public void Release()
        {
            if (grab != null) UnityEngine.Object.Destroy(grab);
            grab = null;
        }

        public float KineticEnergy()
        {
            float e = 0;
            foreach (var (_, rb, _) in Bodies)
            {
                if (rb.bodyType != RigidbodyType2D.Dynamic) continue;
                float w = rb.angularVelocity * Mathf.Deg2Rad;
                e += 0.5f * rb.mass * rb.linearVelocity.sqrMagnitude + 0.5f * rb.inertia * w * w;
            }
            return e;
        }
    }
}
