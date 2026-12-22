// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Vehicle
{
    /// <summary>
    ///     The car and its wheels, drawn by code. The body is a row of sections along its length, whose lower edge rises over
    ///     the wheels. Alpha says what takes the paint: 1 paint, 0.5 not, 0 brake lights.
    /// </summary>
    public sealed class MeshMaker
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();

        public int Point(Vector3 p, Vector3 normal, Color color, Vector2 at = default) { v.Add(p); n.Add(normal); c.Add(color); uv.Add(at); return v.Count - 1; }
        public void Triangle(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }

        public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color color)
        {
            Vector3 up = Vector3.Cross(b - a, e - a).normalized;
            int i = Point(a, up, color); Point(b, up, color); Point(d, up, color); Point(e, up, color);
            Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3);
        }

        public void Box(Vector3 centre, Vector3 size, Color color)
        {
            Vector3 h = size * 0.5f;
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 o = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                    o[axis] = h[axis] * s; a[(axis + 1) % 3] = h[(axis + 1) % 3]; b[(axis + 2) % 3] = h[(axis + 2) % 3] * s;
                    Quad(centre + o - a - b, centre + o + a - b, centre + o + a + b, centre + o - a + b, color);
                }
        }

        /// <summary> A skin over sections. Every strip along it has its own normals, smooth from one section to the next </summary>
        public void Skin(int sections, int points, Func<int, int, Vector3> at, Func<int, int, Color> color, bool mirror)
        {
            for (int side = 0; side < (mirror ? 2 : 1); side++)
            {
                Vector3 P(int i, int k) { var p = at(Mathf.Clamp(i, 0, sections - 1), k); if (side == 1) p.x = -p.x; return p; }
                for (int k = 0; k + 1 < points; k++)
                {
                    int first = v.Count;
                    for (int i = 0; i < sections; i++)
                    {
                        Vector3 normal = Vector3.Cross(P(i, k + 1) - P(i, k), P(i + 1, k) - P(i - 1, k) + P(i + 1, k + 1) - P(i - 1, k + 1));
                        normal = normal.sqrMagnitude < 1e-12f ? Vector3.up : normal.normalized * (side == 0 ? -1f : 1f);
                        Point(P(i, k), normal, color(i, k)); Point(P(i, k + 1), normal, color(i, k));
                    }
                    for (int i = 0; i + 1 < sections; i++) { int a = first + i * 2; Triangle(a, a + 1, a + 2); Triangle(a + 1, a + 3, a + 2); }
                }
            }
        }

        public void Disc(Vector3 centre, Vector3 axis, float inner, float outer, Color color, int around = 28, float from = 0f, float to = Mathf.PI * 2f)
        {
            int first = v.Count;
            for (int i = 0; i <= around; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)around);
                var d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                Point(centre + d * inner, axis, color); Point(centre + d * outer, axis, color);
            }
            for (int i = 0; i < around; i++) { int a = first + i * 2; Triangle(a, a + 1, a + 2); Triangle(a + 1, a + 3, a + 2); }
        }

        public void Tube(float x0, float x1, float r0, float r1, Color color, int around = 28)
        {
            int first = v.Count;
            for (int i = 0; i <= around; i++)
            {
                float a = i * Mathf.PI * 2f / around;
                var d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                Vector3 normal = new Vector3(-(r1 - r0) / Mathf.Max(1e-3f, x1 - x0), d.y, d.z).normalized;
                Point(d * r0 + Vector3.right * x0, normal, color); Point(d * r1 + Vector3.right * x1, normal, color);
            }
            for (int i = 0; i < around; i++) { int a = first + i * 2; Triangle(a, a + 1, a + 2); Triangle(a + 1, a + 3, a + 2); }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public static class CarMesh
    {
        static readonly Color Paint = Color.white, Glass = new Color(0.025f, 0.035f, 0.045f, 0.5f), Black = new Color(0.03f, 0.03f, 0.033f, 0.5f),
            Lamp = new Color(0.95f, 0.95f, 0.9f, 0.5f), Tail = new Color(0.35f, 0.012f, 0.01f, 0f), Rubber = new Color(0.028f, 0.028f, 0.03f, 0.5f), Rim = new Color(0.62f, 0.64f, 0.67f, 0.5f);

        const float Rear = -2.02f, Front = 2.12f, Axle = 1.275f, Arch = 0.395f, Hub = -0.17f;

        // Heights from the centre of mass, along the car
        static readonly AnimationCurve Belt = Curve((-2.02f, 0.3f), (-1.85f, 0.37f), (-1.3f, 0.36f), (-0.4f, 0.29f), (0.6f, 0.27f), (1.2f, 0.22f), (1.75f, 0.1f), (2.02f, -0.01f), (2.12f, -0.09f));
        static readonly AnimationCurve Roof = Curve((-1.95f, 0.36f), (-1.4f, 0.53f), (-0.75f, 0.7f), (-0.25f, 0.735f), (0.1f, 0.69f), (0.5f, 0.5f), (0.98f, 0.24f));
        static readonly AnimationCurve Wide = Curve((-2.02f, 0.72f), (-1.8f, 0.82f), (-1.275f, 0.885f), (-0.5f, 0.83f), (0.4f, 0.83f), (1.275f, 0.88f), (1.8f, 0.8f), (2.02f, 0.68f), (2.12f, 0.54f));

        static AnimationCurve Curve(params (float at, float value)[] keys)
        {
            var curve = new AnimationCurve();
            foreach (var (at, value) in keys) curve.AddKey(at, value);
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }

        static float Under(float z)
        {
            float sill = Mathf.Lerp(-0.33f, -0.24f, Mathf.InverseLerp(1.7f, Front, z)) + Mathf.Lerp(0.12f, 0f, Mathf.InverseLerp(Rear, -1.7f, z));
            foreach (float axle in new[] { -Axle, Axle })
            {
                float d = Mathf.Abs(z - axle);
                if (d < Arch) sill = Mathf.Max(sill, Hub + Mathf.Sqrt(Arch * Arch - d * d));
            }
            return sill;
        }

        public static Mesh Body()
        {
            var m = new MeshMaker();
            const int count = 104;
            float Z(int i) => Mathf.Lerp(Rear, Front, i / (count - 1f));
            Vector3 Shell(int i, int k)
            {
                float z = Z(i), w = Wide.Evaluate(z), low = Under(z), belt = Belt.Evaluate(z), high = belt - low;
                switch (k)
                {
                    case 0: return new Vector3(0f, low, z);
                    case 1: return new Vector3(w * 0.96f, low, z);
                    case 2: return new Vector3(w, low + Mathf.Min(0.1f, high * 0.3f), z);
                    case 3: return new Vector3(w * 0.985f, Mathf.Max(low + high * 0.5f, belt - 0.17f), z);
                    case 4: return new Vector3(w * 0.93f, belt - 0.035f, z);
                    case 5: return new Vector3(w * 0.82f, belt, z);
                    default: return new Vector3(0f, belt + 0.035f, z);
                }
            }
            m.Skin(count, 7, Shell, (i, k) => k == 0 || k == 1 && Mathf.Abs(Mathf.Abs(Z(i)) - Axle) > Arch ? Black : Paint, true);
            // The flat ends
            foreach (int i in new[] { 0, count - 1 })
                for (int k = 1; k < 6; k++)
                {
                    Vector3 a = Shell(i, k), b = Shell(i, k + 1);
                    m.Quad(a, b, new Vector3(-b.x, b.y, b.z), new Vector3(-a.x, a.y, a.z), k < 3 ? Black : Paint);
                }
            // Glass, with the roof on it
            const int cabin = 44;
            float C(int i) => Mathf.Lerp(-1.95f, 0.98f, i / (cabin - 1f));
            Vector3 House(int i, int k)
            {
                float z = C(i), belt = Belt.Evaluate(z) - 0.02f, top = Mathf.Max(belt + 0.002f, Roof.Evaluate(z)), h = Mathf.Clamp01((top - belt) / 0.4f), w = Wide.Evaluate(z) * 0.84f, in_ = Mathf.Lerp(w, 0.55f, h);
                switch (k)
                {
                    case 0: return new Vector3(w, belt, z);
                    case 1: return new Vector3(Mathf.Lerp(w, in_, 0.86f), Mathf.Lerp(belt, top, 0.86f), z);
                    case 2: return new Vector3(in_ * 0.93f, top, z);
                    default: return new Vector3(0f, top + 0.02f, z);
                }
            }
            bool Pillar(float z) => Mathf.Abs(z + 0.42f) < 0.05f || z < -1.32f;
            m.Skin(cabin, 4, House, (i, k) => k == 0 ? (Pillar(C(i)) ? Paint : Glass) : k == 1 ? Paint : C(i) > 0.12f || C(i) < -0.78f && C(i) > -1.6f ? Glass : Paint, true);

            foreach (int s in new[] { -1, 1 })
            {
                m.Box(new Vector3(s * 0.52f, 0.045f, 1.985f), new Vector3(0.3f, 0.075f, 0.12f), Lamp);
                m.Box(new Vector3(s * 0.53f, 0.225f, -2.0f), new Vector3(0.34f, 0.07f, 0.08f), Tail);
                m.Box(new Vector3(s * 0.88f, 0.36f, 0.52f), new Vector3(0.17f, 0.1f, 0.09f), Paint);
                m.Box(new Vector3(s * 0.62f, 0.5f, -1.86f), new Vector3(0.035f, 0.24f, 0.16f), Black);
                m.Box(new Vector3(s * 0.3f, -0.17f, -2.03f), new Vector3(0.11f, 0.07f, 0.1f), Rim);
            }
            m.Box(new Vector3(0f, 0.62f, -1.9f), new Vector3(1.5f, 0.03f, 0.28f), Paint);
            m.Box(new Vector3(0f, -0.2f, 2.06f), new Vector3(1.0f, 0.1f, 0.1f), Black);
            return m.Build("Car");
        }

        /// <summary> Its outer side looks to +x </summary>
        public static Mesh Wheel()
        {
            var m = new MeshMaker();
            const float r = Car.Radius, half = 0.105f;
            m.Tube(-half, half, r, r, Rubber);
            m.Tube(half, half + 0.012f, r, r - 0.03f, Rubber);
            m.Disc(Vector3.right * (half + 0.012f), Vector3.right, 0.235f, r - 0.03f, Rubber);
            m.Disc(Vector3.left * half, Vector3.left, 0f, r, Rubber);
            m.Tube(-half, half + 0.012f, 0.225f, 0.24f, Rim);
            m.Disc(Vector3.right * 0.02f, Vector3.right, 0f, 0.17f, new Color(0.3f, 0.3f, 0.31f, 0.5f)); // the brake disc
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 0.4f;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)), s = new Vector3(0f, -d.z, d.y), x = Vector3.right * (half - 0.005f);
                m.Quad(x + d * 0.03f - s * 0.04f, x + d * 0.03f + s * 0.04f, x + d * 0.24f + s * 0.022f, x + d * 0.24f - s * 0.022f, Rim);
            }
            m.Disc(Vector3.right * half, Vector3.right, 0f, 0.05f, Rim, 12);
            return m.Build("Wheel");
        }
    }

    /// <summary> What there is around: the ground, the road and the trees </summary>
    public static class Scenery
    {
        public static Mesh Ground(IGround ground, Rect area, float cellX, float cellZ, Func<float, float, Color> color)
        {
            var m = new MeshMaker();
            int w = Mathf.CeilToInt(area.width / cellX), h = Mathf.CeilToInt(area.height / cellZ);
            for (int j = 0; j <= h; j++)
                for (int i = 0; i <= w; i++)
                {
                    float x = area.xMin + area.width * i / w, z = area.yMin + area.height * j / h, y = ground.Height(x, z, out var normal, out _);
                    m.Point(new Vector3(x, y, z), normal, color(x, z), new Vector2(x, z));
                }
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++) { int a = j * (w + 1) + i, b = a + w + 1; m.Triangle(a, b, a + 1); m.Triangle(a + 1, b, b + 1); }
            return m.Build("Ground");
        }

        public static Mesh Road(Circuit road)
        {
            var m = new MeshMaker();
            const int across = 8;
            const float wide = Circuit.HalfWidth + Circuit.Kerb;
            int n = road.Count;
            for (int i = 0; i <= n; i++)
                for (int k = 0; k <= across; k++)
                {
                    float d = Mathf.Lerp(-wide, wide, k / (float)across);
                    Vector2 p = road.Middle[i % n] + road.Normal[i % n] * d;
                    float y = road.Height(p.x, p.y, out var normal, out _);
                    m.Point(new Vector3(p.x, y + 0.012f, p.y), normal, Color.white, new Vector2(d, i * road.Spacing));
                }
            for (int i = 0; i < n; i++)
                for (int k = 0; k < across; k++) { int a = i * (across + 1) + k, b = a + across + 1; m.Triangle(a, b, a + 1); m.Triangle(a + 1, b, b + 1); }
            return m.Build("Road");
        }

        /// <summary> The line, green where the car speeds up and red where it brakes </summary>
        public static Mesh Line(Circuit road, float half)
        {
            var m = new MeshMaker();
            int n = road.Count;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n;
                float change = (road.Pace[(k + 2) % n] - road.Pace[(k + n - 2) % n]) * road.Pace[k] / (4f * road.Spacing);
                Color c = change < 0f ? Color.Lerp(new Color(1f, 0.78f, 0.2f), new Color(1f, 0.16f, 0.1f), -change / 6f) : Color.Lerp(new Color(1f, 0.78f, 0.2f), new Color(0.2f, 0.9f, 0.35f), change / 2.5f);
                c = c.linear; c.a = 0.55f;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector2 p = road.Line[k] + road.Normal[k] * (half * s);
                    m.Point(new Vector3(p.x, Circuit.Hills(p.x, p.y) + (half > 0.5f ? 0.4f : 0.035f), p.y), Vector3.up, c);
                }
            }
            for (int i = 0; i < n; i++) { int a = i * 2; m.Triangle(a, a + 2, a + 1); m.Triangle(a + 1, a + 2, a + 3); }
            return m.Build("Line");
        }

        public static Mesh Trees(Circuit road, Rect area, int seed)
        {
            var m = new MeshMaker();
            var random = new System.Random(seed);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            for (int tries = 0, made = 0; tries < 6000 && made < 420; tries++)
            {
                float x = R(area.xMin, area.xMax), z = R(area.yMin, area.yMax);
                float d = float.MaxValue;
                foreach (var p in road.Middle) d = Mathf.Min(d, (p - new Vector2(x, z)).sqrMagnitude);
                if (d < 17f * 17f || Mathf.PerlinNoise(x * 0.025f + 40f, z * 0.025f + 9f) < 0.42f) continue;
                made++;
                Vector3 o = new Vector3(x, Circuit.Hills(x, z) - 0.1f, z);
                float tall = R(5f, 10f), wide = tall * R(0.2f, 0.27f), turn = R(0f, 6f);
                Color leaf = Color.Lerp(new Color(0.05f, 0.13f, 0.045f), new Color(0.14f, 0.2f, 0.05f), R(0f, 1f)); leaf.a = 0.5f;
                Cone(m, o, 0.16f, 0.12f, tall * 0.25f, new Color(0.13f, 0.085f, 0.05f, 0.5f), turn, 6);
                for (int k = 0; k < 3; k++)
                    Cone(m, o + Vector3.up * tall * (0.14f + 0.24f * k), wide * (1f - 0.24f * k), 0.02f, tall * 0.38f, leaf * (1f + 0.16f * k), turn + k, 9);
            }
            return m.Build("Trees");
        }

        public static void Cone(MeshMaker m, Vector3 o, float low, float high, float tall, Color color, float turn, int around)
        {
            color.a = 0.5f;
            int first = -1;
            for (int i = 0; i <= around; i++)
            {
                float a = turn + i * Mathf.PI * 2f / around;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 normal = new Vector3(d.x, (low - high) / tall, d.z).normalized;
                int p = m.Point(o + d * low, normal, color * 0.75f + new Color(0f, 0f, 0f, 0.125f));
                m.Point(o + d * high + Vector3.up * tall, normal, color);
                if (first < 0) first = p;
            }
            for (int i = 0; i < around; i++) { int a = first + i * 2; m.Triangle(a, a + 1, a + 2); m.Triangle(a + 1, a + 3, a + 2); }
        }
    }

    /// <summary> Black marks left on the road: a ring of quads that forgets the oldest </summary>
    public sealed class SkidMarks
    {
        const int Most = 6000;
        public readonly Mesh Mesh = new Mesh { name = "Skid marks", hideFlags = HideFlags.HideAndDontSave };
        readonly Vector3[] v = new Vector3[Most * 4];
        readonly Color[] c = new Color[Most * 4];
        int next;
        bool dirty;

        public SkidMarks()
        {
            var t = new int[Most * 6];
            for (int i = 0; i < Most; i++) { int a = i * 4, b = i * 6; t[b] = a; t[b + 1] = a + 1; t[b + 2] = a + 2; t[b + 3] = a; t[b + 4] = a + 2; t[b + 5] = a + 3; }
            Mesh.MarkDynamic();
            Mesh.vertices = v; Mesh.colors = c; Mesh.triangles = t;
            Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        }

        public void Add(Vector3 a, Vector3 b, Vector3 side, float from, float to)
        {
            int k = next * 4;
            next = (next + 1) % Most;
            v[k] = a - side; v[k + 1] = a + side; v[k + 2] = b + side; v[k + 3] = b - side;
            c[k] = c[k + 1] = new Color(0.004f, 0.004f, 0.005f, from); c[k + 2] = c[k + 3] = new Color(0.004f, 0.004f, 0.005f, to);
            dirty = true;
        }

        public void Clear() { Array.Clear(v, 0, v.Length); dirty = true; }
        public void Upload() { if (!dirty) return; dirty = false; Mesh.SetVertices(v); Mesh.SetColors(c); Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f); }
    }
}
