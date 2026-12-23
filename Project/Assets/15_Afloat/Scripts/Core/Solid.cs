// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> A closed mesh of triangles, facing out </summary>
    public sealed class Solid
    {
        public readonly Vector3[] Points;
        public readonly int[] Triangles;
        public readonly float Volume;
        public readonly Vector3 Centre, Low, High;

        public Solid(Vector3[] points, int[] triangles)
        {
            Points = points; Triangles = triangles; Low = High = points[0];
            foreach (var p in points) { Low = new Vector3(Mathf.Min(Low.x, p.x), Mathf.Min(Low.y, p.y), Mathf.Min(Low.z, p.z)); High = new Vector3(Mathf.Max(High.x, p.x), Mathf.Max(High.y, p.y), Mathf.Max(High.z, p.z)); }
            Vector3 o = (Low + High) / 2f, sum = Vector3.zero; float six = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = points[triangles[i]] - o, b = points[triangles[i + 1]] - o, c = points[triangles[i + 2]] - o;
                float v = Vector3.Dot(a, Vector3.Cross(b, c));
                six += v; sum += (a + b + c) * v;
            }
            Volume = six / 6f; Centre = o + sum / (4f * six);
        }

        /// <summary> A box, its faces cut in pieces so that waves can bend the water line across it </summary>
        public static Solid Box(Vector3 size, Vector3 centre = default, int nx = 2, int ny = 2, int nz = 4)
        {
            var p = new List<Vector3>(); var t = new List<int>(); var n = new[] { nx, ny, nz };
            for (int axis = 0; axis < 3; axis++)
                for (int side = -1; side <= 1; side += 2)
                {
                    int u = (axis + 1) % 3, v = (axis + 2) % 3, first = p.Count;
                    for (int j = 0; j <= n[v]; j++)
                        for (int i = 0; i <= n[u]; i++)
                        {
                            Vector3 q = centre; q[axis] += side * size[axis] / 2f;
                            q[u] += (i / (float)n[u] - 0.5f) * size[u]; q[v] += (j / (float)n[v] - 0.5f) * size[v];
                            p.Add(q);
                        }
                    for (int j = 0; j < n[v]; j++)
                        for (int i = 0; i < n[u]; i++)
                        {
                            int a = first + j * (n[u] + 1) + i, b = a + 1, c = a + n[u] + 2, d = a + n[u] + 1;
                            if (side > 0) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
                            else { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
                        }
                }
            return new Solid(p.ToArray(), t.ToArray());
        }

        public static Solid Ball(float radius, int around = 32, int up = 24)
        {
            var p = new List<Vector3>(); var t = new List<int>();
            for (int j = 0; j <= up; j++)
                for (int i = 0; i < around; i++)
                {
                    float a = Mathf.PI * j / up - Mathf.PI / 2f, b = 2f * Mathf.PI * i / around;
                    p.Add(new Vector3(Mathf.Cos(a) * Mathf.Sin(b), Mathf.Sin(a), Mathf.Cos(a) * Mathf.Cos(b)) * radius);
                }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * around + i, b = j * around + (i + 1) % around, c = b + around, d = a + around;
                    t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d);
                }
            return new Solid(p.ToArray(), t.ToArray());
        }
    }

    /// <summary> The lines of a boat: how wide it is at each place along it and at each height </summary>
    public struct Lines
    {
        public float Length, Beam, Depth, Stern, BowPower, SternPower, Round, Sheer, Rocker;

        float Along(float s) => s > 0f ? 1f - Mathf.Pow(s, BowPower) : 1f - (1f - Stern) * Mathf.Pow(-s, SternPower);

        /// <summary> Half beam at deck level, s from -1 at the stern to 1 at the bow </summary>
        public float Half(float s) => Beam / 2f * Mathf.Max(0.015f, Along(s));
        public float Keel(float s) => Rocker * (s > 0f ? s * s * s * s : 0.5f * s * s * s * s);
        public float Deck(float s) => Depth + Sheer * s * s * (s > 0f ? 1f : 0.35f);

        /// <summary> Half beam at height y </summary>
        public float Width(float s, float y)
        {
            float low = Keel(s), f = Mathf.Clamp01((y - low) / (Deck(s) - low));
            return Half(s) * Mathf.Pow(f, Round);
        }

        /// <summary> Point of the skin: s along, f from the keel (0) to the deck (1), side -1 or 1 </summary>
        public Vector3 Skin(float s, float f, float side)
        {
            float low = Keel(s);
            return new Vector3(side * Half(s) * Mathf.Pow(f, Round), Mathf.Lerp(low, Deck(s), f), s * Length / 2f);
        }

        /// <summary> The closed solid between two places along the boat. Rows are closer near the keel, where it turns </summary>
        public Solid Make(float from = -1f, float to = 1f, int stations = 18, int rows = 5, float shrink = 1f)
        {
            int ring = rows * 2 + 1;
            var p = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i <= stations; i++)
            {
                float s = Mathf.Lerp(from, to, i / (float)stations);
                for (int k = 0; k < ring; k++)
                {
                    // Down the left side from the deck to the keel and up the right one
                    int j = k <= rows ? rows - k : k - rows; float side = k < rows ? -1f : 1f, f = j / (float)rows;
                    var q = Skin(s, f * f, side);
                    if (k == rows) q.x = 0f;
                    q.x *= shrink;
                    p.Add(q);
                }
            }
            for (int i = 0; i < stations; i++)
                for (int k = 0; k < ring; k++)
                {
                    int a = i * ring + k, b = i * ring + (k + 1) % ring, c = b + ring, d = a + ring;
                    t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d);
                }
            for (int end = 0; end < 2; end++)
            {
                int first = end * stations * ring, middle = p.Count; Vector3 sum = Vector3.zero;
                for (int k = 0; k < ring; k++) sum += p[first + k];
                p.Add(sum / ring);
                for (int k = 0; k < ring; k++)
                {
                    int a = first + k, b = first + (k + 1) % ring;
                    t.Add(middle); t.Add(end == 0 ? b : a); t.Add(end == 0 ? a : b);
                }
            }
            var made = new Solid(p.ToArray(), t.ToArray());
            if (made.Volume < 0f)
            {
                for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                made = new Solid(p.ToArray(), t.ToArray());
            }
            return made;
        }
    }
}
