// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PhysicsSim.Shared;

namespace PhysicsSim.Afloat
{
    /// <summary> Lines of any width that face the camera, and soft dots, either over everything or behind what is nearer </summary>
    public sealed class Strokes
    {
        readonly Mesh mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Color32> c = new List<Color32>();
        readonly List<int> t = new List<int>();
        Vector3 eye, right, up;

        public void Begin(Camera cam) { v.Clear(); c.Clear(); t.Clear(); eye = cam.transform.position; right = cam.transform.right; up = cam.transform.up; }

        void Four(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color color)
        {
            int i = v.Count; Color32 k = color.linear;
            k.a = (byte)(color.a * 255f);
            v.Add(a); v.Add(b); v.Add(d); v.Add(e); c.Add(k); c.Add(k); c.Add(k); c.Add(k);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Line(Vector3 a, Vector3 b, float width, Color color)
        {
            Vector3 side = Vector3.Cross(b - a, eye - a).normalized * (width / 2f);
            Four(a - side, a + side, b + side, b - side, color);
        }

        public void Arrow(Vector3 from, Vector3 to, float width, Color color)
        {
            Vector3 way = to - from; float l = way.magnitude;
            if (l < 0.03f) return;
            way /= l; float head = Mathf.Min(l * 0.45f, width * 6f);
            Vector3 side = Vector3.Cross(way, eye - to).normalized * (width * 2.2f), neck = to - way * head;
            Line(from, neck, width, color);
            Four(neck - side, neck + side, to, to, color);
        }

        public void Dot(Vector3 at, float radius, Color color)
        {
            const int n = 12;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
                Four(at, at + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius, at + (right * Mathf.Cos(b) + up * Mathf.Sin(b)) * radius, at, color);
            }
        }

        public void Draw(bool onTop)
        {
            if (v.Count == 0) return;
            mesh.Clear(); mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
            var mat = onTop ? ShapeBatch.OverlayMaterial : ShapeBatch.Material;
            if (mat != null) Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0);
        }

        public void Destroy() => Object.Destroy(mesh);
    }
}
