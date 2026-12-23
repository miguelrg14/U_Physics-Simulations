// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> Builds meshes piece by piece. Colours are given as seen; alpha 1 takes the tint, 0.5 does not </summary>
    public sealed class Maker
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();
        static readonly Vector2 Plain = new Vector2(0f, -1f);

        public void Clear() { v.Clear(); n.Clear(); c.Clear(); uv.Clear(); t.Clear(); }

        public int Point(Vector3 p, Vector3 normal, Color color, Vector2? at = null)
        {
            var linear = color.linear; linear.a = color.a;
            v.Add(p); n.Add(normal); c.Add(linear); uv.Add(at ?? Plain); return v.Count - 1;
        }

        public void Triangle(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }

        public void Three(Vector3 a, Vector3 b, Vector3 d, Color color)
        {
            Vector3 up = Vector3.Cross(b - a, d - a).normalized;
            int i = Point(a, up, color); Point(b, up, color); Point(d, up, color); Triangle(i, i + 1, i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color color, Vector2? ua = null, Vector2? ub = null, Vector2? ud = null, Vector2? ue = null)
        {
            Vector3 up = Vector3.Cross(d - a, e - b).normalized;
            int i = Point(a, up, color, ua); Point(b, up, color, ub); Point(d, up, color, ud); Point(e, up, color, ue);
            Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3);
        }

        public void Box(Vector3 centre, Vector3 size, Color color, Quaternion? turn = null)
        {
            Vector3 h = size * 0.5f; var q = turn ?? Quaternion.identity;
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 o = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                    o[axis] = h[axis] * s; a[(axis + 1) % 3] = h[(axis + 1) % 3]; b[(axis + 2) % 3] = h[(axis + 2) % 3] * s;
                    Quad(centre + q * (o - a - b), centre + q * (o + a - b), centre + q * (o + a + b), centre + q * (o - a + b), color);
                }
        }

        /// <summary> A round bar from one point to another, thinner or thicker at the end </summary>
        public void Rod(Vector3 from, Vector3 to, float radius, Color color, float end = -1f, int sides = 8, bool caps = true)
        {
            if (end < 0f) end = radius;
            Vector3 way = (to - from).normalized, a = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(way, a);
            int first = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float turn = i * Mathf.PI * 2f / sides; Vector3 d = a * Mathf.Cos(turn) + b * Mathf.Sin(turn);
                Point(from + d * radius, d, color); Point(to + d * end, d, color);
            }
            for (int i = 0; i < sides; i++) { int k = first + i * 2; Triangle(k, k + 1, k + 2); Triangle(k + 1, k + 3, k + 2); }
            if (!caps) return;
            for (int i = 0; i < sides; i++)
            {
                float p = i * Mathf.PI * 2f / sides, q = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d = a * Mathf.Cos(p) + b * Mathf.Sin(p), e = a * Mathf.Cos(q) + b * Mathf.Sin(q);
                Three(from, from + e * radius, from + d * radius, color); Three(to, to + d * end, to + e * end, color);
            }
        }

        public void Ball(Vector3 centre, Vector3 size, Color color, int around = 14, int up = 10)
        {
            int first = v.Count;
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= around; i++)
                {
                    float a = Mathf.PI * j / up - Mathf.PI / 2f, b = 2f * Mathf.PI * i / around;
                    var d = new Vector3(Mathf.Cos(a) * Mathf.Sin(b), Mathf.Sin(a), Mathf.Cos(a) * Mathf.Cos(b));
                    Point(centre + Vector3.Scale(d, size), d, color);
                }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = first + j * (around + 1) + i, b = a + 1, d = a + around + 1, e = d + 1;
                    Triangle(a, b, e); Triangle(a, e, d);
                }
        }

        /// <summary> A ring lying across <paramref name="axis"/>: tyres and life belts </summary>
        public void Ring(Vector3 centre, Vector3 axis, float radius, float thick, Color color, Color? other = null)
        {
            Vector3 a = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(axis.normalized, a);
            const int n = 16;
            for (int i = 0; i < n; i++)
            {
                float p = i * Mathf.PI * 2f / n, q = (i + 1) * Mathf.PI * 2f / n;
                Rod(centre + (a * Mathf.Cos(p) + b * Mathf.Sin(p)) * radius, centre + (a * Mathf.Cos(q) + b * Mathf.Sin(q)) * radius, thick, other.HasValue && (i / 2) % 2 == 1 ? other.Value : color, -1f, 6, false);
            }
        }

        public void Grid(int nu, int nv, Func<int, int, Vector3> at, Func<int, int, Color> color, Func<int, int, Vector2> map = null, bool flip = false)
        {
            int first = v.Count;
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    Vector3 du = at(Mathf.Min(i + 1, nu), j) - at(Mathf.Max(i - 1, 0), j), dv = at(i, Mathf.Min(j + 1, nv)) - at(i, Mathf.Max(j - 1, 0));
                    Vector3 normal = Vector3.Cross(du, dv); normal = normal.sqrMagnitude < 1e-12f ? Vector3.up : normal.normalized * (flip ? -1f : 1f);
                    Point(at(i, j), normal, color(i, j), map?.Invoke(i, j));
                }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = first + j * (nu + 1) + i, b = a + 1, d = a + nu + 1, e = d + 1;
                    Triangle(a, b, e); Triangle(a, e, d);
                }
        }

        public Mesh Build(Mesh into = null)
        {
            var mesh = into;
            if (mesh == null) mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            mesh.Clear();
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
