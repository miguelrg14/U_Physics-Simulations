// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.RigidBodies
{
    public enum RigidScenario { Pyramid, Tower, Bounce, Ramp, Pile }

    public static class RigidScenarios
    {
        public static string Label(RigidScenario s) => s switch
        {
            RigidScenario.Pyramid => "Pyramid",
            RigidScenario.Tower => "Tower",
            RigidScenario.Bounce => "Bounce",
            RigidScenario.Ramp => "Ramp",
            _ => "Pile",
        };

        /// <summary> Static ground whose top surface is at y = 0 </summary>
        public static Body Ground(World world, float halfWidth = 11f) =>
            world.Add(new Body(Polygon.Box(halfWidth, 1f), new Vec2(0, -1f), 0f));

        public static void Load(World world, RigidScenario scenario, int seed = 1)
        {
            world.Clear();
            switch (scenario)
            {
                case RigidScenario.Pyramid: Pyramid(world, 12); break;
                case RigidScenario.Tower: Tower(world, 16); break;
                case RigidScenario.Bounce: Bounce(world); break;
                case RigidScenario.Ramp: Ramp(world); break;
                default: Pile(world, seed); break;
            }
        }

        public static void Pyramid(World world, int rows)
        {
            Ground(world);
            const float size = 1f;
            for (int row = 0; row < rows; row++)
            {
                int count = rows - row;
                float x0 = -(count - 1) * 0.5f * size;
                for (int i = 0; i < count; i++)
                    world.Add(new Body(Polygon.Box(0.5f * size, 0.5f * size), new Vec2(x0 + i * size, 0.5f * size + row * size), 1f));
            }
        }

        public static void Tower(World world, int height)
        {
            Ground(world);
            for (int i = 0; i < height; i++)
                world.Add(new Body(Polygon.Box(0.6f, 0.4f), new Vec2(0, 0.4f + i * 0.8f), 1f));
        }

        public static void Bounce(World world)
        {
            Ground(world);
            // Same drop, restitution from 0 to 1: each ball should come back to e² of its height
            for (int i = 0; i < 6; i++)
            {
                var ball = world.Add(new Body(new Circle(0.5f), new Vec2(-6.25f + i * 2.5f, 8f), 1f));
                ball.Restitution = i / 5f;
            }
        }

        public const float RampAngleDegrees = 25f;
        public static readonly float[] RampFriction = { 0f, 0.3f, 0.45f, 0.5f, 0.7f };

        public static void Ramp(World world)
        {
            Ground(world);
            float angle = RampAngleDegrees * MathF.PI / 180f;
            // A long static plank; boxes rest on it with effective friction around tan 25° ≈ 0.466, where sliding starts.
            // Friction combines as sqrt(μa · μb) (as in Box2D), so with the ramp at 1 a box of μ² has effective μ
            var ramp = world.Add(new Body(Polygon.Box(9f, 0.3f), new Vec2(0, 4.5f), 0f, angle));
            ramp.Friction = 1f;
            var down = new Vec2(MathF.Cos(angle), MathF.Sin(angle));
            var up = new Vec2(-MathF.Sin(angle), MathF.Cos(angle));
            for (int i = 0; i < 5; i++)
            {
                Vec2 p = ramp.Position + down * (-6f + i * 3f) + up * (0.3f + 0.5f);
                var box = world.Add(new Body(Polygon.Box(0.5f, 0.5f), p, 1f, angle));
                box.Friction = RampFriction[i] * RampFriction[i];
            }
        }

        public static void Pile(World world, int seed)
        {
            Ground(world);
            world.Add(new Body(Polygon.Box(0.5f, 6f), new Vec2(-9.5f, 6f), 0f));
            world.Add(new Body(Polygon.Box(0.5f, 6f), new Vec2(9.5f, 6f), 0f));
            var random = new Random(seed);
            for (int i = 0; i < 90; i++)
            {
                var p = new Vec2(-7.5f + (float)random.NextDouble() * 15f, 2f + i * 0.45f);
                float angle = (float)random.NextDouble() * MathF.PI;
                Shape shape = (i % 4) switch
                {
                    0 => new Circle(0.3f + (float)random.NextDouble() * 0.3f),
                    1 => Polygon.Regular(3 + random.Next(4), 0.4f + (float)random.NextDouble() * 0.3f),
                    _ => Polygon.Box(0.25f + (float)random.NextDouble() * 0.4f, 0.25f + (float)random.NextDouble() * 0.3f),
                };
                world.Add(new Body(shape, p, 1f, angle));
            }
        }
    }
}
