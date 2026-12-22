// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    /// <summary> A shape somewhere </summary>
    public struct Placed
    {
        public Shape Shape;
        public Vector3 Position;
        public Quaternion Rotation;

        public Vector3 Point(int i) => Position + Rotation * Shape.Points[i];
    }

    /// <summary>
    ///     Distance between two convex shapes, or how deep one is in the other, asking each only for its farthest point in a
    ///     direction. GJK walks inside the difference of both towards the origin; if the origin is inside, EPA grows a
    ///     polytope from there until it finds the nearest side. Radii are left out. One object per thread
    /// </summary>
    public sealed class Gjk
    {
        public struct Vertex
        {
            /// <summary> A point of the first, one of the second, and the first minus the second </summary>
            public Vector3 A, B, W;
        }

        public struct Triangle { public int A, B, C; public Vector3 Normal; public float Distance; }

        /// <summary> Of the two, from the first to the second </summary>
        public Vector3 Normal { get; private set; }
        /// <summary> Negative if they overlap </summary>
        public float Distance { get; private set; }
        /// <summary> The nearest points, or the deepest ones </summary>
        public Vector3 OnA { get; private set; }
        public Vector3 OnB { get; private set; }
        public bool Overlap { get; private set; }
        public int Steps { get; private set; }
        public int EpaSteps { get; private set; }

        /// <summary> If set, keeps each simplex and polytope to draw them </summary>
        public List<Vertex[]> Trace;
        public readonly List<Vertex> Vertices = new List<Vertex>();
        public readonly List<Triangle> Faces = new List<Triangle>();

        readonly Vertex[] s = new Vertex[4];
        readonly float[] weight = new float[4];
        int count;
        Placed a, b;
        Quaternion backA, backB;
        readonly List<(int, int)> rim = new List<(int, int)>();

        Vertex Support(Vector3 way)
        {
            Vertex v;
            v.A = a.Point(a.Shape.Support(backA * way)); v.B = b.Point(b.Shape.Support(backB * -way)); v.W = v.A - v.B;
            return v;
        }

        /// <summary> The first direction only affects how soon it ends: last step's normal is a good one </summary>
        public void Run(in Placed first, in Placed second, Vector3 guess)
        {
            a = first; b = second;
            backA = Turn.Back(a.Rotation); backB = Turn.Back(b.Rotation);
            Steps = EpaSteps = 0; count = 0; Overlap = false;
            Trace?.Clear();
            if (guess.sqrMagnitude < 1e-8f) guess = b.Position - a.Position;
            if (guess.sqrMagnitude < 1e-8f) guess = Vector3.up;
            s[0] = Support(guess); weight[0] = 1f; count = 1;
            Vector3 v = s[0].W;
            float size = 0f;
            Keep();
            while (Steps < 40)
            {
                Steps++;
                float length = v.sqrMagnitude;
                for (int i = 0; i < count; i++) size = Mathf.Max(size, s[i].W.sqrMagnitude);
                if (length < 1e-11f * size + 1e-12f) { Overlap = true; break; }
                var next = Support(-v);
                // Nothing is nearer to the origin along v: this is the distance
                if (length - Vector3.Dot(v, next.W) <= 1e-5f * length) break;
                bool again = false;
                for (int i = 0; i < count; i++) again |= (s[i].W - next.W).sqrMagnitude < 1e-12f;
                if (again) break;
                s[count++] = next;
                bool inside = Reduce(out v);
                Keep();
                if (inside) { Overlap = true; break; }
                if (v.sqrMagnitude >= length) break; // rounding: no more to gain
            }
            if (!Overlap && v.sqrMagnitude < 1e-6f * size)
            {
                // So close that v is mostly rounding. If something reaches past it, they do overlap
                var last = Support(-v);
                Overlap = v.magnitude - Vector3.Dot(v, last.W) / v.magnitude > 1e-4f * Mathf.Sqrt(size);
            }
            if (Overlap) { Expand(); return; }
            Vector3 pa = Vector3.zero, pb = Vector3.zero;
            for (int i = 0; i < count; i++) { pa += s[i].A * weight[i]; pb += s[i].B * weight[i]; }
            OnA = pa; OnB = pb;
            // From v and not from the two points, whose difference is all rounding when they nearly touch
            Distance = v.magnitude;
            Normal = Distance > 1e-9f ? -v / Distance : guess.normalized;
        }

        void Keep()
        {
            if (Trace == null) return;
            var copy = new Vertex[count];
            System.Array.Copy(s, copy, count);
            Trace.Add(copy);
        }

        // ───────────────────────────── The nearest point of a simplex ─────────────────────────────

        bool Reduce(out Vector3 v)
        {
            if (count == 2) { v = Segment(0, 1); return false; }
            if (count == 3) { v = Face(0, 1, 2); return false; }
            // The faces that have the origin on their outer side; if there is none, it is inside
            float volume = Vector3.Dot(Vector3.Cross(s[1].W - s[0].W, s[2].W - s[0].W), s[3].W - s[0].W);
            float scale = (s[1].W - s[0].W).magnitude * (s[2].W - s[0].W).magnitude * (s[3].W - s[0].W).magnitude;
            bool flat = Mathf.Abs(volume) < 1e-7f * scale;
            float best = float.MaxValue;
            v = Vector3.zero;
            Vertex s0 = s[0], s1 = s[1], s2 = s[2], s3 = s[3];
            Vertex b0 = default, b1 = default, b2 = default;
            float w0 = 0f, w1 = 0f, w2 = 0f;
            int kept = 0;
            for (int f = 0; f < 4; f++)
            {
                Vertex p = f == 3 ? s1 : s0, q = f == 0 ? s1 : f == 1 ? s2 : f == 2 ? s3 : s3, r = f == 0 ? s2 : f == 1 ? s3 : f == 2 ? s1 : s2, other = f == 0 ? s3 : f == 1 ? s1 : f == 2 ? s2 : s0;
                var n = Vector3.Cross(q.W - p.W, r.W - p.W);
                double side = Dot(n, other.W - p.W), origin = -Dot(n, p.W);
                if (!flat && side * origin > 0.0) continue;
                s[0] = p; s[1] = q; s[2] = r; count = 3;
                var c = Face(0, 1, 2);
                if (c.sqrMagnitude >= best) continue;
                best = c.sqrMagnitude; v = c; kept = count;
                b0 = s[0]; b1 = s[1]; b2 = s[2]; w0 = weight[0]; w1 = weight[1]; w2 = weight[2];
            }
            if (kept == 0) { s[0] = s0; s[1] = s1; s[2] = s2; s[3] = s3; count = 4; return true; }
            s[0] = b0; s[1] = b1; s[2] = b2; weight[0] = w0; weight[1] = w1; weight[2] = w2; count = kept;
            return false;
        }

        Vector3 Segment(int i, int j)
        {
            Vertex p = s[i], q = s[j];
            Vector3 e = q.W - p.W;
            float t = -Vector3.Dot(p.W, e), l = e.sqrMagnitude;
            if (t <= 0f) return Only(p);
            if (t >= l) return Only(q);
            t /= l;
            s[0] = p; s[1] = q; weight[0] = 1f - t; weight[1] = t; count = 2;
            return p.W + e * t;
        }

        Vector3 Only(Vertex p)
        {
            s[0] = p; weight[0] = 1f; count = 1;
            return p.W;
        }

        Vector3 Face(int i, int j, int k)
        {
            Vertex p = s[i], q = s[j], r = s[k];
            Vector3 u = q.W - p.W, v = r.W - p.W;
            // In doubles: near contact these are small differences of big numbers
            double d1 = -Dot(u, p.W), d2 = -Dot(v, p.W);
            if (d1 <= 0 && d2 <= 0) return Only(p);
            double d3 = -Dot(u, q.W), d4 = -Dot(v, q.W);
            if (d3 >= 0 && d4 <= d3) return Only(q);
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return Edge(p, q, (float)(d1 / (d1 - d3)));
            double d5 = -Dot(u, r.W), d6 = -Dot(v, r.W);
            if (d6 >= 0 && d5 <= d6) return Only(r);
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return Edge(p, r, (float)(d2 / (d2 - d6)));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return Edge(q, r, (float)((d4 - d3) / (d4 - d3 + d5 - d6)));
            double sum = va + vb + vc;
            if (sum <= 0) return Edge(p, q, 0.5f);
            s[0] = p; s[1] = q; s[2] = r; count = 3;
            weight[1] = (float)(vb / sum); weight[2] = (float)(vc / sum); weight[0] = 1f - weight[1] - weight[2];
            // From the plane and not from the weights: it is much more exact when the origin is close
            var n = Vector3.Cross(u, v);
            return n * (Vector3.Dot(n, p.W) / n.sqrMagnitude);
        }

        static double Dot(Vector3 a, Vector3 b) => (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;

        Vector3 Edge(Vertex p, Vertex q, float t)
        {
            s[0] = p; s[1] = q; weight[0] = 1f - t; weight[1] = t; count = 2;
            return p.W + (q.W - p.W) * t;
        }

        // ───────────────────────────── EPA ─────────────────────────────

        static readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back };

        void Expand()
        {
            Vertices.Clear(); Faces.Clear();
            for (int i = 0; i < count; i++) Vertices.Add(s[i]);
            if (!Fill()) { Flat(); return; }
            int best = 0;
            while (EpaSteps < 60)
            {
                EpaSteps++;
                best = 0;
                for (int f = 1; f < Faces.Count; f++) if (Faces[f].Distance < Faces[best].Distance) best = f;
                var face = Faces[best];
                var next = Support(face.Normal);
                float gain = Vector3.Dot(next.W, face.Normal) - face.Distance;
                if (gain < 1e-5f + 1e-5f * Mathf.Abs(face.Distance)) break;
                // What the new point sees goes: the face, and from side to side all those that face it or are in its plane.
                // Going through neighbours the hole is always one piece, whatever the rounding says of faces far away
                rim.Clear();
                int id = Vertices.Count;
                Remove(best);
                for (int e = 0; e < rim.Count; e++)
                {
                    int f = Beyond(rim[e]);
                    if (f < 0 || Faces[f].Distance < float.MaxValue && Vector3.Dot(Faces[f].Normal, next.W) - Faces[f].Distance < -1e-6f) continue;
                    Remove(f);
                    e = -1; // the rim has changed
                }
                if (Faces.Count == 0) { Flat(); return; }
                Vertices.Add(next);
                foreach (var (p, q) in rim) Add(p, q, id);
            }
            best = 0;
            for (int f = 1; f < Faces.Count; f++) if (Faces[f].Distance < Faces[best].Distance) best = f;
            var side = Faces[best];
            Vertex x = Vertices[side.A], y = Vertices[side.B], z = Vertices[side.C];
            // Where the origin falls on that side, seen as shares of its corners
            var at = side.Normal * side.Distance;
            var n = Vector3.Cross(y.W - x.W, z.W - x.W);
            float all = n.sqrMagnitude, wy = Vector3.Dot(Vector3.Cross(z.W - at, x.W - at), n) / all, wz = Vector3.Dot(Vector3.Cross(x.W - at, y.W - at), n) / all, wx = 1f - wy - wz;
            OnA = x.A * wx + y.A * wy + z.A * wz;
            OnB = x.B * wx + y.B * wy + z.B * wz;
            Normal = side.Normal;
            Distance = -side.Distance;
        }

        void Remove(int f)
        {
            var t = Faces[f];
            Toggle(t.A, t.B); Toggle(t.B, t.C); Toggle(t.C, t.A);
            Faces[f] = Faces[Faces.Count - 1];
            Faces.RemoveAt(Faces.Count - 1);
        }

        /// <summary> The face on the other side of an edge of the hole </summary>
        int Beyond((int, int) edge)
        {
            var (q, p) = edge;
            for (int f = 0; f < Faces.Count; f++)
            {
                var t = Faces[f];
                if (t.A == p && t.B == q || t.B == p && t.C == q || t.C == p && t.A == q) return f;
            }
            return -1;
        }

        void Toggle(int p, int q)
        {
            for (int i = 0; i < rim.Count; i++) if (rim[i].Item1 == q && rim[i].Item2 == p) { rim.RemoveAt(i); return; }
            rim.Add((p, q));
        }

        void Add(int p, int q, int r)
        {
            Vector3 x = Vertices[p].W, n = Vector3.Cross(Vertices[q].W - x, Vertices[r].W - x);
            float l = n.magnitude;
            // A sliver has no direction of its own; it is kept so the polytope stays closed, but never chosen
            if (l < 1e-12f) { Faces.Add(new Triangle { A = p, B = q, C = r, Normal = Vector3.zero, Distance = float.MaxValue }); return; }
            n /= l;
            Faces.Add(new Triangle { A = p, B = q, C = r, Normal = n, Distance = Vector3.Dot(n, x) });
        }

        /// <summary> From what GJK left to a tetrahedron with some volume </summary>
        bool Fill()
        {
            const float small = 1e-5f;
            if (Vertices.Count == 1) Try(Axes, v => (v.W - Vertices[0].W).magnitude);
            if (Vertices.Count == 2)
            {
                var e = (Vertices[1].W - Vertices[0].W).normalized;
                var ways = new Vector3[8];
                var u = Vector3.Cross(e, Mathf.Abs(e.x) < 0.7f ? Vector3.right : Vector3.up).normalized;
                var w = Vector3.Cross(e, u);
                for (int i = 0; i < 8; i++) ways[i] = u * Mathf.Cos(i * Mathf.PI / 4f) + w * Mathf.Sin(i * Mathf.PI / 4f);
                Try(ways, v => Vector3.Cross(e, v.W - Vertices[0].W).magnitude);
            }
            if (Vertices.Count == 3)
            {
                var n = Vector3.Cross(Vertices[1].W - Vertices[0].W, Vertices[2].W - Vertices[0].W).normalized;
                Try(new[] { n, -n }, v => Mathf.Abs(Vector3.Dot(n, v.W - Vertices[0].W)));
            }
            if (Vertices.Count < 4) return false;
            if (Vector3.Dot(Vector3.Cross(Vertices[1].W - Vertices[0].W, Vertices[2].W - Vertices[0].W), Vertices[3].W - Vertices[0].W) > 0f)
                (Vertices[1], Vertices[2]) = (Vertices[2], Vertices[1]);
            Add(0, 1, 2); Add(0, 3, 1); Add(1, 3, 2); Add(2, 3, 0);
            return true;

            void Try(Vector3[] ways, System.Func<Vertex, float> worth)
            {
                Vertex best = default;
                float most = small;
                foreach (var way in ways)
                {
                    var v = Support(way);
                    float w = worth(v);
                    if (w > most) { most = w; best = v; }
                }
                if (most > small) Vertices.Add(best);
            }
        }

        /// <summary> The difference of both has no volume, as with two crossed segments: any way out across it will do </summary>
        void Flat()
        {
            Vector3 n = Vector3.up;
            if (Vertices.Count >= 3) n = Vector3.Cross(Vertices[1].W - Vertices[0].W, Vertices[2].W - Vertices[0].W);
            else if (Vertices.Count == 2) n = Vector3.Cross(Vertices[1].W - Vertices[0].W, Mathf.Abs(Vertices[1].W.x - Vertices[0].W.x) < 0.5f ? Vector3.right : Vector3.up);
            n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            if (Vector3.Dot(n, b.Position - a.Position) < 0f) n = -n;
            Vector3 pa = Vector3.zero, pb = Vector3.zero;
            for (int i = 0; i < count; i++) { pa += s[i].A * weight[i]; pb += s[i].B * weight[i]; }
            OnA = pa; OnB = pb;
            Normal = n; Distance = 0f;
        }
    }
}
