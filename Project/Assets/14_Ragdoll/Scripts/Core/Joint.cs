// Miguel Rodríguez Gallego
using UnityEngine;
using PhysicsSim.Collision3D;

namespace PhysicsSim.Ragdoll
{
    /// <summary>
    ///     A ball joint with limits and a muscle. At rest both bodies have the same axes. The limits are on the rotation vector
    ///     of the child seen from the parent, one per axis: a knee is a joint with two axes locked
    /// </summary>
    public sealed class Joint : IJoint
    {
        public Body A { get; }
        public Body B { get; }
        public readonly Vector3 LocalA, LocalB;
        public Vector3 Low, High;

        /// <summary> The muscle: a spring towards a pose, with a most it can pull </summary>
        public Quaternion Target = Quaternion.identity;
        public float Stiff, Damp, Most;
        /// <summary> What the brain asks for on top, on the child and the other way round on the parent. In the world, Nm </summary>
        public Vector3 Torque;
        /// <summary> What the muscle did in the last step, Nm </summary>
        public float Effort { get; private set; }

        Vector3 armA, armB, pull;
        readonly Vector3[] rows = new Vector3[3], axes = new Vector3[3];
        Vector3 rowMass, limitPush, bend;
        Vector3 muscleMass, muscleBias, muscleSlack, musclePush;
        float pullRate, pullScale, pullSlack;
        Vector3 back0, back1, back2, apart; // the inverse of how they give, and how far apart they are now

        public Joint(Body a, Body b, Vector3 anchor, Vector3 low, Vector3 high)
        {
            A = a; B = b;
            LocalA = Turn.Back(a.Rotation) * (anchor - a.Position); LocalB = Turn.Back(b.Rotation) * (anchor - b.Position);
            Low = low; High = high;
        }

        public Vector3 Anchor => A.Position + A.Rotation * LocalA;
        /// <summary> How far it has come apart </summary>
        public float Gap => (B.Position + B.Rotation * LocalB - Anchor).magnitude;
        public Quaternion Between => Turn.Unit(Turn.Back(A.Rotation) * B.Rotation);

        /// <summary> The axis of a turn times its angle </summary>
        public static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z); float s = v.magnitude;
            return s < 1e-6f ? v * 2f : v * (2f * Mathf.Atan2(s, q.w) / s);
        }

        public static Quaternion Exp(Vector3 r) { float a = r.magnitude; return a < 1e-6f ? Quaternion.identity : Turn.About(r / a, a); }

        public void Prepare(float h)
        {
            float hertz = Mathf.Min(60f, 0.25f / h), omega = 2f * Mathf.PI * hertz, a1 = 4f + h * omega, a2 = h * omega * a1, a3 = 1f / (1f + a2);
            pullRate = omega / a1; pullScale = a2 * a3; pullSlack = a3;
            bend = Log(Between);
            // How each part of the rotation vector changes with the spin: exact, or big turns would drift past the limits
            float angle = bend.magnitude, k = angle < 1e-3f ? 1f / 12f : 1f / (angle * angle) - (1f + Mathf.Cos(angle)) / (2f * angle * Mathf.Sin(angle));
            for (int i = 0; i < 3; i++)
            {
                var e = Vector3.zero; e[i] = 1f;
                var c = Vector3.Cross(bend, e);
                rows[i] = A.Rotation * (e + 0.5f * c + k * Vector3.Cross(bend, c));
                axes[i] = A.Rotation * e;
                rowMass[i] = 1f / Vector3.Dot(rows[i], A.Turned(rows[i]) + B.Turned(rows[i]));
            }
            // The spring of the muscle worked out at the end of the substep: it never blows up however strong
            Vector3 off = A.Rotation * Log(Turn.Unit(Turn.Back(A.Rotation) * B.Rotation * Turn.Back(Target)));
            float slack = Stiff + Damp > 0f ? 1f / (h * (Damp + h * Stiff)) : 0f;
            for (int i = 0; i < 3; i++)
            {
                muscleSlack[i] = slack;
                muscleBias[i] = Vector3.Dot(off, axes[i]) * h * Stiff * slack;
                muscleMass[i] = 1f / (Vector3.Dot(axes[i], A.Turned(axes[i]) + B.Turned(axes[i])) + slack);
            }
            // The ends are springs that follow their angle from here, and so are the muscles
            armA = A.Rotation * LocalA; armB = B.Rotation * LocalB;
            Effort = musclePush.magnitude / h + Torque.magnitude;
            if (Stiff + Damp <= 0f) musclePush = Vector3.zero;
            else for (int i = 0; i < 3; i++) musclePush[i] = Mathf.Clamp(musclePush[i], -Most * h, Most * h);
        }

        void Turned(Vector3 impulse) { A.Spin -= A.Turned(impulse); B.Spin += B.Turned(impulse); }

        void Pull(Vector3 impulse)
        {
            A.Velocity -= impulse * A.InvMass; A.Spin -= A.Turned(Vector3.Cross(armA, impulse));
            B.Velocity += impulse * B.InvMass; B.Spin += B.Turned(Vector3.Cross(armB, impulse));
        }

        public void Start(float h)
        {
            armA = A.Rotation * LocalA; armB = B.Rotation * LocalB;
            apart = B.Position + armB - A.Position - armA;
            // The rows of the inverse, that the rounds of this substep share
            Vector3 c0 = Give(Vector3.right), c1 = Give(Vector3.up), c2 = Give(Vector3.forward);
            back0 = Vector3.Cross(c1, c2); float d = 1f / Vector3.Dot(c0, back0);
            back0 *= d; back1 = Vector3.Cross(c2, c0) * d; back2 = Vector3.Cross(c0, c1) * d;
            Pull(pull);
            Turned(Torque * h + rows[0] * limitPush.x + rows[1] * limitPush.y + rows[2] * limitPush.z + axes[0] * musclePush.x + axes[1] * musclePush.y + axes[2] * musclePush.z);
        }

        public void Solve(float h, bool soft)
        {
            // The muscle
            if (soft && Stiff + Damp > 0f)
                for (int i = 0; i < 3; i++)
                {
                    float speed = Vector3.Dot(B.Spin - A.Spin, axes[i]), was = musclePush[i];
                    musclePush[i] = Mathf.Clamp(was - muscleMass[i] * (speed + muscleBias[i] + muscleSlack[i] * was), -Most * h, Most * h);
                    Turned(axes[i] * (musclePush[i] - was));
                }
            // The ends of its travel
            for (int i = 0; i < 3; i++)
            {
                float speed = Vector3.Dot(B.Spin - A.Spin, rows[i]), was = limitPush[i];
                float under = bend[i] - Low[i], over = High[i] - bend[i];
                bool locked = High[i] - Low[i] < 1e-3f;
                if (locked) limitPush[i] = was - rowMass[i] * (speed + (soft ? Mathf.Clamp(0.2f * under / h, -4f, 4f) : 0f));
                else if (under < over) limitPush[i] = Mathf.Max(0f, was - rowMass[i] * (speed + (under > 0f ? under / h : soft ? Mathf.Max(0.1f * under / h, -4f) : 0f)));
                else limitPush[i] = Mathf.Min(0f, was - rowMass[i] * (speed - (over > 0f ? over / h : soft ? Mathf.Max(0.1f * over / h, -4f) : 0f)));
                Turned(rows[i] * (limitPush[i] - was));
            }
            // The ball in its socket, the three directions at once
            Vector3 v = B.Velocity + Vector3.Cross(B.Spin, armB) - A.Velocity - Vector3.Cross(A.Spin, armA);
            if (soft) v += apart * pullRate;
            Vector3 push = -new Vector3(Vector3.Dot(back0, v), Vector3.Dot(back1, v), Vector3.Dot(back2, v));
            if (soft) push = push * pullScale - pull * pullSlack;
            pull += push;
            Pull(push);
        }

        Vector3 Give(Vector3 n) => n * (A.InvMass + B.InvMass) + Vector3.Cross(A.Turned(Vector3.Cross(armA, n)), armA) + Vector3.Cross(B.Turned(Vector3.Cross(armB, n)), armB);
    }
}
