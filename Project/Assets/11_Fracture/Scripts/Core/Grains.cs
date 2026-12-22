// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace PhysicsSim.Fracture
{
    /// <summary> A solid shape: a convex polygon given by its sides, with a round hole taken out if wanted </summary>
    public sealed class Shape
    {
        /// <summary> Sides as (nx, ny, d): inside is nx·x + ny·y &lt; d </summary>
        public readonly List<(double nx, double ny, double d)> Sides = new List<(double, double, double)>();
        public double HoleX, HoleY, HoleRadius;
        public double MinX, MinY, MaxX, MaxY;

        public static Shape Box(double minX, double minY, double maxX, double maxY)
        {
            var shape = new Shape { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY };
            shape.Sides.Add((-1, 0, -minX));
            shape.Sides.Add((1, 0, maxX));
            shape.Sides.Add((0, -1, -minY));
            shape.Sides.Add((0, 1, maxY));
            return shape;
        }

        public double Area => (MaxX - MinX) * (MaxY - MinY) - (HoleRadius > 0 ? Math.PI * HoleRadius * HoleRadius / 2 : 0);

        /// <summary> Distance to the border, negative inside </summary>
        public double Distance(double x, double y)
        {
            double most = double.MinValue;
            foreach (var (nx, ny, d) in Sides) most = Math.Max(most, nx * x + ny * y - d);
            if (HoleRadius > 0) most = Math.Max(most, HoleRadius - Math.Sqrt((x - HoleX) * (x - HoleX) + (y - HoleY) * (y - HoleY)));
            return most;
        }

        /// <summary> The mirror images of a point in every part of the border closer than <paramref name="reach"/> </summary>
        public void Mirror(double x, double y, double reach, List<(double x, double y)> into)
        {
            foreach (var (nx, ny, d) in Sides)
            {
                double gap = d - (nx * x + ny * y);
                if (gap < reach) into.Add((x + 2 * gap * nx, y + 2 * gap * ny));
            }
            if (HoleRadius <= 0) return;
            double dx = x - HoleX, dy = y - HoleY, r = Math.Sqrt(dx * dx + dy * dy);
            if (r - HoleRadius >= reach) return;
            double k = (2 * HoleRadius - r) / r;
            into.Add((HoleX + dx * k, HoleY + dy * k));
        }
    }

    /// <summary> One grain: its outline, counter-clockwise, and for each side the grain across it (-1 at the border) </summary>
    public sealed class Grain
    {
        public double[] X, Y;
        public int[] Across;
        public double CenterX, CenterY, Area;
    }

    /// <summary>
    ///     Fills a shape with Voronoi cells. Every seed near the border has its mirror image on the other side, and
    ///     the line half way between a point and its reflection is the mirror itself, so the cells end exactly at the
    ///     border without having to be cut.
    /// </summary>
    public static class Grains
    {
        /// <param name="regularity"> Times each seed is moved to the centre of its cell: 0 gives shards, 5 almost hexagons </param>
        public static List<Grain> Fill(Shape shape, int count, int regularity, int seed)
        {
            var random = new Random(seed);
            double size = Math.Sqrt(shape.Area / count);
            var seeds = new List<(double x, double y)>();
            for (double y = shape.MinY + size / 2; y < shape.MaxY; y += size)
                for (double x = shape.MinX + size / 2; x < shape.MaxX; x += size)
                {
                    double px = x + (random.NextDouble() - 0.5) * size * 0.85, py = y + (random.NextDouble() - 0.5) * size * 0.85;
                    if (shape.Distance(px, py) < -0.12 * size) seeds.Add((px, py));
                }
            var grains = Cells(shape, seeds, size);
            for (int i = 0; i < regularity; i++)
            {
                for (int k = 0; k < seeds.Count; k++)
                    if (shape.Distance(grains[k].CenterX, grains[k].CenterY) < 0) seeds[k] = (grains[k].CenterX, grains[k].CenterY);
                grains = Cells(shape, seeds, size);
            }
            return grains;
        }

        static List<Grain> Cells(Shape shape, List<(double x, double y)> seeds, double size)
        {
            double reach = 3.2 * size;
            var points = new List<(double x, double y)>(seeds);
            for (int i = 0; i < seeds.Count; i++) shape.Mirror(seeds[i].x, seeds[i].y, reach / 2, points);

            // A grid of buckets, so that each cell only looks at the seeds around it
            var buckets = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < points.Count; i++)
            {
                var key = ((int)Math.Floor(points[i].x / reach), (int)Math.Floor(points[i].y / reach));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<int>();
                list.Add(i);
            }

            var grains = new List<Grain>(seeds.Count);
            List<double> xs = new List<double>(), ys = new List<double>(), nextX = new List<double>(), nextY = new List<double>();
            List<int> across = new List<int>(), nextAcross = new List<int>();
            for (int i = 0; i < seeds.Count; i++)
            {
                var (sx, sy) = seeds[i];
                double half = reach / 2;
                xs.Clear();
                ys.Clear();
                across.Clear();
                xs.AddRange(new[] { sx - half, sx + half, sx + half, sx - half });
                ys.AddRange(new[] { sy - half, sy - half, sy + half, sy + half });
                across.AddRange(new[] { -1, -1, -1, -1 });
                int bx = (int)Math.Floor(sx / reach), by = (int)Math.Floor(sy / reach);
                for (int gy = by - 1; gy <= by + 1; gy++)
                    for (int gx = bx - 1; gx <= bx + 1; gx++)
                    {
                        if (!buckets.TryGetValue((gx, gy), out var list)) continue;
                        foreach (int j in list)
                        {
                            if (j == i) continue;
                            double nx = points[j].x - sx, ny = points[j].y - sy;
                            if (nx * nx + ny * ny > reach * reach) continue;
                            double d = (nx * (points[j].x + sx) + ny * (points[j].y + sy)) / 2;
                            Clip(xs, ys, across, nx, ny, d, j < seeds.Count ? j : -1, nextX, nextY, nextAcross);
                            (xs, nextX) = (nextX, xs);
                            (ys, nextY) = (nextY, ys);
                            (across, nextAcross) = (nextAcross, across);
                        }
                    }
                grains.Add(Make(xs, ys, across));
            }
            return grains;
        }

        /// <summary> Keeps the part of a polygon with n·p &lt;= d; the new side is labelled </summary>
        static void Clip(List<double> xs, List<double> ys, List<int> across, double nx, double ny, double d, int label,
            List<double> outX, List<double> outY, List<int> outAcross)
        {
            outX.Clear();
            outY.Clear();
            outAcross.Clear();
            int n = xs.Count;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                double a = nx * xs[i] + ny * ys[i] - d, b = nx * xs[k] + ny * ys[k] - d;
                if (a <= 0)
                {
                    outX.Add(xs[i]);
                    outY.Add(ys[i]);
                    outAcross.Add(across[i]);
                }
                if (a <= 0 == b <= 0) continue;
                double t = a / (a - b);
                outX.Add(xs[i] + (xs[k] - xs[i]) * t);
                outY.Add(ys[i] + (ys[k] - ys[i]) * t);
                // Leaving, the new side starts here; coming back, the old one goes on
                outAcross.Add(a <= 0 ? label : across[i]);
            }
        }

        static Grain Make(List<double> xs, List<double> ys, List<int> across)
        {
            var grain = new Grain { X = xs.ToArray(), Y = ys.ToArray(), Across = across.ToArray() };
            double area = 0, cx = 0, cy = 0;
            int n = grain.X.Length;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                double cross = grain.X[i] * grain.Y[k] - grain.X[k] * grain.Y[i];
                area += cross;
                cx += (grain.X[i] + grain.X[k]) * cross;
                cy += (grain.Y[i] + grain.Y[k]) * cross;
            }
            grain.Area = area / 2;
            grain.CenterX = cx / (3 * area);
            grain.CenterY = cy / (3 * area);
            return grain;
        }
    }
}
