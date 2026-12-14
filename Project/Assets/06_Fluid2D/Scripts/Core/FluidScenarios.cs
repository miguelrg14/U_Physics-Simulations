// Miguel Rodríguez Gallego
namespace PhysicsSim.Fluid2D
{
    public enum FluidScenario { DamBreak, TwoColumns, Drop, Obstacle }

    public static class FluidScenarios
    {
        public static void Load(SphFluid fluid, FluidScenario scenario, float spacing)
        {
            fluid.Clear();
            fluid.RestDensity = SphFluid.LatticeDensity(spacing, fluid.SmoothingRadius);
            fluid.ObstacleEnabled = false;
            switch (scenario)
            {
                case FluidScenario.DamBreak:
                    fluid.AddBlock(fluid.MinX, fluid.MinY, 6f, 7f, spacing);
                    break;
                case FluidScenario.TwoColumns:
                    fluid.AddBlock(fluid.MinX, fluid.MinY, 3.5f, 7f, spacing);
                    fluid.AddBlock(fluid.MaxX - 3.5f, fluid.MinY, 3.5f, 7f, spacing);
                    break;
                case FluidScenario.Drop:
                    fluid.AddBlock(fluid.MinX, fluid.MinY, fluid.MaxX - fluid.MinX, 1.6f, spacing);
                    fluid.AddBlock(-1.75f, 5f, 3.5f, 3.5f, spacing);
                    break;
                default:
                    fluid.AddBlock(fluid.MinX, fluid.MinY, 5f, 7.5f, spacing);
                    fluid.ObstacleEnabled = true;
                    fluid.ObstacleX = 1.5f;
                    fluid.ObstacleY = 1.4f;
                    fluid.ObstacleRadius = 1.2f;
                    break;
            }
        }
    }
}
