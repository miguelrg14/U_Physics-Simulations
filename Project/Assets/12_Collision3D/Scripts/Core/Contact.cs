// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    public struct ContactPoint
    {
        /// <summary> The same point as each body sees it </summary>
        public Vector3 LocalA, LocalB;
        /// <summary> From each centre, in the world, when it was found </summary>
        public Vector3 ArmA, ArmB;
        public float Separation;
        public float Push, Slide1, Slide2, MostPush;
        public float MassN, Mass1, Mass2, Approach;
    }

    /// <summary> Where two bodies touch: up to four points that share a normal </summary>
    public sealed class Contact
    {
        public Body A, B;
        public Vector3 Normal, Along1, Along2;
        public readonly ContactPoint[] Points = new ContactPoint[4];
        public int Count;
        public int GjkSteps, EpaSteps;
        internal int Stamp;
    }

    /// <summary> Turns a normal into the points where two shapes rest on each other. One object per thread </summary>
    public sealed class Manifold
    {
        /// <summary> Points this far apart already count, so contacts do not come and go </summary>
        public const float Margin = 0.02f;

        public readonly Gjk Gjk = new Gjk();
        Vector3[] poly = new Vector3[32], other = new Vector3[32];
        readonly float[] depth = new float[64];
        readonly ContactPoint[] old = new ContactPoint[4];

        public void Update(Contact c)
        {
            Body a = c.A, b = c.B;
            var pa = new Placed { Shape = a.Shape, Rotation = a.Rotation }; // around the first body, where numbers are small
            var pb = new Placed { Shape = b.Shape, Position = b.Position - a.Position, Rotation = b.Rotation };
            Gjk.Run(pa, pb, c.Count > 0 ? c.Normal : Vector3.zero);
            c.GjkSteps = Gjk.Steps; c.EpaSteps = Gjk.EpaSteps;
            float radii = a.Shape.Radius + b.Shape.Radius;
            int before = c.Count;
            for (int i = 0; i < before; i++) old[i] = c.Points[i];
            c.Count = 0;
            if (Gjk.Distance - radii > Margin) return;

            Vector3 n = Gjk.Normal;
            int fa = Best(a, n, out float da), fb = Best(b, -n, out float db);
            const float same = 0.995f;
            bool found = false;
            if (da > same && da >= db - 0.002f) found = Clip(c, pa, fa, pb, fb, -n, false, radii);
            else if (db > same) found = Clip(c, pb, fb, pa, fa, n, true, radii);
            if (!found)
            {
                c.Normal = n;
                Vector3 onA = Gjk.OnA + n * a.Shape.Radius, onB = Gjk.OnB - n * b.Shape.Radius;
                Add(c, (onA + onB) / 2f, Gjk.Distance - radii);
            }
            c.Along1 = Vector3.Cross(c.Normal, Mathf.Abs(c.Normal.x) < 0.7f ? Vector3.right : Vector3.up).normalized;
            c.Along2 = Vector3.Cross(c.Normal, c.Along1);
            // A point near an old one keeps its push: most of the work of holding a pile is already done
            for (int i = 0; i < c.Count; i++)
            {
                ref var p = ref c.Points[i];
                float near = 0.0016f; // 4 cm
                for (int k = 0; k < before; k++)
                {
                    float d = (old[k].LocalA - p.LocalA).sqrMagnitude;
                    if (d >= near) continue;
                    near = d;
                    p.Push = old[k].Push; p.Slide1 = old[k].Slide1; p.Slide2 = old[k].Slide2;
                }
            }
        }

        static int Best(Body body, Vector3 way, out float dot)
        {
            way = Turn.Back(body.Rotation) * way;
            int best = -1;
            dot = -1f;
            var n = body.Shape.Normals;
            for (int i = 0; i < n.Length; i++) { float d = Vector3.Dot(n[i], way); if (d > dot) { dot = d; best = i; } }
            return best;
        }

        /// <summary> The part of the other body's face, side or point that lies over a face </summary>
        bool Clip(Contact c, in Placed flat, int face, in Placed on, int otherFace, Vector3 towards, bool flipped, float radii)
        {
            Vector3 n = flat.Rotation * flat.Shape.Normals[face];
            int count = 0;
            if (otherFace >= 0) foreach (int i in on.Shape.Faces[otherFace]) poly[count++] = on.Point(i);
            else for (int i = 0; i < on.Shape.Points.Length; i++) poly[count++] = on.Point(i);
            var corners = flat.Shape.Faces[face];
            bool closed = count > 2;
            for (int k = 0; k < corners.Length && count > 0; k++)
            {
                Vector3 p = flat.Point(corners[k]), q = flat.Point(corners[(k + 1) % corners.Length]), outside = Vector3.Cross(q - p, n);
                int kept = 0;
                if (count == 1) { if (Vector3.Dot(poly[0] - p, outside) <= 1e-5f) other[kept++] = poly[0]; }
                else
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 u = poly[i], v = poly[(i + 1) % count];
                        float du = Vector3.Dot(u - p, outside), dv = Vector3.Dot(v - p, outside);
                        if (du <= 0f) other[kept++] = u;
                        if ((closed || i == 0) && du * dv < 0f) other[kept++] = u + (v - u) * (du / (du - dv));
                    }
                (poly, other) = (other, poly);
                count = Mathf.Min(kept, 30);
            }
            Vector3 origin = flat.Point(corners[0]);
            int left = 0;
            for (int i = 0; i < count; i++)
            {
                float d = Vector3.Dot(poly[i] - origin, n) - radii;
                if (d > Margin) continue;
                depth[left] = d;
                poly[left++] = poly[i];
            }
            if (left == 0) return false;
            c.Normal = flipped ? -n : n;
            float lift = flat.Shape.Radius - on.Shape.Radius;
            if (left <= 4) { for (int i = 0; i < left; i++) Put(i); return true; }

            // Four are enough: the deepest, the farthest from it, and the farthest to each side of the line between both
            int first = 0, second = 0, third = -1, fourth = -1;
            for (int i = 1; i < left; i++) if (depth[i] < depth[first] - 1e-4f) first = i;
            float most = -1f;
            for (int i = 0; i < left; i++) { float d = (poly[i] - poly[first]).sqrMagnitude; if (d > most) { most = d; second = i; } }
            float high = 1e-6f, low = -1e-6f;
            for (int i = 0; i < left; i++)
            {
                float d = Vector3.Dot(Vector3.Cross(poly[second] - poly[first], poly[i] - poly[first]), n);
                if (d > high) { high = d; third = i; }
                if (d < low) { low = d; fourth = i; }
            }
            Put(first); Put(second);
            if (third >= 0) Put(third);
            if (fourth >= 0) Put(fourth);
            return true;

            void Put(int i) => Add(c, poly[i] + n * ((lift - depth[i] - radii) / 2f), depth[i]);
        }

        static void Add(Contact c, Vector3 fromA, float separation)
        {
            ref var p = ref c.Points[c.Count++];
            p = default;
            p.ArmA = fromA;
            p.ArmB = fromA - (c.B.Position - c.A.Position);
            p.LocalA = Turn.Back(c.A.Rotation) * p.ArmA;
            p.LocalB = Turn.Back(c.B.Rotation) * p.ArmB;
            p.Separation = separation;
        }
    }
}
