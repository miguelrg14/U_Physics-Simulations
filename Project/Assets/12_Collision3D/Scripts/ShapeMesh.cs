// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    public static class ShapeMesh
    {
        public static Mesh Make(Shape shape)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<int>();
            if (shape.Faces.Length > 0)
                for (int f = 0; f < shape.Faces.Length; f++)
                {
                    int first = v.Count;
                    foreach (int i in shape.Faces[f]) { v.Add(shape.Points[i]); n.Add(shape.Normals[f]); c.Add(Color.white); }
                    for (int k = 2; k < shape.Faces[f].Length; k++) { t.Add(first); t.Add(first + k - 1); t.Add(first + k); }
                }
            else
            {
                const int around = 24, up = 16;
                float half = shape.Points[shape.Points.Length - 1].y;
                for (int j = 0; j <= up + 1; j++)
                {
                    // The ring in the middle twice: once for each end
                    bool high = j <= up / 2;
                    float b = (high ? j : j - 1) * Mathf.PI / up;
                    for (int i = 0; i <= around; i++)
                    {
                        float a = i * Mathf.PI * 2f / around;
                        var d = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                        v.Add(d * shape.Radius + Vector3.up * (high ? half : -half));
                        n.Add(d);
                        // Two tones, to see them roll
                        c.Add(i % 12 < 6 == high ? Color.white : new Color(0.62f, 0.62f, 0.62f));
                    }
                }
                for (int j = 0; j <= up; j++)
                    for (int i = 0; i < around; i++)
                    {
                        int a = j * (around + 1) + i, b = a + around + 1;
                        t.Add(a); t.Add(a + 1); t.Add(b); t.Add(a + 1); t.Add(b + 1); t.Add(b);
                    }
            }
            var mesh = new Mesh { name = "Solid", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
