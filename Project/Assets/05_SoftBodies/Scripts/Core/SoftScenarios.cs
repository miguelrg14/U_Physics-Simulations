// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace PhysicsSim.SoftBodies
{
    public enum SoftKind { Jelly, Balloon, Blob }

    public enum SoftScenario { Playground, Pressure, Pit }

    public static class SoftScenarios
    {
        public static List<(float x, float y)> CircleRing(float cx, float cy, float radius, int points)
        {
            var ring = new List<(float x, float y)>(points);
            for (int i = 0; i < points; i++)
            {
                float a = i * 2f * MathF.PI / points;
                ring.Add((cx + MathF.Cos(a) * radius, cy + MathF.Sin(a) * radius));
            }
            return ring;
        }

        /// <summary> Rectangle outline, counter-clockwise, about <paramref name="spacing"/> apart, optionally rotated </summary>
        public static List<(float x, float y)> BoxRing(float cx, float cy, float width, float height, float spacing, float angle = 0)
        {
            var ring = new List<(float x, float y)>();
            int nx = Math.Max(1, (int)MathF.Round(width / spacing)), ny = Math.Max(1, (int)MathF.Round(height / spacing));
            float hx = width * 0.5f, hy = height * 0.5f;
            for (int i = 0; i < nx; i++) ring.Add((-hx + width * i / nx, -hy));
            for (int i = 0; i < ny; i++) ring.Add((hx, -hy + height * i / ny));
            for (int i = 0; i < nx; i++) ring.Add((hx - width * i / nx, hy));
            for (int i = 0; i < ny; i++) ring.Add((-hx, hy - height * i / ny));
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            for (int i = 0; i < ring.Count; i++)
            {
                var (x, y) = ring[i];
                ring[i] = (cx + c * x - s * y, cy + s * x + c * y);
            }
            return ring;
        }

        public static SoftBody Add(SoftWorld world, SoftKind kind, float x, float y, float size, float angle = 0)
        {
            SoftBody body;
            switch (kind)
            {
                case SoftKind.Jelly:
                    body = world.AddBody(BoxRing(x, y, size, size * 0.8f, 0.2f, angle), 2f);
                    body.UseShapeMatching = true;
                    body.ShapeStiffness = 0.05f;
                    body.EdgeCompliance = 1e-4f;
                    break;
                case SoftKind.Balloon:
                    body = world.AddBody(CircleRing(x, y, size * 0.5f, 32), 1f);
                    // Elastic skin: a circle already has the most area for its perimeter, so inflating it
                    // (pressure above 1) needs edges that can stretch
                    body.UseArea = true;
                    body.EdgeCompliance = 2e-3f;
                    // A little overpressure keeps the skin taut, like a real balloon
                    body.Pressure = 1.15f;
                    break;
                default:
                    body = world.AddBody(CircleRing(x, y, size * 0.5f, 24), 1.5f);
                    body.UseShapeMatching = true;
                    body.ShapeStiffness = 0.01f;
                    body.UseArea = true;
                    body.AreaCompliance = 1e-4f;
                    body.EdgeCompliance = 1e-3f;
                    break;
            }
            body.Tag = (int)kind;
            return body;
        }

        public static void Ground(SoftWorld world, float halfWidth = 9f)
        {
            world.Statics.Add(StaticPolygon.Box(0, -1, halfWidth, 1));
            world.Statics.Add(StaticPolygon.Box(-halfWidth - 0.3f, 5f, 0.3f, 6f));
            world.Statics.Add(StaticPolygon.Box(halfWidth + 0.3f, 5f, 0.3f, 6f));
        }

        public static void Load(SoftWorld world, SoftScenario scenario, int seed = 1)
        {
            world.Clear();
            Ground(world);
            switch (scenario)
            {
                case SoftScenario.Playground:
                    world.Statics.Add(StaticPolygon.Box(-4.5f, 4.5f, 3.2f, 0.2f, -0.35f));
                    world.Statics.Add(StaticPolygon.Box(4.5f, 2.5f, 3.2f, 0.2f, 0.35f));
                    Add(world, SoftKind.Jelly, -6f, 7.5f, 1.6f, 0.3f);
                    Add(world, SoftKind.Balloon, -3.5f, 8.5f, 1.6f);
                    Add(world, SoftKind.Blob, 5.5f, 6f, 1.6f);
                    Add(world, SoftKind.Jelly, 3f, 7.5f, 1.4f, -0.2f);
                    Add(world, SoftKind.Balloon, 0f, 3f, 2.2f);
                    Add(world, SoftKind.Blob, 0.3f, 6.5f, 1.4f);
                    break;
                case SoftScenario.Pressure:
                    // Three balloons, each carrying a jelly block
                    for (int i = 0; i < 3; i++)
                    {
                        var balloon = Add(world, SoftKind.Balloon, -5f + i * 5f, 1.5f, 2.6f);
                        balloon.Pressure = 0.8f + 0.2f * i;
                        Add(world, SoftKind.Jelly, -5f + i * 5f, 4.2f, 1.6f);
                    }
                    break;
                default:
                    world.Statics.Add(StaticPolygon.Box(-6.5f, 4f, 0.3f, 5f));
                    world.Statics.Add(StaticPolygon.Box(6.5f, 4f, 0.3f, 5f));
                    var random = new Random(seed);
                    for (int i = 0; i < 18; i++)
                    {
                        var kind = (SoftKind)(i % 3);
                        float x = -4.5f + (i % 5) * 2.2f + (float)random.NextDouble() * 0.4f;
                        float y = 2f + (i / 5) * 2.4f;
                        Add(world, kind, x, y, 1.3f + (float)random.NextDouble() * 0.5f, (float)random.NextDouble());
                    }
                    break;
            }
        }
    }
}
