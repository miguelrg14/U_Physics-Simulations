// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.NBody
{
    /// <summary>
    ///     Barnes-Hut quadtree over the bodies of an <see cref="NBodySystem"/>. Each node stores the total mass and
    ///     centre of mass of the bodies below it. A node that looks small from a body (size / distance &lt; θ) pulls
    ///     on it as a single mass, so a body interacts with O(log n) nodes instead of n - 1 bodies.
    ///     Nodes live in flat arrays that are reused every step: building allocates nothing once warmed up.
    /// </summary>
    public sealed class QuadTree
    {
        const int MaxDepth = 40;
        const int Empty = -1;
        const int Internal = -2;

        // Per node: square bounds, mass, mass-weighted position (centre of mass once finished),
        // first child (4 consecutive nodes) and the body it holds when it is a leaf
        double[] cx = new double[64], cy = new double[64], half = new double[64];
        double[] m = new double[64], mx = new double[64], my = new double[64];
        int[] firstChild = new int[64], body = new int[64];
        int nodeCount;
        int[] stack = new int[256];

        public int NodeCount => nodeCount;
        public double RootMass => nodeCount > 0 ? m[0] : 0;
        public double RootCenterX => nodeCount > 0 ? mx[0] : 0;
        public double RootCenterY => nodeCount > 0 ? my[0] : 0;
        public double RootHalfSize => nodeCount > 0 ? half[0] : 0;

        public void Build(double[] px, double[] py, double[] mass, int count)
        {
            nodeCount = 0;
            if (count == 0) return;

            // Square root cell around every body
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < count; i++)
            {
                minX = Math.Min(minX, px[i]); maxX = Math.Max(maxX, px[i]);
                minY = Math.Min(minY, py[i]); maxY = Math.Max(maxY, py[i]);
            }
            double size = Math.Max(maxX - minX, maxY - minY) * 0.5 + 1e-9;
            NewNode((minX + maxX) * 0.5, (minY + maxY) * 0.5, size);

            for (int i = 0; i < count; i++) Insert(i, px, py, mass);

            // Mass-weighted sums -> centres of mass
            for (int n = 0; n < nodeCount; n++)
            {
                if (m[n] > 0)
                {
                    mx[n] /= m[n];
                    my[n] /= m[n];
                }
            }
        }

        int NewNode(double x, double y, double h)
        {
            if (nodeCount == cx.Length)
            {
                int capacity = nodeCount * 2;
                Array.Resize(ref cx, capacity); Array.Resize(ref cy, capacity); Array.Resize(ref half, capacity);
                Array.Resize(ref m, capacity); Array.Resize(ref mx, capacity); Array.Resize(ref my, capacity);
                Array.Resize(ref firstChild, capacity); Array.Resize(ref body, capacity);
            }
            int n = nodeCount++;
            cx[n] = x; cy[n] = y; half[n] = h;
            m[n] = 0; mx[n] = 0; my[n] = 0;
            firstChild[n] = Empty;
            body[n] = Empty;
            return n;
        }

        int ChildFor(int node, double x, double y) =>
            firstChild[node] + (x >= cx[node] ? 1 : 0) + (y >= cy[node] ? 2 : 0);

        void Split(int node)
        {
            double h = half[node] * 0.5;
            // NewNode may resize the arrays: read the parent's centre first
            double x = cx[node], y = cy[node];
            int first = NewNode(x - h, y - h, h);
            NewNode(x + h, y - h, h);
            NewNode(x - h, y + h, h);
            NewNode(x + h, y + h, h);
            firstChild[node] = first;
        }

        void Insert(int i, double[] px, double[] py, double[] mass)
        {
            int node = 0;
            for (int depth = 0; ; depth++)
            {
                // Every node on the way down gains the body's mass
                m[node] += mass[i];
                mx[node] += mass[i] * px[i];
                my[node] += mass[i] * py[i];

                if (firstChild[node] == Empty && body[node] == Empty)
                {
                    body[node] = i;
                    return;
                }
                if (depth >= MaxDepth)
                {
                    // Bodies on top of each other: keep them together in this leaf
                    body[node] = Internal;
                    return;
                }
                if (firstChild[node] == Empty)
                {
                    // An occupied leaf: split it and push its body one level down
                    int previous = body[node];
                    body[node] = Internal;
                    Split(node);
                    if (previous >= 0)
                    {
                        int child = ChildFor(node, px[previous], py[previous]);
                        m[child] += mass[previous];
                        mx[child] += mass[previous] * px[previous];
                        my[child] += mass[previous] * py[previous];
                        body[child] = previous;
                    }
                }
                node = ChildFor(node, px[i], py[i]);
            }
        }

        /// <summary>
        ///     Acceleration on body <paramref name="self"/> at (x, y). Returns how many nodes or bodies pulled on it.
        /// </summary>
        public int Accelerate(int self, double x, double y, double g, double eps2, double theta,
                              out double accelerationX, out double accelerationY)
        {
            accelerationX = 0;
            accelerationY = 0;
            if (nodeCount == 0) return 0;

            int interactions = 0;
            int top = 0;
            stack[top++] = 0;
            double theta2 = theta * theta;
            while (top > 0)
            {
                int n = stack[--top];
                if (m[n] <= 0 || body[n] == self) continue;

                double dx = mx[n] - x, dy = my[n] - y;
                double d2 = dx * dx + dy * dy;
                double size = half[n] * 2.0;
                bool leaf = firstChild[n] == Empty;

                // A leaf, or a node far enough away (s/d < θ, compared squared), pulls as one mass
                if (leaf || size * size < theta2 * d2)
                {
                    // A body's own leaf can hold other bodies when they overlap: their share is still a pull
                    double r2 = d2 + eps2;
                    double s = g * m[n] / (r2 * Math.Sqrt(r2));
                    accelerationX += dx * s;
                    accelerationY += dy * s;
                    interactions++;
                    continue;
                }

                if (top + 4 > stack.Length) Array.Resize(ref stack, stack.Length * 2);
                int first = firstChild[n];
                stack[top++] = first;
                stack[top++] = first + 1;
                stack[top++] = first + 2;
                stack[top++] = first + 3;
            }
            return interactions;
        }
    }
}
