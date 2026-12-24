// Miguel Rodríguez Gallego
using Unity.Mathematics;

namespace PhysicsSim.Mpm
{
    public enum Scenario { Hourglass, Snow, Jelly, Beach, Sandbox }

    /// <summary> What each scene starts with, in a box 10 wide and 10 high, and what moves in it </summary>
    public static class Scenarios
    {
        /// <summary> Colours of a material: indices into the palette of the renderer </summary>
        public const byte Raspberry = 0, Lime = 1, Mango = 2, Plum = 3, Snow = 4, Coal = 5, Carrot = 6, Sand = 8, Water = 14, Clay = 16;

        public static readonly float2 WheelAt = new float2(7.9f, 1.55f);
        public const float WheelRadius = 1.25f, WheelSpin = -1.6f;

        static uint Hash(float2 x) => math.hash(new int2(math.round(x * 4096f)));

        /// <summary> Grains of several shades; the others, one colour </summary>
        public static byte TintOf(Matter m, float2 x, byte jelly = Raspberry)
        {
            switch (m)
            {
                case Matter.Jelly: return jelly;
                case Matter.Snow: return Snow;
                case Matter.Sand: return (byte)(Sand + Hash(x) % 6);
                case Matter.Water: return (byte)(Water + Hash(x) % 2);
                default: return (byte)(Clay + (int)math.floor(x.y * 3f) % 3);
            }
        }

        /// <summary> Fills the points of a lattice that are inside a shape, given as a signed distance </summary>
        public static int Fill(Mpm sim, Matter m, float2 low, float2 high, System.Func<float2, float> shape, float2 v = default, int tint = -1)
        {
            int added = 0;
            float s = sim.Spacing;
            var first = math.ceil((low - 0.5f * s) / s);
            for (float j = first.y; (j + 0.5f) * s < high.y; j++)
            for (float i = first.x; (i + 0.5f) * s < high.x; i++)
            {
                var x = (new float2(i, j) + 0.5f) * s;
                if (shape != null && shape(x) > 0f) continue;
                // A hair of disorder, or grains keep the rows they were born in
                float loose = m == Matter.Sand ? 0.4f : m == Matter.Snow ? 0.3f : 0f;
                var jitter = (new float2(Hash(x) % 101, Hash(x.yx) % 101) / 100f - 0.5f) * (loose * s);
                if (sim.Add(m, x + jitter, v, tint >= 0 ? (byte)tint : TintOf(m, x))) added++;
            }
            return added;
        }

        public static int Box(Mpm sim, Matter m, float2 low, float2 high, float2 v = default, int tint = -1) => Fill(sim, m, low, high, null, v, tint);

        public static int Disc(Mpm sim, Matter m, float2 c, float r, float2 v = default, int tint = -1) =>
            Fill(sim, m, c - r, c + r, x => math.distance(x, c) - r, v, tint);

        static float Rounded(float2 p, float2 half, float corner)
        {
            var q = math.abs(p) - half + corner;
            return math.length(math.max(q, 0f)) + math.min(math.max(q.x, q.y), 0f) - corner;
        }

        static void Block(Mpm sim, float2 c, float side, float angle, byte tint, float2 v = default)
        {
            float cos = math.cos(angle), sin = math.sin(angle), half = side * 0.5f, reach = side * 0.75f;
            Fill(sim, Matter.Jelly, c - reach, c + reach, x =>
            {
                var d = x - c;
                return Rounded(new float2(cos * d.x + sin * d.y, cos * d.y - sin * d.x), half, side * 0.22f);
            }, v, tint);
        }

        /// <summary> A jelly bear: head, ears, body, arms and legs as one piece </summary>
        public static void Bear(Mpm sim, float2 c, byte tint)
        {
            static float Ball(float2 p, float x, float y, float r) => math.length(p - new float2(x, y)) - r;
            Fill(sim, Matter.Jelly, c - 1.3f, c + 1.6f, x =>
            {
                var p = x - c;
                var q = new float2(math.abs(p.x), p.y);
                float d = Ball(p, 0f, 0.72f, 0.5f);
                d = math.min(d, Ball(q, 0.4f, 1.12f, 0.22f));
                d = math.min(d, Ball(p, 0f, -0.05f, 0.62f));
                d = math.min(d, Ball(q, 0.62f, 0.1f, 0.27f));
                d = math.min(d, Ball(q, 0.42f, -0.6f, 0.33f));
                return d;
            }, default, tint);
        }

        public static void Snowball(Mpm sim, float2 at, float2 v, float r = 0.55f) => Disc(sim, Matter.Snow, at, r, v);

        static void Snowman(Mpm sim, float x, float floor)
        {
            Disc(sim, Matter.Snow, new float2(x, floor + 1.02f), 1.05f);
            Disc(sim, Matter.Snow, new float2(x, floor + 2.6f), 0.72f);
            var head = new float2(x, floor + 3.66f);
            Fill(sim, Matter.Snow, head - 0.52f, head + 0.52f, p => math.distance(p, head) - 0.5f);
            // Eyes, nose and buttons are the same snow, painted
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                if (p.Matter != Matter.Snow) continue;
                float eye = math.min(math.distance(p.X, head + new float2(-0.3f, 0.1f)), math.distance(p.X, head + new float2(0.02f, 0.14f)));
                float button = math.min(math.distance(p.X, new float2(x - 0.1f, floor + 2.82f)), math.distance(p.X, new float2(x - 0.1f, floor + 2.42f)));
                var n = p.X - (head + new float2(-0.14f, -0.1f));
                if (eye < 0.095f || button < 0.11f) p.Tint = Coal;
                else if (n.x < 0f && n.x > -0.55f && math.abs(n.y) < 0.11f * (1f + n.x / 0.55f) + 0.02f) p.Tint = Carrot;
                else continue;
                sim[i] = p;
            }
        }

        static void HourglassWalls(Mpm sim)
        {
            const float r = 0.14f;
            void Both(float2 a, float2 b)
            {
                sim.Wall(a, b, r);
                sim.Wall(new float2(10f - a.x, a.y), new float2(10f - b.x, b.y), r);
            }
            Both(new float2(2.1f, 9.55f), new float2(2.1f, 8.3f));
            Both(new float2(2.1f, 8.3f), new float2(4.55f, 5.35f));
            Both(new float2(4.55f, 5.35f), new float2(4.55f, 4.75f));
            Both(new float2(4.55f, 4.75f), new float2(2.1f, 1.8f));
            Both(new float2(2.1f, 1.8f), new float2(2.1f, 0.55f));
            sim.Wall(new float2(2.1f, 0.55f), new float2(7.9f, 0.55f), r);
            sim.Wall(new float2(2.1f, 9.55f), new float2(7.9f, 9.55f), r);
        }

        /// <summary> Turns everything over: the hourglass again </summary>
        public static void Flip(Mpm sim)
        {
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                p.X = sim.Layout.Size - p.X;
                p.V = -p.V;
                sim[i] = p;
            }
        }

        public static void Load(Mpm sim, Scenario scenario)
        {
            sim.Clear();
            switch (scenario)
            {
                case Scenario.Hourglass:
                    HourglassWalls(sim);
                    // Only between the two slopes: the half width of the glass at this height
                    Fill(sim, Matter.Sand, new float2(2.2f, 5.6f), new float2(7.8f, 9.25f),
                        x => math.abs(x.x - 5f) - (math.lerp(0.45f, 2.9f, math.saturate((x.y - 5.35f) / 2.95f)) - 0.22f));
                    break;

                case Scenario.Snow:
                    sim.Wall(new float2(9.75f, 0f), new float2(9.75f, 4.6f), 0.22f);
                    Snowman(sim, 7f, 0f);
                    Box(sim, Matter.Snow, new float2(0.05f, 0f), new float2(3.4f, 0.55f));
                    Snowball(sim, new float2(1f, 3.1f), new float2(15f, 1.4f), 0.65f);
                    break;

                case Scenario.Jelly:
                    Block(sim, new float2(3.1f, 1.1f), 2f, 0f, Lime);
                    Block(sim, new float2(6.7f, 1f), 1.8f, 0.05f, Mango);
                    Block(sim, new float2(4.6f, 3.6f), 1.8f, 0.35f, Raspberry);
                    Block(sim, new float2(6.2f, 6f), 1.5f, -0.4f, Plum);
                    Disc(sim, Matter.Jelly, new float2(3.2f, 6.9f), 0.85f, default, Mango);
                    Block(sim, new float2(4.9f, 8.6f), 1.3f, 0.7f, Lime);
                    break;

                case Scenario.Beach:
                    // A dune on the left, a pool on the right behind a low stone, a wheel in the pool
                    sim.Wall(new float2(5.3f, 0f), new float2(5.3f, 1.55f), 0.2f);
                    Fill(sim, Matter.Sand, new float2(0f, 0f), new float2(5.15f, 3f), x => x.y - (0.7f + 1.9f * math.smoothstep(5.4f, 0.4f, x.x)));
                    Box(sim, Matter.Water, new float2(5.55f, 0f), new float2(10f, 1.7f));
                    Bear(sim, new float2(2.5f, 5.2f), Raspberry);
                    Disc(sim, Matter.Jelly, new float2(7.6f, 6.6f), 0.6f, default, Mango);
                    break;

                default:
                    Fill(sim, Matter.Sand, new float2(0f, 0f), new float2(3.8f, 2.2f), x => x.y - 2f * (1f - math.abs(x.x - 1.7f) / 2.1f));
                    Box(sim, Matter.Water, new float2(7f, 0f), new float2(10f, 1.3f));
                    sim.Wall(new float2(6.75f, 0f), new float2(6.75f, 1.5f), 0.18f);
                    sim.Wall(new float2(1.2f, 5.6f), new float2(3.8f, 4.7f), 0.16f);
                    Block(sim, new float2(5.2f, 1f), 1.5f, 0.1f, Plum);
                    Disc(sim, Matter.Clay, new float2(4.3f, 3.4f), 0.6f);
                    Snowball(sim, new float2(2.4f, 7f), default, 0.7f);
                    break;
            }
            Animate(sim, scenario, 0f);
        }

        /// <summary> Puts the moving things of a scene where they are at this time </summary>
        public static void Animate(Mpm sim, Scenario scenario, float time)
        {
            sim.ClearSolids();
            if (scenario == Scenario.Beach) Wheel(sim, time);
        }

        public static void Wheel(Mpm sim, float time)
        {
            for (int k = 0; k < 4; k++)
            {
                float a = WheelSpin * time + k * math.PI * 0.5f;
                var d = new float2(math.cos(a), math.sin(a));
                sim.AddSolid(new Capsule
                {
                    A = WheelAt + d * 0.2f, B = WheelAt + d * WheelRadius, Radius = 0.1f, Pivot = WheelAt, Spin = WheelSpin, Friction = 0.2f,
                });
            }
        }
    }
}
