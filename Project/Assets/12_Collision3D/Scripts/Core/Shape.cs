// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    /// <summary>
    ///     A convex solid: the hull of a few points, swollen by a radius. A ball is one point and a capsule is two. Its centre
    ///     of mass is the origin and its axes are the ones it can spin about without wobbling
    /// </summary>
    public sealed class Shape
    {
        public Vector3[] Points;
        /// <summary> Corners of each face, in the order that makes its cross product point outwards: clockwise from outside, as Unity draws them. Empty for balls and capsules </summary>
        public int[][] Faces = Array.Empty<int[]>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public float Radius;
        public float Volume;
        /// <summary> Moments of inertia about its axes, for a density of 1 </summary>
        public Vector3 Inertia;
        /// <summary> Distance from the centre to the farthest point </summary>
        public float Reach;

        public static Shape Ball(float r) => new Shape
        {
            Points = new[] { Vector3.zero }, Radius = r, Reach = r, Volume = 4f / 3f * Mathf.PI * r * r * r, Inertia = Vector3.one * (8f / 15f * Mathf.PI * Mathf.Pow(r, 5f)),
        };

        /// <summary> Along y; half is the distance from the centre to the middle of each round end </summary>
        public static Shape Capsule(float half, float r)
        {
            float tube = Mathf.PI * r * r * half * 2f, ends = 4f / 3f * Mathf.PI * r * r * r;
            float along = tube * r * r / 2f + ends * 0.4f * r * r;
            float across = tube * (r * r / 4f + half * half / 3f) + ends * (0.4f * r * r + half * half + 0.75f * half * r);
            return new Shape { Points = new[] { new Vector3(0f, -half, 0f), new Vector3(0f, half, 0f) }, Radius = r, Reach = half + r, Volume = tube + ends, Inertia = new Vector3(across, along, across) };
        }

        public static Shape Box(Vector3 size)
        {
            var points = new Vector3[8];
            for (int i = 0; i < 8; i++) points[i] = new Vector3((i & 1) == 0 ? -size.x : size.x, (i & 2) == 0 ? -size.y : size.y, (i & 4) == 0 ? -size.z : size.z) * 0.5f;
            return Hull(points);
        }

        /// <summary> The hull of any points, and where its centre and its axes were among them </summary>
        public static Shape Hull(IReadOnlyList<Vector3> points) => Hull(points, out _, out _);

        public static Shape Hull(IReadOnlyList<Vector3> points, out Vector3 centre, out Quaternion axes)
        {
            var shape = new Shape();
            var triangles = Wrap(points);
            shape.Merge(points, triangles);
            shape.Weigh(out centre, out axes);
            return shape;
        }

        /// <summary> The point farthest along a direction, without the radius </summary>
        public int Support(Vector3 way)
        {
            int best = 0;
            float most = float.MinValue;
            var p = Points;
            for (int i = 0; i < p.Length; i++)
            {
                float d = p[i].x * way.x + p[i].y * way.y + p[i].z * way.z;
                if (d > most) { most = d; best = i; }
            }
            return best;
        }

        // ───────────────────────────── Hull ─────────────────────────────

        /// <summary> Adds the points one by one: the faces a point can see are replaced by a cone from their rim to it </summary>
        static List<(int a, int b, int c)> Wrap(IReadOnlyList<Vector3> p)
        {
            int n = p.Count, i0 = 0, i1 = 0, i2 = -1, i3 = -1;
            for (int i = 1; i < n; i++) if (p[i].x < p[i0].x) i0 = i;
            float far = 0f;
            for (int i = 0; i < n; i++) if ((p[i] - p[i0]).sqrMagnitude > far) { far = (p[i] - p[i0]).sqrMagnitude; i1 = i; }
            float size = Mathf.Sqrt(far), best = 0f;
            for (int i = 0; i < n; i++) { float a = Vector3.Cross(p[i1] - p[i0], p[i] - p[i0]).magnitude; if (a > best) { best = a; i2 = i; } }
            if (i2 < 0 || best < 1e-6f * size * size) throw new ArgumentException("The points are in a line");
            var normal = Vector3.Cross(p[i1] - p[i0], p[i2] - p[i0]).normalized;
            best = 0f;
            for (int i = 0; i < n; i++) { float d = Mathf.Abs(Vector3.Dot(normal, p[i] - p[i0])); if (d > best) { best = d; i3 = i; } }
            if (i3 < 0 || best < 1e-5f * size) throw new ArgumentException("The points are in a plane");
            if (Vector3.Dot(normal, p[i3] - p[i0]) > 0f) (i1, i2) = (i2, i1);
            var faces = new List<(int a, int b, int c)> { (i0, i1, i2), (i0, i3, i1), (i1, i3, i2), (i2, i3, i0) };
            float skin = 1e-5f * size;
            var rim = new List<(int, int)>();
            for (int i = 0; i < n; i++)
            {
                if (i == i0 || i == i1 || i == i2 || i == i3) continue;
                rim.Clear();
                for (int f = faces.Count - 1; f >= 0; f--)
                {
                    var (a, b, c) = faces[f];
                    if (Vector3.Dot(Vector3.Cross(p[b] - p[a], p[c] - p[a]).normalized, p[i] - p[a]) <= skin) continue;
                    foreach (var e in new[] { (a, b), (b, c), (c, a) }) if (!rim.Remove((e.Item2, e.Item1))) rim.Add(e);
                    faces.RemoveAt(f);
                }
                foreach (var (a, b) in rim) faces.Add((a, b, i));
            }
            return faces;
        }

        /// <summary> Triangles in one plane become one face, and points that are no corner of any are dropped </summary>
        void Merge(IReadOnlyList<Vector3> p, List<(int a, int b, int c)> triangles)
        {
            var normals = new List<Vector3>();
            var groups = new List<List<(int, int)>>();
            // The biggest first, as their normals are the exact ones
            triangles.Sort((s, t) => Area(p, t).CompareTo(Area(p, s)));
            foreach (var (a, b, c) in triangles)
            {
                var n = Vector3.Cross(p[b] - p[a], p[c] - p[a]).normalized;
                int g = normals.FindIndex(m => Vector3.Dot(m, n) > 0.9999f);
                if (g < 0) { g = normals.Count; normals.Add(n); groups.Add(new List<(int, int)>()); }
                foreach (var e in new[] { (a, b), (b, c), (c, a) }) if (!groups[g].Remove((e.Item2, e.Item1))) groups[g].Add(e);
            }
            var index = new Dictionary<int, int>();
            var points = new List<Vector3>();
            Faces = new int[groups.Count][];
            for (int g = 0; g < groups.Count; g++)
            {
                var loop = new List<int>();
                int at = groups[g][0].Item1, start = at;
                do
                {
                    int next = groups[g].Find(e => e.Item1 == at).Item2, before = groups[g].Find(e => e.Item2 == at).Item1;
                    // A corner in the middle of a straight side is not a corner
                    if (Vector3.Cross((p[at] - p[before]).normalized, (p[next] - p[at]).normalized).sqrMagnitude > 1e-8f)
                    {
                        if (!index.TryGetValue(at, out int i)) { index[at] = i = points.Count; points.Add(p[at]); }
                        loop.Add(i);
                    }
                    at = next;
                } while (at != start && loop.Count < 200);
                Faces[g] = loop.ToArray();
            }
            Points = points.ToArray();
            Normals = normals.ToArray();
        }

        static float Area(IReadOnlyList<Vector3> p, (int a, int b, int c) t) => Vector3.Cross(p[t.b] - p[t.a], p[t.c] - p[t.a]).magnitude;

        /// <summary> Volume, centre and inertia, adding up the tetrahedra from the origin to each face </summary>
        void Weigh(out Vector3 centre, out Quaternion axes)
        {
            double volume = 0, cx = 0, cy = 0, cz = 0;
            var s = new double[3, 3];
            foreach (var face in Faces)
                for (int k = 2; k < face.Length; k++)
                {
                    Vector3 a = Points[face[0]], b = Points[face[k - 1]], c = Points[face[k]], sum = a + b + c;
                    double v = Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
                    volume += v;
                    cx += v * sum.x / 4; cy += v * sum.y / 4; cz += v * sum.z / 4;
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) s[i, j] += v / 20.0 * (a[i] * (double)a[j] + b[i] * (double)b[j] + c[i] * (double)c[j] + sum[i] * (double)sum[j]);
                }
            Volume = (float)volume;
            double[] m = { cx / volume, cy / volume, cz / volume };
            centre = new Vector3((float)m[0], (float)m[1], (float)m[2]);
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) s[i, j] -= volume * m[i] * m[j];
            var turn = Diagonal(s);
            // The columns of the turn are its axes; they have to be right-handed
            Vector3 x = new Vector3((float)turn[0, 0], (float)turn[1, 0], (float)turn[2, 0]), y = new Vector3((float)turn[0, 1], (float)turn[1, 1], (float)turn[2, 1]);
            Vector3 z = Vector3.Cross(x, y);
            Inertia = new Vector3((float)(s[1, 1] + s[2, 2]), (float)(s[0, 0] + s[2, 2]), (float)(s[0, 0] + s[1, 1]));
            axes = Turn.FromAxes(x, y, z);
            for (int i = 0; i < Points.Length; i++)
            {
                var p = Points[i] - centre;
                Points[i] = new Vector3(Vector3.Dot(p, x), Vector3.Dot(p, y), Vector3.Dot(p, z));
                Reach = Mathf.Max(Reach, Points[i].magnitude);
            }
            for (int i = 0; i < Normals.Length; i++) Normals[i] = new Vector3(Vector3.Dot(Normals[i], x), Vector3.Dot(Normals[i], y), Vector3.Dot(Normals[i], z));
        }

        /// <summary> Jacobi: turns the matrix until only its diagonal is left, and returns the turn </summary>
        static double[,] Diagonal(double[,] a)
        {
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            double size = Math.Abs(a[0, 0]) + Math.Abs(a[1, 1]) + Math.Abs(a[2, 2]);
            for (int sweep = 0; sweep < 30; sweep++)
            {
                double off = 0;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        off += Math.Abs(a[p, q]);
                        if (Math.Abs(a[p, q]) < 1e-6 * size) continue;
                        double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]), t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                        if (theta == 0) t = 1;
                        double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                        for (int k = 0; k < 3; k++) { double x = a[k, p], y = a[k, q]; a[k, p] = c * x - s * y; a[k, q] = s * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = a[p, k], y = a[q, k]; a[p, k] = c * x - s * y; a[q, k] = s * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = v[k, p], y = v[k, q]; v[k, p] = c * x - s * y; v[k, q] = s * x + c * y; }
                    }
                if (off < 1e-6 * size) break;
            }
            return v;
        }
    }

    /// <summary> What is needed of quaternions, without calling the engine </summary>
    public static class Turn
    {
        public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
        {
            float trace = x.x + y.y + z.z;
            Quaternion q;
            if (trace > 0f) { float s = Mathf.Sqrt(trace + 1f) * 2f; q = new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s / 4f); }
            else if (x.x > y.y && x.x > z.z) { float s = Mathf.Sqrt(1f + x.x - y.y - z.z) * 2f; q = new Quaternion(s / 4f, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
            else if (y.y > z.z) { float s = Mathf.Sqrt(1f + y.y - x.x - z.z) * 2f; q = new Quaternion((y.x + x.y) / s, s / 4f, (z.y + y.z) / s, (z.x - x.z) / s); }
            else { float s = Mathf.Sqrt(1f + z.z - x.x - y.y) * 2f; q = new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, s / 4f, (x.y - y.x) / s); }
            return Unit(q);
        }

        /// <summary> Radians about a unit axis </summary>
        public static Quaternion About(Vector3 axis, float angle)
        {
            float s = Mathf.Sin(angle / 2f);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(angle / 2f));
        }

        public static Quaternion Unit(Quaternion q)
        {
            float l = 1f / Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x * l, q.y * l, q.z * l, q.w * l);
        }

        public static Quaternion Back(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        /// <summary> Turned at a velocity for a time </summary>
        public static Quaternion Spin(Quaternion q, Vector3 w, float dt)
        {
            var d = new Quaternion(w.x, w.y, w.z, 0f) * q;
            float h = dt / 2f;
            return Unit(new Quaternion(q.x + d.x * h, q.y + d.y * h, q.z + d.z * h, q.w + d.w * h));
        }
    }
}
