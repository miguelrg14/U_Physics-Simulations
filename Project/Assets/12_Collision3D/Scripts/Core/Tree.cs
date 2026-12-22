// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    /// <summary> Boxes within boxes, made anew every step: to know what is near a body without asking all the others </summary>
    public sealed class Tree
    {
        public struct Node
        {
            public Vector3 Min, Max;
            /// <summary> The first child, the second one being next to it; or -1 - the body, in a leaf </summary>
            public int Child;
            public int Depth;
        }

        public Node[] Nodes = new Node[256];
        public int Count { get; private set; }
        int[] order = new int[128];

        public void Build(IReadOnlyList<Body> bodies)
        {
            int n = bodies.Count;
            if (order.Length < n) order = new int[n * 2];
            if (Nodes.Length < 2 * n) Nodes = new Node[4 * n];
            for (int i = 0; i < n; i++) order[i] = i;
            Count = 0;
            if (n == 0) return;
            Count = 1;
            Split(bodies, 0, 0, n, 0);
        }

        void Split(IReadOnlyList<Body> bodies, int node, int from, int to, int depth)
        {
            Vector3 min = bodies[order[from]].Min, max = bodies[order[from]].Max, low = min + max, high = low;
            for (int i = from + 1; i < to; i++)
            {
                var b = bodies[order[i]];
                min = Vector3.Min(min, b.Min); max = Vector3.Max(max, b.Max);
                low = Vector3.Min(low, b.Min + b.Max); high = Vector3.Max(high, b.Min + b.Max);
            }
            Nodes[node].Min = min; Nodes[node].Max = max; Nodes[node].Depth = depth;
            if (to - from == 1) { Nodes[node].Child = -1 - order[from]; return; }
            // In half along the longest way between middles, and by number if they are all in one place
            Vector3 size = high - low;
            int axis = size.x > size.y && size.x > size.z ? 0 : size.y > size.z ? 1 : 2;
            float cut = (low[axis] + high[axis]) / 2f;
            int left = from, right = to - 1;
            while (left <= right)
            {
                var b = bodies[order[left]];
                if (b.Min[axis] + b.Max[axis] < cut) left++;
                else { (order[left], order[right]) = (order[right], order[left]); right--; }
            }
            if (left == from || left == to) left = (from + to) / 2;
            int child = Count;
            Count += 2;
            Nodes[node].Child = child;
            Split(bodies, child, from, left, depth + 1);
            Split(bodies, child + 1, left, to, depth + 1);
        }

        /// <summary> Bodies whose box touches this one. Each caller brings its own stack </summary>
        public void Query(Vector3 min, Vector3 max, List<int> found, Stack<int> stack)
        {
            if (Count == 0) return;
            stack.Push(0);
            while (stack.Count > 0)
            {
                ref var node = ref Nodes[stack.Pop()];
                if (node.Min.x > max.x || node.Max.x < min.x || node.Min.y > max.y || node.Max.y < min.y || node.Min.z > max.z || node.Max.z < min.z) continue;
                if (node.Child < 0) found.Add(-1 - node.Child);
                else { stack.Push(node.Child); stack.Push(node.Child + 1); }
            }
        }
    }
}
