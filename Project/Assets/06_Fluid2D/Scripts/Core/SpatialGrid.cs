// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Fluid2D
{
    /// <summary>
    ///     Uniform grid over a bounded box with cells of the smoothing radius, built by counting sort every step:
    ///     particles of one cell are contiguous in <see cref="Sorted"/>, so a neighbour search reads 3×3 cells.
    ///     The box is bounded, so a dense grid needs no hashing (and has no hash collisions to guard against).
    /// </summary>
    public sealed class SpatialGrid
    {
        public float CellSize { get; private set; }
        public int Columns { get; private set; }
        public int Rows { get; private set; }
        float originX, originY;

        /// <summary> Particle indices ordered by cell </summary>
        public int[] Sorted = Array.Empty<int>();
        /// <summary> First index into <see cref="Sorted"/> of each cell; cell c spans [CellStart[c], CellStart[c + 1]) </summary>
        public int[] CellStart = Array.Empty<int>();
        int[] cellOf = Array.Empty<int>();
        int[] fill = Array.Empty<int>();

        public void Configure(float minX, float minY, float maxX, float maxY, float cellSize)
        {
            CellSize = cellSize;
            originX = minX;
            originY = minY;
            Columns = Math.Max(1, (int)MathF.Ceiling((maxX - minX) / cellSize));
            Rows = Math.Max(1, (int)MathF.Ceiling((maxY - minY) / cellSize));
            if (fill.Length != Columns * Rows)
            {
                CellStart = new int[Columns * Rows + 1];
                fill = new int[Columns * Rows];
            }
        }

        public int CellX(float x) => Math.Clamp((int)((x - originX) / CellSize), 0, Columns - 1);
        public int CellY(float y) => Math.Clamp((int)((y - originY) / CellSize), 0, Rows - 1);

        public void Build(float[] x, float[] y, int count)
        {
            if (Sorted.Length < count)
            {
                Sorted = new int[count];
                cellOf = new int[count];
            }
            Array.Clear(CellStart, 0, CellStart.Length);
            // Count per cell, prefix sum, then scatter: O(n), stable
            for (int i = 0; i < count; i++)
            {
                int c = CellY(y[i]) * Columns + CellX(x[i]);
                cellOf[i] = c;
                CellStart[c + 1]++;
            }
            for (int c = 0; c < Columns * Rows; c++) CellStart[c + 1] += CellStart[c];
            Array.Clear(fill, 0, fill.Length);
            for (int i = 0; i < count; i++)
            {
                int c = cellOf[i];
                Sorted[CellStart[c] + fill[c]++] = i;
            }
        }
    }
}
