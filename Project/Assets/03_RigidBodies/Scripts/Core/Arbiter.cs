// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.RigidBodies
{
    public sealed class Contact
    {
        public Vec2 Position;
        public float Separation;
        public int Id;

        /// <summary> Impulses accumulated over the iterations of a step (and carried to the next by warm starting) </summary>
        public float NormalImpulse, TangentImpulse;

        internal Vec2 RA, RB;
        internal float NormalMass, TangentMass, Bias;
    }

    /// <summary>
    ///     A touching pair of bodies and its contact points, kept from step to step so the impulses found last
    ///     step can start this one (warm starting). Solves the contacts with sequential impulses: each iteration
    ///     fixes the relative velocity at one point at a time, and repeating converges on all of them at once.
    /// </summary>
    public sealed class Arbiter
    {
        public readonly Body A, B;
        public readonly Contact[] Contacts = { new Contact(), new Contact() };
        public int Count { get; private set; }
        public Vec2 Normal { get; private set; }
        internal int Stamp;

        readonly float friction, restitution;

        public Arbiter(Body a, Body b)
        {
            A = a;
            B = b;
            friction = MathF.Sqrt(a.Friction * b.Friction);
            restitution = MathF.Max(a.Restitution, b.Restitution);
        }

        /// <summary> New contact points from the narrow phase; impulses carry over to points with the same feature id </summary>
        public void Update(in Manifold manifold, bool warmStart)
        {
            Span<float> oldNormal = stackalloc float[2];
            Span<float> oldTangent = stackalloc float[2];
            Span<int> oldIds = stackalloc int[2];
            Span<Vec2> oldPositions = stackalloc Vec2[2];
            int oldCount = Count;
            for (int i = 0; i < oldCount; i++)
            {
                oldNormal[i] = Contacts[i].NormalImpulse;
                oldTangent[i] = Contacts[i].TangentImpulse;
                oldIds[i] = Contacts[i].Id;
                oldPositions[i] = Contacts[i].Position;
            }

            Normal = manifold.Normal;
            Count = manifold.Count;
            for (int i = 0; i < Count; i++)
            {
                var p = manifold[i];
                var c = Contacts[i];
                c.Position = p.Position;
                c.Separation = p.Separation;
                c.Id = p.Id;
                c.NormalImpulse = 0;
                c.TangentImpulse = 0;
                if (!warmStart) continue;
                int match = -1;
                for (int j = 0; j < oldCount; j++)
                    if (oldIds[j] == p.Id) match = j;
                if (match < 0)
                {
                    // Same physical point under another id: equal-width boxes switch between a clipped and an
                    // unclipped corner from one step to the next. Fall back to the nearest old point
                    float best = 0.05f * 0.05f;
                    for (int j = 0; j < oldCount; j++)
                    {
                        float d2 = (oldPositions[j] - p.Position).LengthSquared;
                        if (d2 < best) { best = d2; match = j; }
                    }
                }
                if (match < 0) continue;
                c.NormalImpulse = oldNormal[match];
                c.TangentImpulse = oldTangent[match];
            }
        }

        public void PreStep(float invDt, in SolverSettings settings)
        {
            Vec2 n = Normal, t = n.RightPerp;
            for (int i = 0; i < Count; i++)
            {
                var c = Contacts[i];
                c.RA = c.Position - A.Position;
                c.RB = c.Position - B.Position;

                // Effective mass along the normal and the tangent: how much the relative velocity changes per unit impulse
                float rnA = Vec2.Cross(c.RA, n), rnB = Vec2.Cross(c.RB, n);
                c.NormalMass = 1f / (A.InvMass + B.InvMass + A.InvInertia * rnA * rnA + B.InvInertia * rnB * rnB);
                float rtA = Vec2.Cross(c.RA, t), rtB = Vec2.Cross(c.RB, t);
                c.TangentMass = 1f / (A.InvMass + B.InvMass + A.InvInertia * rtA * rtA + B.InvInertia * rtB * rtB);

                // Baumgarte: a velocity that pushes the overlap beyond the allowed slop out over the next steps
                float bias = -settings.Baumgarte * invDt * MathF.Min(0f, c.Separation + settings.Slop);
                // Restitution: the bodies should leave at e times the speed they came in (only for real impacts)
                float vn = Vec2.Dot(B.VelocityAt(c.Position) - A.VelocityAt(c.Position), n);
                if (vn < -settings.RestitutionThreshold) bias = MathF.Max(bias, -restitution * vn);
                c.Bias = bias;

                if (settings.WarmStarting)
                {
                    Vec2 impulse = n * c.NormalImpulse + t * c.TangentImpulse;
                    A.ApplyImpulse(-impulse, c.RA);
                    B.ApplyImpulse(impulse, c.RB);
                }
                else
                {
                    c.NormalImpulse = 0;
                    c.TangentImpulse = 0;
                }
            }
        }

        public void ApplyImpulses(in SolverSettings settings)
        {
            Vec2 n = Normal, t = n.RightPerp;
            for (int i = 0; i < Count; i++)
            {
                var c = Contacts[i];

                // Normal: stop the bodies moving into each other (contacts push, never pull)
                Vec2 dv = B.Velocity + Vec2.Cross(B.AngularVelocity, c.RB) - A.Velocity - Vec2.Cross(A.AngularVelocity, c.RA);
                float dPn = c.NormalMass * (-Vec2.Dot(dv, n) + c.Bias);
                if (settings.AccumulateImpulses)
                {
                    // Clamp the total, not the increment: an iteration may take back part of an earlier push
                    float old = c.NormalImpulse;
                    c.NormalImpulse = MathF.Max(old + dPn, 0f);
                    dPn = c.NormalImpulse - old;
                }
                else
                {
                    dPn = MathF.Max(dPn, 0f);
                    c.NormalImpulse += dPn;
                }
                Vec2 pn = n * dPn;
                A.ApplyImpulse(-pn, c.RA);
                B.ApplyImpulse(pn, c.RB);

                // Friction: stop sliding, but never with more than μ times the normal impulse (Coulomb's cone)
                dv = B.Velocity + Vec2.Cross(B.AngularVelocity, c.RB) - A.Velocity - Vec2.Cross(A.AngularVelocity, c.RA);
                float dPt = c.TangentMass * -Vec2.Dot(dv, t);
                if (settings.AccumulateImpulses)
                {
                    float max = friction * c.NormalImpulse;
                    float old = c.TangentImpulse;
                    c.TangentImpulse = Math.Clamp(old + dPt, -max, max);
                    dPt = c.TangentImpulse - old;
                }
                else
                {
                    float max = friction * dPn;
                    dPt = Math.Clamp(dPt, -max, max);
                    c.TangentImpulse += dPt;
                }
                Vec2 pt = t * dPt;
                A.ApplyImpulse(-pt, c.RA);
                B.ApplyImpulse(pt, c.RB);
            }
        }
    }
}
