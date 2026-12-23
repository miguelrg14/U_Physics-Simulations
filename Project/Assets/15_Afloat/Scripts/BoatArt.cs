// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    public enum Kind { Fishing, Dinghy, Barge, Box, Log, Crate, Buoy }

    /// <summary> What a boat looks like: a few meshes in hull coordinates, made by code </summary>
    public sealed class BoatArt
    {
        public Mesh Port, Starboard, Deck, Fittings, Boom, Jib, Mainsail, Rudder, Board, Crew;
        public Color Tint = Color.white;

        static Color Paint(float r, float g, float b) => new Color(r, g, b, 1f);
        static Color Fixed(float r, float g, float b) => new Color(r, g, b, 0.5f);
        static readonly Color White = Fixed(0.9f, 0.9f, 0.86f), Wood = Fixed(0.66f, 0.47f, 0.29f), Dark = Fixed(0.34f, 0.23f, 0.15f),
            Black = Fixed(0.09f, 0.09f, 0.1f), Steel = Fixed(0.55f, 0.58f, 0.62f), Glass = Fixed(0.09f, 0.17f, 0.24f), Red = Fixed(0.78f, 0.13f, 0.09f),
            Orange = Fixed(0.95f, 0.45f, 0.08f), Rust = Fixed(0.55f, 0.2f, 0.12f);

        static Mesh Make(System.Action<Maker> what) { var m = new Maker(); what(m); return m.Build(); }

        public void Destroy()
        {
            foreach (var m in new[] { Port, Starboard, Deck, Fittings, Boom, Jib, Mainsail, Rudder, Board, Crew }) if (m != null) Object.Destroy(m);
        }

        /// <summary> Planked sides: antifouling under the water line, a white stripe on it, paint above </summary>
        static Mesh Side(Lines l, float side, float draught, Color under, float rail, Color inside)
        {
            return Make(m =>
            {
                const int along = 44;
                float[] bands = { 0f, draught + 0.03f, draught + 0.11f, 9f };
                Color[] colours = { under, White, Paint(1f, 1f, 1f) };
                for (int band = 0; band < 3; band++)
                {
                    int rows = band == 0 ? 10 : band == 1 ? 1 : 7; int b = band;
                    Vector3 At(int i, int j)
                    {
                        float s = -1f + 2f * i / along, low = l.Keel(s), high = l.Deck(s);
                        float a = b == 0 ? low : Mathf.Clamp(bands[b], low, high), c = Mathf.Clamp(bands[b + 1], low, high);
                        float t = j / (float)rows; if (b == 0) t *= t;
                        float f = Mathf.Clamp01((Mathf.Lerp(a, c, t) - low) / (high - low));
                        return l.Skin(s, f, side);
                    }
                    m.Grid(along, rows, At, (i, j) => colours[b], (i, j) => { var p = At(i, j); return new Vector2(p.z, p.y / 0.15f + 4f); }, side < 0f);
                }
                // Transom and stem
                for (int end = -1; end <= 1; end += 2)
                {
                    float s = end, low = l.Keel(s), high = l.Deck(s);
                    for (int j = 0; j < 12; j++)
                    {
                        float fa = j / 12f, fb = (j + 1) / 12f;
                        Vector3 a = l.Skin(s, fa, side), b = l.Skin(s, fb, side), a0 = new Vector3(0f, a.y, a.z), b0 = new Vector3(0f, b.y, b.z);
                        float y = (a.y + b.y) / 2f; var colour = y < draught + 0.03f ? under : y < draught + 0.11f ? White : Paint(1f, 1f, 1f);
                        m.Quad(a0, a, b, b0, colour, new Vector2(0f, a.y / 0.15f + 4f), new Vector2(a.x, a.y / 0.15f + 4f), new Vector2(b.x, b.y / 0.15f + 4f), new Vector2(0f, b.y / 0.15f + 4f));
                    }
                }
                for (int i = 0; i < along; i++)
                {
                    float s = -1f + 2f * i / along, u = -1f + 2f * (i + 1) / along;
                    Vector3 a = l.Skin(s, 1f, side), b = l.Skin(u, 1f, side);
                    if (rail > 0.05f)
                    {
                        // Bulwark, outside painted and inside another colour, with its capping
                        Vector3 up = Vector3.up * rail, in_ = Vector3.right * (-side * 0.07f);
                        m.Quad(a, b, b + up, a + up, Paint(1f, 1f, 1f), new Vector2(a.z, 2f), new Vector2(b.z, 2f), new Vector2(b.z, 2f + rail / 0.15f), new Vector2(a.z, 2f + rail / 0.15f));
                        m.Quad(a + in_, b + in_, b + up + in_, a + up + in_, inside);
                        m.Rod(a + up + in_ * 0.5f, b + up + in_ * 0.5f, 0.065f, Dark, -1f, 6, false);
                    }
                    // Rubbing strake
                    m.Rod(a + Vector3.down * 0.04f, b + Vector3.down * 0.04f, 0.045f, Dark, -1f, 6, false);
                }
            });
        }

        static Mesh Planks(Lines l, Color colour, float plank)
        {
            return Make(m =>
            {
                const int along = 44, across = 8;
                Vector3 At(int i, int j)
                {
                    float s = -1f + 2f * i / along, t = -1f + 2f * j / across;
                    return new Vector3(t * l.Half(s), l.Deck(s) + 0.002f + 0.04f * (1f - t * t), s * l.Length / 2f);
                }
                m.Grid(along, across, At, (i, j) => colour, (i, j) => { var p = At(i, j); return new Vector2(p.z, p.x / plank + 40f); }, true);
            });
        }

        public static BoatArt Of(Body body, Kind kind)
        {
            var art = new BoatArt(); var l = body.Lines; float draught = -body.Origin.y;
            switch (kind)
            {
                case Kind.Fishing: art.Fishing(l, draught); break;
                case Kind.Dinghy: art.Dinghy(l, draught); break;
                case Kind.Barge: art.Barge(l, draught); break;
                case Kind.Buoy:
                    float r = body.Hull.High.y;
                    art.Fittings = Make(m => { m.Ball(Vector3.zero, Vector3.one * r, Orange, 20, 14); m.Ring(Vector3.zero, Vector3.up, r, r * 0.09f, White); m.Rod(new Vector3(0f, r * 0.8f, 0f), new Vector3(0f, r * 3.4f, 0f), 0.025f, Black); m.Three(new Vector3(0f, r * 3.4f, 0f), new Vector3(0f, r * 2.7f, 0f), new Vector3(0.45f, r * 3.05f, 0f), Orange); });
                    break;
                case Kind.Crate: art.Fittings = Make(m => Crate(m, Vector3.zero, body.Hull.High * 2f)); break;
                case Kind.Box:
                    var h = body.Hull.High;
                    art.Fittings = Make(m =>
                    {
                        for (int axis = 0; axis < 3; axis++)
                            for (int s = -1; s <= 1; s += 2)
                            {
                                Vector3 o = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                                o[axis] = h[axis] * s; a[(axis + 1) % 3] = h[(axis + 1) % 3]; b[(axis + 2) % 3] = h[(axis + 2) % 3] * s;
                                Vector2 U(Vector3 p) => new Vector2(p.z + p.x, (p.y + p.x * 0.001f) / 0.2f + 8f);
                                m.Quad(o - a - b, o + a - b, o + a + b, o - a + b, Wood, U(o - a - b), U(o + a - b), U(o + a + b), U(o - a + b));
                            }
                    });
                    break;
                case Kind.Log:
                    var e = body.Hull.High;
                    art.Fittings = Make(m =>
                    {
                        m.Box(Vector3.zero, e * 2f, Dark);
                        for (int s = -1; s <= 1; s += 2) for (int k = 1; k <= 4; k++) m.Ring(new Vector3(0f, 0f, s * (e.z + 0.005f)), Vector3.forward, e.x * 0.2f * k, 0.012f, Wood);
                        for (int s = -1; s <= 1; s += 2) m.Box(new Vector3(0f, 0f, s * e.z * 0.8f), new Vector3(e.x * 2.04f, e.y * 2.04f, 0.09f), Black);
                    });
                    break;
            }
            return art;
        }

        static void Crate(Maker m, Vector3 at, Vector3 size)
        {
            m.Box(at, size * 0.94f, Wood);
            Vector3 h = size / 2f; float t = size.x * 0.08f;
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2)
                {
                    m.Box(at + new Vector3(a * (h.x - t / 2f), b * (h.y - t / 2f), 0f), new Vector3(t, t, size.z), Dark);
                    m.Box(at + new Vector3(a * (h.x - t / 2f), 0f, b * (h.z - t / 2f)), new Vector3(t, size.y, t), Dark);
                    m.Box(at + new Vector3(0f, a * (h.y - t / 2f), b * (h.z - t / 2f)), new Vector3(size.x, t, t), Dark);
                }
        }

        public static Mesh CrateMesh(Vector3 size) => Make(m => Crate(m, Vector3.zero, size));

        void Fishing(Lines l, float draught)
        {
            Tint = new Color(0.1f, 0.36f, 0.55f);
            Port = Side(l, -1f, draught, Rust, 0.34f, White); Starboard = Side(l, 1f, draught, Rust, 0.34f, White);
            Deck = Planks(l, Wood, 0.17f);
            Fittings = Make(m =>
            {
                float d = l.Depth;
                // Wheelhouse, aft of the middle
                var at = new Vector3(0f, d + 0.95f, -1.5f);
                m.Box(at, new Vector3(1.8f, 1.9f, 1.9f), White);
                m.Box(at + new Vector3(0f, 1.02f, 0.08f), new Vector3(2.15f, 0.14f, 2.35f), Red);
                for (int i = -1; i <= 1; i++) m.Box(at + new Vector3(i * 0.56f, 0.38f, 0.955f), new Vector3(0.46f, 0.55f, 0.02f), Glass);
                foreach (float x in new[] { -0.905f, 0.905f }) { m.Box(at + new Vector3(x, 0.38f, 0.35f), new Vector3(0.02f, 0.55f, 0.75f), Glass); m.Box(at + new Vector3(x, 0.38f, -0.5f), new Vector3(0.02f, 0.55f, 0.6f), Glass); }
                m.Box(at + new Vector3(-0.35f, -0.28f, -0.955f), new Vector3(0.66f, 1.32f, 0.02f), Dark);
                m.Ring(at + new Vector3(0.5f, -0.2f, -0.99f), Vector3.forward, 0.24f, 0.065f, Orange, White);
                // Funnel, mast and boom
                m.Rod(new Vector3(0.6f, d + 2f, -2.2f), new Vector3(0.6f, d + 2.75f, -2.35f), 0.15f, Black);
                m.Rod(new Vector3(0.6f, d + 2.4f, -2.27f), new Vector3(0.6f, d + 2.56f, -2.31f), 0.162f, Red);
                m.Rod(new Vector3(0f, d, 0.35f), new Vector3(0f, d + 4.1f, 0.35f), 0.075f, Dark, 0.05f);
                m.Rod(new Vector3(0f, d + 1.3f, 0.45f), new Vector3(0f, d + 2.6f, 2.9f), 0.045f, Dark);
                m.Rod(new Vector3(0f, d + 4.05f, 0.35f), new Vector3(0f, d + 2.6f, 2.9f), 0.012f, Black);
                m.Rod(new Vector3(0f, d + 4.05f, 0.35f), new Vector3(0f, d + 0.55f, 4.35f), 0.012f, Black);
                foreach (float x in new[] { -1.55f, 1.55f }) m.Rod(new Vector3(x, d + 0.3f, 0f), new Vector3(0f, d + 3.6f, 0.35f), 0.012f, Black);
                m.Three(new Vector3(0f, d + 4.1f, 0.35f), new Vector3(0f, d + 3.75f, 0.35f), new Vector3(0f, d + 3.93f, -0.25f), Red);
                m.Ball(new Vector3(-0.8f, d + 2.15f, -0.65f), Vector3.one * 0.07f, Red); m.Ball(new Vector3(0.8f, d + 2.15f, -0.65f), Vector3.one * 0.07f, Fixed(0.1f, 0.7f, 0.25f));
                // Net drum, hold, fish boxes, anchor
                m.Rod(new Vector3(-0.8f, d + 0.45f, -3.35f), new Vector3(0.8f, d + 0.45f, -3.35f), 0.3f, Fixed(0.16f, 0.4f, 0.32f), -1f, 14);
                foreach (float x in new[] { -0.86f, 0.86f }) m.Box(new Vector3(x, d + 0.3f, -3.35f), new Vector3(0.08f, 0.6f, 0.45f), Steel);
                m.Box(new Vector3(0f, d + 0.14f, 1.65f), new Vector3(1.5f, 0.22f, 1.4f), Dark); m.Box(new Vector3(0f, d + 0.27f, 1.65f), new Vector3(1.35f, 0.06f, 1.25f), Steel);
                m.Box(new Vector3(-0.85f, d + 0.16f, 0.3f), new Vector3(0.6f, 0.26f, 0.45f), Orange); m.Box(new Vector3(-0.85f, d + 0.43f, 0.3f), new Vector3(0.6f, 0.26f, 0.45f), Fixed(0.2f, 0.45f, 0.75f));
                m.Rod(new Vector3(0f, l.Deck(0.92f), 4.14f), new Vector3(0f, l.Deck(0.92f) + 0.55f, 4.18f), 0.06f, Black);
                // Tyres over the side
                foreach (float s in new[] { -0.45f, 0.05f, 0.45f }) foreach (float side in new[] { -1f, 1f }) m.Ring(new Vector3(side * (l.Half(s) + 0.07f), l.Deck(s) - 0.3f, s * l.Length / 2f), Vector3.right, 0.19f, 0.07f, Black);
                // Keel, skeg and screw
                m.Box(new Vector3(0f, 0.08f, -2.6f), new Vector3(0.09f, 0.42f, 2.6f), Rust);
                for (int i = 0; i < 3; i++) m.Box(new Vector3(0f, 0.15f, -4.12f) + Quaternion.Euler(0f, 0f, i * 120f) * Vector3.up * 0.17f, new Vector3(0.14f, 0.3f, 0.03f), Fixed(0.75f, 0.6f, 0.25f), Quaternion.Euler(0f, 30f, i * 120f));
            });
            Rudder = Make(m => m.Box(new Vector3(0f, 0.28f, -0.16f), new Vector3(0.07f, 0.75f, 0.55f), Rust));
        }

        void Dinghy(Lines l, float draught)
        {
            Tint = new Color(0.93f, 0.93f, 0.9f);
            Port = Side(l, -1f, draught, Red, 0f, White); Starboard = Side(l, 1f, draught, Red, 0f, White);
            Deck = Planks(l, Fixed(0.78f, 0.58f, 0.36f), 0.1f);
            Fittings = Make(m =>
            {
                float d = l.Depth;
                // Cockpit with its thwart and the case of the centreboard
                m.Box(new Vector3(0f, d + 0.045f, -0.65f), new Vector3(0.82f, 0.012f, 1.75f), Dark);
                foreach (float x in new[] { -0.47f, 0.47f }) m.Box(new Vector3(x, d + 0.085f, -0.65f), new Vector3(0.09f, 0.1f, 1.85f), Wood);
                foreach (float z in new[] { -1.55f, 0.25f }) m.Box(new Vector3(0f, d + 0.085f, z), new Vector3(1.03f, 0.1f, 0.09f), Wood);
                m.Box(new Vector3(0f, d + 0.12f, -0.2f), new Vector3(0.09f, 0.13f, 0.75f), White);
                float mast = 0.25f;
                m.Rod(new Vector3(0f, d, mast), new Vector3(0f, d + 5.4f, mast), 0.05f, Steel, 0.025f);
                m.Rod(new Vector3(0f, d + 4.6f, mast), new Vector3(0f, l.Deck(1f), l.Length / 2f - 0.05f), 0.007f, Black);
                foreach (float x in new[] { -0.7f, 0.7f }) m.Rod(new Vector3(0f, d + 4.5f, mast), new Vector3(x, d, mast - 0.15f), 0.007f, Black);
                m.Three(new Vector3(0f, d + 5.4f, mast), new Vector3(0f, d + 5.22f, mast), new Vector3(0f, d + 5.31f, mast - 0.3f), Red);
            });
            Rudder = Make(m => { m.Box(new Vector3(0f, -0.3f, -0.1f), new Vector3(0.03f, 0.75f, 0.24f), White); m.Box(new Vector3(0f, 0.3f, -0.05f), new Vector3(0.05f, 0.55f, 0.13f), Wood); m.Rod(new Vector3(0f, 0.55f, 0f), new Vector3(0f, 0.68f, 0.95f), 0.022f, Wood); });
            Board = Make(m => m.Box(new Vector3(0f, -0.32f, 0f), new Vector3(0.035f, 0.85f, 0.34f), White));
            Boom = Make(m => m.Rod(Vector3.zero, new Vector3(0f, 0f, -2.25f), 0.035f, Steel, 0.03f));
            Crew = Make(m =>
            {
                m.Ball(new Vector3(0f, 0.34f, 0f), new Vector3(0.17f, 0.3f, 0.14f), Orange);
                m.Ball(new Vector3(0f, 0.76f, 0f), Vector3.one * 0.13f, Fixed(0.85f, 0.62f, 0.48f));
                m.Ball(new Vector3(0f, 0.84f, 0f), new Vector3(0.135f, 0.09f, 0.135f), Fixed(0.15f, 0.22f, 0.4f));
                foreach (float x in new[] { -0.09f, 0.09f }) m.Rod(new Vector3(x, 0.1f, 0f), new Vector3(x, 0.04f, 0.45f), 0.07f, Fixed(0.12f, 0.16f, 0.24f));
                foreach (float x in new[] { -0.17f, 0.17f }) m.Rod(new Vector3(x, 0.52f, 0f), new Vector3(x * 0.7f, 0.25f, 0.3f), 0.045f, Orange);
            });
        }

        void Barge(Lines l, float draught)
        {
            Tint = new Color(0.16f, 0.17f, 0.2f);
            Port = Side(l, -1f, draught, Rust, 0.18f, Rust); Starboard = Side(l, 1f, draught, Rust, 0.18f, Rust);
            Deck = Planks(l, Fixed(0.45f, 0.4f, 0.33f), 0.3f);
            Fittings = Make(m =>
            {
                float d = l.Depth;
                for (int s = -1; s <= 1; s += 2)
                {
                    foreach (float z in new[] { -6.6f, 6.4f }) { m.Rod(new Vector3(s * 2.1f, d, z), new Vector3(s * 2.1f, d + 0.4f, z), 0.13f, Black); m.Ball(new Vector3(s * 2.1f, d + 0.42f, z), new Vector3(0.18f, 0.08f, 0.18f), Black); }
                    for (float z = -5f; z <= 5f; z += 2.5f) m.Ring(new Vector3(s * 3.07f, d - 0.35f, z), Vector3.right, 0.3f, 0.11f, Black);
                    // Lines that show where the hold is divided
                    foreach (float z in new[] { -3.6f, 0f, 3.6f }) m.Box(new Vector3(s * 1.5f, d + 0.052f, z), new Vector3(2.6f, 0.012f, 0.09f), Fixed(0.9f, 0.75f, 0.15f));
                }
                m.Box(new Vector3(0f, d + 0.5f, -7f), new Vector3(1.6f, 1f, 1.1f), White);
                m.Box(new Vector3(0f, d + 1.05f, -7f), new Vector3(1.85f, 0.12f, 1.35f), Red);
                m.Box(new Vector3(0f, d + 0.65f, -6.44f), new Vector3(1.1f, 0.4f, 0.02f), Glass);
            });
        }

        /// <summary> A sail with belly between mast and boom, rebuilt as the boom swings </summary>
        public static void Sail(Maker m, Vector3 tack, Vector3 head, Vector3 clew, Vector3 belly, Color colour, Color stripe)
        {
            const int up = 16, along = 10;
            Vector3 At(int i, int j)
            {
                float u = i / (float)along, v = j / (float)up;
                Vector3 luff = Vector3.Lerp(tack, head, v), leech = Vector3.Lerp(clew, head, v);
                // The leech bulges aft a little: the roach
                leech += (clew - tack).normalized * (0.16f * Mathf.Sin(Mathf.PI * v));
                return Vector3.Lerp(luff, leech, u) + belly * (Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.8f)) * Mathf.Sin(Mathf.PI * Mathf.Min(0.95f, v * 0.85f + 0.12f)) * (1f - v * 0.3f));
            }
            m.Grid(along, up, At, (i, j) => j == 11 || j == 12 ? stripe : colour);
        }
    }
}
