// Miguel Rodríguez Gallego
using System.Collections.Generic;

namespace PhysicsSim.NBody
{
    /// <summary>
    ///     Predicts where every body will go by stepping a copy of the system ahead. Paths can be expressed relative
    ///     to a reference body (a moon's path around its planet is a closed loop, around the sun it is a wiggle).
    /// </summary>
    public static class OrbitPredictor
    {
        /// <param name="paths">One list per body, filled with (x, y) samples; reused between calls</param>
        /// <param name="reference">Body the paths are relative to, or -1 for absolute paths</param>
        public static void Predict(NBodySystem system, double dt, int steps, int reference, List<List<(double x, double y)>> paths,
                                   int sampleEvery = 1)
        {
            var copy = system.Clone();
            copy.Method = ForceMethod.BruteForce;
            while (paths.Count < copy.Count) paths.Add(new List<(double x, double y)>());
            for (int i = 0; i < paths.Count; i++) paths[i].Clear();

            for (int step = 0; step <= steps; step++)
            {
                if (step % sampleEvery == 0)
                {
                    double ox = reference >= 0 ? copy.PositionX(reference) - system.PositionX(reference) : 0;
                    double oy = reference >= 0 ? copy.PositionY(reference) - system.PositionY(reference) : 0;
                    for (int i = 0; i < copy.Count; i++)
                        paths[i].Add((copy.PositionX(i) - ox, copy.PositionY(i) - oy));
                }
                copy.Step(dt);
            }
        }
    }
}
