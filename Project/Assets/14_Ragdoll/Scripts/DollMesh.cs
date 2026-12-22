// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Ragdoll
{
    /// <summary> The pieces of a crash test dummy, each one turned around its axis like a vase </summary>
    public static class DollMesh
    {
        struct Ring { public float Y, X, Z, Ahead; public Ring(float y, float x, float z, float ahead = 0f) { Y = y; X = x; Z = z; Ahead = ahead; } }

        static readonly Color Skin = Color.white, Dark = new Color(0.16f, 0.17f, 0.2f), Pale = new Color(0.92f, 0.92f, 0.9f);

        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Color> c = new List<Color>();
            readonly List<int> t = new List<int>();

            /// <summary> Rings from top to bottom. Square: 2 is an ellipse, more has flatter sides </summary>
            public void Turned(Color color, float square, Vector3 at, params Ring[] rings)
            {
                const int around = 28; const int fine = 5; int first = v.Count;
                var all = new List<Ring>();
                for (int i = 0; i < rings.Length - 1; i++)
                    for (int k = 0; k < fine; k++)
                    {
                        Ring a = rings[Mathf.Max(0, i - 1)], b = rings[i], d = rings[i + 1], e = rings[Mathf.Min(rings.Length - 1, i + 2)]; float s = k / (float)fine;
                        all.Add(new Ring(Mathf.Lerp(b.Y, d.Y, s), Mathf.Max(0f, Curve(a.X, b.X, d.X, e.X, s)), Mathf.Max(0f, Curve(a.Z, b.Z, d.Z, e.Z, s)), Curve(a.Ahead, b.Ahead, d.Ahead, e.Ahead, s)));
                    }
                all.Add(rings[rings.Length - 1]);
                Vector3 Point(int r, int i)
                {
                    float a = i * Mathf.PI * 2f / around, x = Mathf.Cos(a), z = Mathf.Sin(a), p = 2f / square; var g = all[Mathf.Clamp(r, 0, all.Count - 1)];
                    return new Vector3(Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), p) * g.X, g.Y, Mathf.Sign(z) * Mathf.Pow(Mathf.Abs(z), p) * g.Z + g.Ahead);
                }
                for (int r = 0; r < all.Count; r++)
                    for (int i = 0; i <= around; i++)
                    {
                        Vector3 along = Point(r + 1, i) - Point(r - 1, i), side = Point(r, i + 1) - Point(r, i - 1), normal = Vector3.Cross(along, side);
                        if (normal.sqrMagnitude < 1e-12f) normal = r == 0 ? Vector3.up : Vector3.down;
                        v.Add(at + Point(r, i)); n.Add(normal.normalized); c.Add(color);
                    }
                for (int r = 0; r < all.Count - 1; r++)
                    for (int i = 0; i < around; i++)
                    {
                        int a = first + r * (around + 1) + i, b = a + around + 1;
                        t.Add(a); t.Add(a + 1); t.Add(b); t.Add(a + 1); t.Add(b + 1); t.Add(b);
                    }
                // Lids
                for (int end = 0; end < 2; end++)
                {
                    int r = end == 0 ? 0 : all.Count - 1; if (all[r].X < 0.002f) continue;
                    int centre = v.Count; v.Add(at + new Vector3(0f, all[r].Y, all[r].Ahead)); n.Add(end == 0 ? Vector3.up : Vector3.down); c.Add(color);
                    for (int i = 0; i <= around; i++) { v.Add(at + Point(r, i)); n.Add(end == 0 ? Vector3.up : Vector3.down); c.Add(color); }
                    for (int i = 0; i < around; i++) { t.Add(centre); t.Add(centre + 1 + (end == 0 ? i + 1 : i)); t.Add(centre + 1 + (end == 0 ? i : i + 1)); }
                }
            }

            static float Curve(float a, float b, float c, float d, float t) => b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));

            public void Ball(Color color, Vector3 at, float r) => Turned(color, 2f, at, new Ring(r, 0f, 0f), new Ring(r * 0.86f, r * 0.51f, r * 0.51f), new Ring(r * 0.5f, r * 0.866f, r * 0.866f), new Ring(0f, r, r), new Ring(-r * 0.5f, r * 0.866f, r * 0.866f), new Ring(-r * 0.86f, r * 0.51f, r * 0.51f), new Ring(-r, 0f, 0f));

            /// <summary> The mark of the crash tests: four quarters in black and yellow, for the camera to follow </summary>
            public void Mark(Vector3 at, Vector3 way, float r)
            {
                Vector3 up = Mathf.Abs(way.y) > 0.9f ? Vector3.forward : Vector3.up, side = Vector3.Cross(up, way).normalized; up = Vector3.Cross(way, side);
                for (int q = 0; q < 4; q++)
                {
                    int first = v.Count; var color = q % 2 == 0 ? new Color(0.05f, 0.05f, 0.06f) : new Color(1f, 0.93f, 0.7f);
                    v.Add(at); n.Add(way); c.Add(color);
                    for (int i = 0; i <= 8; i++) { float a = (q + i / 8f) * Mathf.PI / 2f; v.Add(at + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * r); n.Add(way); c.Add(color); }
                    for (int i = 1; i <= 8; i++) { t.Add(first); t.Add(first + i); t.Add(first + i + 1); t.Add(first); t.Add(first + i + 1); t.Add(first + i); }
                }
            }

            public Mesh Done()
            {
                var m = new Mesh { name = "Doll", hideFlags = HideFlags.HideAndDontSave };
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
                return m;
            }
        }

        /// <summary> One mesh for each part, about its centre of mass </summary>
        public static Mesh[] Make()
        {
            var made = new Mesh[13];
            var b = new Builder();
            b.Turned(Skin, 2.6f, Vector3.zero, new Ring(0.1f, 0.115f, 0.085f), new Ring(0.05f, 0.135f, 0.093f), new Ring(-0.03f, 0.15f, 0.1f), new Ring(-0.08f, 0.135f, 0.09f), new Ring(-0.115f, 0.075f, 0.06f));
            b.Turned(Dark, 2.6f, Vector3.zero, new Ring(0.135f, 0.1f, 0.075f), new Ring(0.095f, 0.112f, 0.083f));
            made[0] = b.Done(); b = new Builder();
            b.Turned(Dark, 2.3f, Vector3.zero, new Ring(0.265f, 0.048f, 0.05f), new Ring(0.19f, 0.06f, 0.06f));
            b.Turned(Skin, 2.6f, Vector3.zero, new Ring(0.215f, 0.07f, 0.055f), new Ring(0.185f, 0.15f, 0.085f), new Ring(0.12f, 0.18f, 0.108f, 0.005f), new Ring(0.02f, 0.165f, 0.112f, 0.01f), new Ring(-0.08f, 0.135f, 0.095f, 0.005f), new Ring(-0.16f, 0.115f, 0.085f));
            b.Turned(Dark, 2.6f, Vector3.zero, new Ring(-0.155f, 0.108f, 0.08f), new Ring(-0.2f, 0.103f, 0.077f));
            b.Mark(new Vector3(0f, 0.07f, 0.122f), Vector3.forward, 0.042f); b.Mark(new Vector3(0f, 0.07f, -0.108f), Vector3.back, 0.042f);
            made[1] = b.Done(); b = new Builder();
            b.Turned(Skin, 2.15f, Vector3.zero, new Ring(0.135f, 0f, 0f), new Ring(0.123f, 0.045f, 0.052f, -0.005f), new Ring(0.085f, 0.077f, 0.092f, -0.003f), new Ring(0.03f, 0.086f, 0.102f), new Ring(-0.03f, 0.08f, 0.096f, 0.004f), new Ring(-0.085f, 0.062f, 0.078f, 0.012f), new Ring(-0.12f, 0.04f, 0.05f, 0.012f), new Ring(-0.13f, 0f, 0f, 0.012f));
            b.Turned(Dark, 2f, new Vector3(0f, 0f, -0.01f), new Ring(-0.1f, 0.046f, 0.05f), new Ring(-0.165f, 0.046f, 0.05f));
            b.Ball(Dark, new Vector3(-0.032f, 0.012f, 0.088f), 0.013f); b.Ball(Dark, new Vector3(0.032f, 0.012f, 0.088f), 0.013f);
            b.Turned(Skin, 2f, new Vector3(0f, 0f, 0.1f), new Ring(0.005f, 0.004f, 0.004f), new Ring(-0.025f, 0.013f, 0.018f), new Ring(-0.035f, 0.003f, 0.004f));
            b.Mark(new Vector3(0.0875f, 0.03f, -0.005f), Vector3.right, 0.035f); b.Mark(new Vector3(-0.0875f, 0.03f, -0.005f), Vector3.left, 0.035f);
            made[2] = b.Done();
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f; int arm = s == 0 ? 3 : 5, leg = s == 0 ? 7 : 10;
                b = new Builder(); b.Ball(Dark, new Vector3(0f, 0.13f, 0f), 0.052f);
                b.Turned(Skin, 2f, Vector3.zero, new Ring(0.13f, 0.03f, 0.03f), new Ring(0.105f, 0.049f, 0.049f), new Ring(0.03f, 0.047f, 0.05f), new Ring(-0.07f, 0.037f, 0.039f), new Ring(-0.105f, 0.03f, 0.03f)); b.Ball(Dark, new Vector3(0f, -0.14f, 0f), 0.036f);
                made[arm] = b.Done(); b = new Builder();
                b.Turned(Skin, 2f, Vector3.zero, new Ring(0.13f, 0.028f, 0.028f), new Ring(0.09f, 0.038f, 0.04f), new Ring(0.02f, 0.034f, 0.036f), new Ring(-0.05f, 0.025f, 0.027f), new Ring(-0.065f, 0.02f, 0.022f));
                b.Turned(Dark, 2.4f, Vector3.zero, new Ring(-0.055f, 0.021f, 0.024f), new Ring(-0.09f, 0.022f, 0.036f), new Ring(-0.13f, 0.02f, 0.04f, 0.004f), new Ring(-0.165f, 0.015f, 0.028f, 0.008f), new Ring(-0.18f, 0.004f, 0.01f, 0.01f)); b.Turned(Dark, 2f, new Vector3(0f, 0f, 0.035f), new Ring(-0.085f, 0.009f, 0.011f), new Ring(-0.135f, 0.007f, 0.009f, 0.01f));
                made[arm + 1] = b.Done(); b = new Builder();
                b.Ball(Dark, new Vector3(0f, 0.19f, 0f), 0.062f);
                b.Turned(Skin, 2.1f, Vector3.zero, new Ring(0.2f, 0.045f, 0.05f), new Ring(0.16f, 0.076f, 0.082f), new Ring(0.05f, 0.075f, 0.083f, 0.004f), new Ring(-0.09f, 0.058f, 0.063f), new Ring(-0.165f, 0.046f, 0.05f), new Ring(-0.18f, 0.036f, 0.04f));
                made[leg] = b.Done(); b = new Builder();
                b.Ball(Dark, new Vector3(0f, 0.21f, 0.004f), 0.053f);
                b.Turned(Skin, 2.1f, Vector3.zero, new Ring(0.175f, 0.035f, 0.038f), new Ring(0.155f, 0.046f, 0.049f), new Ring(0.07f, 0.053f, 0.06f, -0.01f), new Ring(-0.06f, 0.038f, 0.042f, -0.004f), new Ring(-0.15f, 0.031f, 0.034f), new Ring(-0.165f, 0.026f, 0.028f)); b.Ball(Dark, new Vector3(0f, -0.2f, 0f), 0.038f);
                made[leg + 1] = b.Done(); b = new Builder();
                // The shoe
                b.Turned(Pale, 3f, new Vector3(0f, 0f, 0f), new Ring(-0.018f, 0.047f, 0.123f), new Ring(-0.0375f, 0.049f, 0.126f));
                b.Turned(Dark, 2.6f, new Vector3(0f, 0f, 0f), new Ring(0.052f, 0.028f, 0.034f, -0.05f), new Ring(0.038f, 0.036f, 0.058f, -0.04f), new Ring(0.012f, 0.043f, 0.098f, -0.014f), new Ring(-0.018f, 0.046f, 0.12f, 0f));
                made[leg + 2] = b.Done();
            }
            return made;
        }
    }
}
