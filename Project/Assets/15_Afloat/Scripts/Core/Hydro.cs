// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary>
    ///     The wet part of a triangle. The depth is linear across it, so the pressure ρ g d and its moment
    ///     are integrated exactly: ∫d dA = A Σd/3 and ∫r d dA = A/12 (Σd Σr + Σ d r)
    /// </summary>
    public struct Wet
    {
        public Vector3 Area, Centre, Force, Moment;
        public float Size;

        static readonly Vector3[] p = new Vector3[4];
        static readonly float[] d = new float[4];

        /// <summary> Cuts the triangle by depth 0. Points are relative to where moments are taken </summary>
        public static Wet Cut(Vector3 a, Vector3 b, Vector3 c, float da, float db, float dc)
        {
            var wet = new Wet();
            if (da <= 0f && db <= 0f && dc <= 0f) return wet;
            int n = 0;
            Edge(a, b, da, db, ref n); Edge(b, c, db, dc, ref n); Edge(c, a, dc, da, ref n);
            Vector3 centre = Vector3.zero;
            for (int i = 1; i + 1 < n; i++)
            {
                Vector3 area = Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]) * 0.5f;
                float size = area.magnitude, sum = d[0] + d[i] + d[i + 1];
                Vector3 r = p[0] + p[i] + p[i + 1], weighted = r * sum + p[0] * d[0] + p[i] * d[i] + p[i + 1] * d[i + 1];
                wet.Area += area; wet.Size += size; centre += r * (size / 3f);
                wet.Force -= area * (sum / 3f);
                wet.Moment -= Vector3.Cross(weighted, area) / 12f;
            }
            if (wet.Size > 1e-9f) wet.Centre = centre / wet.Size;
            wet.Force *= Sea.Density * Sea.G; wet.Moment *= Sea.Density * Sea.G;
            return wet;
        }

        static void Edge(Vector3 a, Vector3 b, float da, float db, ref int n)
        {
            if (da > 0f) { p[n] = a; d[n] = da; n++; }
            if (da > 0f != db > 0f) { p[n] = a + (b - a) * (da / (da - db)); d[n] = 0f; n++; }
        }
    }

    /// <summary> What is under a flat water line: volume, its centre and the shape of the water line </summary>
    public struct Displaced
    {
        public float Volume, WaterArea, InertiaRoll, InertiaPitch;
        public Vector3 Centre;

        static readonly Vector3[] p = new Vector3[4];

        /// <summary> <paramref name="points"/> in the world, water up to <paramref name="level"/> </summary>
        public static Displaced Under(Vector3[] points, int[] triangles, float level, bool plane = false)
        {
            Vector3 low = points[0], high = points[0];
            for (int i = 1; i < points.Length; i++) { var q = points[i]; low = new Vector3(Mathf.Min(low.x, q.x), 0f, Mathf.Min(low.z, q.z)); high = new Vector3(Mathf.Max(high.x, q.x), 0f, Mathf.Max(high.z, q.z)); }
            // Tetrahedra from a point on the water line: the lid on top adds nothing
            var o = new Vector3((low.x + high.x) / 2f, level, (low.z + high.z) / 2f);
            float six = 0f, area = 0f, mx = 0f, mz = 0f, xx = 0f, zz = 0f;
            Vector3 sum = Vector3.zero;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = points[triangles[t]] - o, b = points[triangles[t + 1]] - o, c = points[triangles[t + 2]] - o;
                if (a.y >= 0f && b.y >= 0f && c.y >= 0f) continue;
                int n = 0;
                Edge(a, b, ref n); Edge(b, c, ref n); Edge(c, a, ref n);
                for (int i = 1; i + 1 < n; i++)
                {
                    float v = Vector3.Dot(p[0], Vector3.Cross(p[i], p[i + 1]));
                    six += v; sum += (p[0] + p[i] + p[i + 1]) * v;
                    if (!plane) continue;
                    // ∮ f n_y over skin and lid is nil, so the lid is minus the skin
                    float lid = -Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]).y * 0.5f;
                    float x = p[0].x + p[i].x + p[i + 1].x, z = p[0].z + p[i].z + p[i + 1].z;
                    area += lid; mx += lid * x / 3f; mz += lid * z / 3f;
                    xx += lid / 12f * (x * x + p[0].x * p[0].x + p[i].x * p[i].x + p[i + 1].x * p[i + 1].x);
                    zz += lid / 12f * (z * z + p[0].z * p[0].z + p[i].z * p[i].z + p[i + 1].z * p[i + 1].z);
                }
            }
            var under = new Displaced { Volume = six / 6f, Centre = six > 1e-9f ? o + sum / (4f * six) : o };
            if (plane && area > 1e-6f)
            {
                under.WaterArea = area; under.InertiaRoll = xx - mx * mx / area; under.InertiaPitch = zz - mz * mz / area;
            }
            return under;
        }

        static void Edge(Vector3 a, Vector3 b, ref int n)
        {
            if (a.y < 0f) p[n++] = a;
            if (a.y < 0f != b.y < 0f) p[n++] = a + (b - a) * (a.y / (a.y - b.y));
        }
    }

    /// <summary> A boat held at an angle of heel and left to find its own draught </summary>
    public struct Heeled
    {
        /// <summary> Righting arm: how far to the side of the weight the water pushes </summary>
        public float Arm, Rise;
        public Vector3 Buoyancy;
        public Displaced Under;

        /// <summary> Heel in radians about the boat's own length; <paramref name="gravity"/> in the boat's frame </summary>
        public static Heeled At(Solid solid, Vector3 gravity, float volume, float heel, Vector3[] points = null)
        {
            points ??= new Vector3[solid.Points.Length];
            var turn = Quaternion.AngleAxis(-heel * Mathf.Rad2Deg, Vector3.forward);
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < points.Length; i++) { points[i] = turn * (solid.Points[i] - gravity); low = Mathf.Min(low, points[i].y); high = Mathf.Max(high, points[i].y); }
            float a = low, b = high;
            for (int i = 0; i < 26; i++)
            {
                float m = (a + b) / 2f;
                if (Displaced.Under(points, solid.Triangles, m).Volume < volume) a = m; else b = m;
            }
            var under = Displaced.Under(points, solid.Triangles, a, true);
            // Heeled to starboard (+x goes down), the boat rights itself when the water pushes up on that side
            return new Heeled { Arm = under.Centre.x, Rise = -a, Buoyancy = under.Centre, Under = under };
        }
    }
}
