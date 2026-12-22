// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    public enum Setting { Pile, Wall, Dominoes, Arch, Spin }

    /// <summary> Solids to play with, and the places to play </summary>
    public static class Solids
    {
        public static Shape Tetrahedron(float r) => Shape.Hull(new[] { new Vector3(r, r, r), new Vector3(r, -r, -r), new Vector3(-r, r, -r), new Vector3(-r, -r, r) });

        public static Shape Octahedron(float r) => Shape.Hull(new[] { Vector3.right * r, Vector3.left * r, Vector3.up * r, Vector3.down * r, Vector3.forward * r, Vector3.back * r });

        public static Shape Icosahedron(float r)
        {
            float g = 1.618034f, k = r / Mathf.Sqrt(1f + g * g);
            var p = new List<Vector3>();
            foreach (float s in new[] { -k, k }) foreach (float t in new[] { -g * k, g * k }) { p.Add(new Vector3(0f, s, t)); p.Add(new Vector3(s, t, 0f)); p.Add(new Vector3(t, 0f, s)); }
            return Shape.Hull(p);
        }

        public static Shape Dodecahedron(float r)
        {
            float g = 1.618034f, k = r / Mathf.Sqrt(3f);
            var p = new List<Vector3>();
            for (int i = 0; i < 8; i++) p.Add(new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1) * k);
            foreach (float s in new[] { -k / g, k / g }) foreach (float t in new[] { -g * k, g * k }) { p.Add(new Vector3(0f, s, t)); p.Add(new Vector3(s, t, 0f)); p.Add(new Vector3(t, 0f, s)); }
            return Shape.Hull(p);
        }

        public static Shape Prism(int sides, float bottom, float top, float height)
        {
            var p = new List<Vector3>();
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                p.Add(d * bottom - Vector3.up * height / 2f);
                if (top > 0f) p.Add(d * top + Vector3.up * height / 2f);
            }
            if (top <= 0f) p.Add(Vector3.up * height / 2f);
            return Shape.Hull(p);
        }

        public static Shape Rock(System.Random random, float r, int points = 14)
        {
            var p = new List<Vector3>();
            for (int i = 0; i < points; i++)
            {
                var d = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
                p.Add(d.normalized * r * (0.75f + 0.25f * (float)random.NextDouble()));
            }
            return Shape.Hull(p);
        }

        /// <summary> One of each, all of about the same size </summary>
        public static Shape Any(System.Random random, float r)
        {
            switch (random.Next(9))
            {
                case 0: return Tetrahedron(r * 0.75f);
                case 1: return Shape.Box(Vector3.one * r * 1.5f);
                case 2: return Octahedron(r * 1.15f);
                case 3: return Dodecahedron(r);
                case 4: return Icosahedron(r);
                case 5: return Shape.Ball(r * 0.85f);
                case 6: return Shape.Capsule(r * 0.6f, r * 0.5f);
                case 7: return Prism(12, r * 0.7f, r * 0.7f, r * 1.4f);
                default: return Rock(random, r * 1.1f);
            }
        }

        public static Quaternion AnyTurn(System.Random random)
        {
            var q = new Quaternion((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            return Turn.Unit(q);
        }

        const float Density = 1000f;

        public static World Make(Setting setting, int count, int seed, float friction = 0.6f, float bounce = 0f)
        {
            var world = new World();
            var random = new System.Random(seed);
            if (setting != Setting.Spin) world.Add(Shape.Box(new Vector3(60f, 1f, 60f)), new Vector3(0f, -0.5f, 0f), Quaternion.identity, 0f).Look = -1;
            switch (setting)
            {
                case Setting.Pile:
                    // A tray, and everything falling into it
                    for (int k = 0; k < 4; k++)
                    {
                        var size = k < 2 ? new Vector3(0.3f, 2f, 7.6f) : new Vector3(7f, 2f, 0.3f);
                        var at = k == 0 ? new Vector3(3.65f, 1f, 0f) : k == 1 ? new Vector3(-3.65f, 1f, 0f) : k == 2 ? new Vector3(0f, 1f, 3.65f) : new Vector3(0f, 1f, -3.65f);
                        world.Add(Shape.Box(size), at, Quaternion.identity, 0f).Look = -2;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        int layer = i / 16, k = i % 16;
                        var at = new Vector3((k % 4 - 1.5f) * 1.25f, 1.2f + layer * 1.15f, (k / 4 - 1.5f) * 1.25f) + new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * 0.3f;
                        world.Add(Any(random, 0.42f), at, AnyTurn(random), Density).Look = random.Next(6);
                    }
                    break;
                case Setting.Wall:
                {
                    // Courses of bricks, each half a brick to the side of the one below
                    int wide = 11, high = Mathf.Max(2, count / wide);
                    var brick = Shape.Box(new Vector3(0.78f, 0.36f, 0.4f));
                    var half = Shape.Box(new Vector3(0.38f, 0.36f, 0.4f));
                    for (int row = 0; row < high; row++)
                    {
                        bool odd = row % 2 == 1;
                        for (int i = 0; i < (odd ? wide + 1 : wide); i++)
                        {
                            bool end = odd && (i == 0 || i == wide);
                            float x = odd ? (i == 0 ? -wide * 0.4f + 0.2f : i == wide ? wide * 0.4f - 0.2f : (i - wide / 2f) * 0.8f) : (i - (wide - 1) / 2f) * 0.8f;
                            world.Add(end ? half : brick, new Vector3(x, 0.18f + row * 0.36f, 0f), Quaternion.identity, Density).Look = row % 3;
                        }
                    }
                    break;
                }
                case Setting.Dominoes:
                {
                    // Along a spiral, one every so many centimetres; the first one already leans
                    var tile = Shape.Box(new Vector3(0.5f, 1f, 0.12f));
                    float angle = 0f;
                    for (int i = 0; i < count; i++)
                    {
                        float r = 1.4f + angle * 0.21f;
                        var at = new Vector3(Mathf.Cos(angle) * r, 0.5f, Mathf.Sin(angle) * r);
                        var turn = Turn.About(Vector3.up, -angle);
                        var body = world.Add(tile, at, turn, Density);
                        body.Look = i * 6 / count;
                        if (i == 0) { body.Spin = turn * new Vector3(1.6f, 0f, 0f); body.Velocity = Vector3.Cross(body.Spin, Vector3.up * 0.5f); }
                        angle += 0.42f / r;
                    }
                    break;
                }
                case Setting.Arch:
                {
                    // Stones cut like the slices of a ring, with nothing between them
                    int stones = Mathf.Clamp(count | 1, 7, 31);
                    float inner = 3f, outer = 3.75f, deep = 0.55f, from = 0f, each = Mathf.PI / stones;
                    for (int i = 0; i < stones; i++)
                    {
                        var p = new Vector3[8];
                        for (int k = 0; k < 8; k++)
                        {
                            float a = from + each * (i + (k & 1)), r = (k & 2) == 0 ? inner : outer;
                            p[k] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, (k & 4) == 0 ? -deep : deep);
                        }
                        var shape = Shape.Hull(p, out var centre, out var axes);
                        world.Add(shape, centre, axes, Density).Look = i == stones / 2 ? 5 : i % 2;
                    }
                    break;
                }
                case Setting.Spin:
                {
                    world.Gravity = Vector3.zero;
                    world.Sleeping = false;
                    var book = Shape.Box(new Vector3(1.5f, 0.3f, 1f));
                    for (int k = 0; k < 3; k++)
                    {
                        var body = world.Add(book, new Vector3((k - 1) * 2.4f, 2.5f, 0f), Quaternion.identity, Density);
                        body.Look = k;
                        // About its longest, its middle and its shortest side, all three with the same tiny push to the side
                        var axis = k == 0 ? Vector3.right : k == 1 ? Vector3.forward : Vector3.up;
                        body.Spin = axis * 5f + new Vector3(0.02f, 0.02f, 0.02f);
                    }
                    break;
                }
            }
            foreach (var b in world.Bodies)
            {
                b.Friction = friction; b.Bounce = bounce;
                if (setting == Setting.Spin) b.Drag = 0f;
                else if (b.Shape.Faces.Length == 0) b.Drag = 0.8f;
            }
            return world;
        }
    }
}
