// Miguel Rodríguez Gallego
namespace PhysicsSim.Cloth
{
    public enum ClothScenario { Cloth, Rope, Curtain }

    public static class ClothScenarios
    {
        public const float ParticleMass = 0.05f;

        /// <summary>
        ///     Grid of particles with structural links (right and down) and shear links (both diagonals).
        ///     Origin is the top left corner; returns the index of the first particle (row-major).
        /// </summary>
        public static int Grid(ClothSim sim, float left, float top, int columns, int rows, float spacing, bool pinTopRow)
        {
            int first = sim.Count;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                bool pinned = r == 0 && (pinTopRow || c == 0 || c == columns - 1);
                sim.AddParticle(left + c * spacing, top - r * spacing, pinned ? 0f : ParticleMass);
            }
            int Index(int c, int r) => first + r * columns + c;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                if (c + 1 < columns) sim.AddLink(Index(c, r), Index(c + 1, r));
                if (r + 1 < rows) sim.AddLink(Index(c, r), Index(c, r + 1));
                if (c + 1 < columns && r + 1 < rows)
                {
                    sim.AddLink(Index(c, r), Index(c + 1, r + 1));
                    sim.AddLink(Index(c + 1, r), Index(c, r + 1));
                }
            }
            return first;
        }

        /// <summary> Vertical chain pinned at the top, with a heavy weight at the end </summary>
        public static void Rope(ClothSim sim, float x, float top, int links, float spacing, float endMassRatio)
        {
            int previous = sim.AddParticle(x, top, 0f);
            for (int i = 1; i <= links; i++)
            {
                // Start 30° from the vertical so the rope swings
                float m = i == links ? ParticleMass * endMassRatio : ParticleMass;
                int p = sim.AddParticle(x + i * spacing * 0.5f, top - i * spacing * 0.866f, m);
                sim.AddLink(previous, p);
                previous = p;
            }
        }

        public static void Load(ClothSim sim, ClothScenario scenario, float centerX)
        {
            sim.Clear();
            sim.WindX = 0;
            sim.Tearing = false;
            sim.ObstacleEnabled = false;
            switch (scenario)
            {
                case ClothScenario.Cloth:
                    // Held by the two top corners, sagging over a ball
                    Grid(sim, centerX - 2.5f, 4f, 21, 21, 0.25f, false);
                    sim.ObstacleEnabled = true;
                    sim.ObstacleX = centerX + 0.3f;
                    sim.ObstacleY = -1.95f;
                    sim.ObstacleRadius = 0.9f;
                    break;
                case ClothScenario.Rope:
                    // Light links, heavy end: the mass ratio PBD-style solvers struggle with
                    Rope(sim, centerX, 4f, 16, 0.3f, 40f);
                    break;
                default:
                    Grid(sim, centerX - 2.5f, 4f, 21, 25, 0.25f, true);
                    sim.WindX = 6f;
                    sim.Tearing = true;
                    break;
            }
        }
    }
}
