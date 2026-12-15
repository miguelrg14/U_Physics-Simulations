// Miguel Rodríguez Gallego
using UnityEngine;
using PhysicsSim.Fluid3D;

namespace PhysicsSim.FluidPlanet
{
    /// <summary> A cube-sphere mesh pushed out to the planet's SDF surface, coloured by height </summary>
    public static class PlanetMesh
    {
        static readonly Color Deep = new Color32(70, 58, 48, 255);
        static readonly Color Sand = new Color32(196, 174, 122, 255);
        static readonly Color Grass = new Color32(86, 140, 70, 255);
        static readonly Color Rock = new Color32(112, 108, 104, 255);
        static readonly Color Snow = new Color32(235, 238, 242, 255);

        public static Color HeightColor(float height, float amplitude)
        {
            float t = height / Mathf.Max(1e-4f, amplitude);
            if (t < -0.05f) return Color.Lerp(Deep, Sand, Mathf.InverseLerp(-0.8f, -0.05f, t));
            if (t < 0.08f) return Sand;
            if (t < 0.4f) return Color.Lerp(Grass, Rock, Mathf.InverseLerp(0.08f, 0.4f, t));
            return Color.Lerp(Rock, Snow, Mathf.InverseLerp(0.45f, 0.75f, t));
        }

        /// <summary> Six grids of n × n quads, one per cube face, normalised onto the sphere and then displaced </summary>
        public static Mesh Build(PlanetSdf planet, int n)
        {
            var faces = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            int perFace = (n + 1) * (n + 1);
            var vertices = new Vector3[6 * perFace];
            var colors = new Color[vertices.Length];
            var triangles = new int[6 * n * n * 6];
            int t = 0;
            for (int f = 0; f < 6; f++)
            {
                Vector3 normal = faces[f];
                Vector3 axisA = new Vector3(normal.y, normal.z, normal.x);
                Vector3 axisB = Vector3.Cross(normal, axisA);
                for (int y = 0; y <= n; y++)
                for (int x = 0; x <= n; x++)
                {
                    Vector2 uv = new Vector2(x, y) / n * 2f - Vector2.one;
                    Vector3 dir = (normal + uv.x * axisA + uv.y * axisB).normalized;
                    float height = planet.Height(dir.x, dir.y, dir.z);
                    int v = f * perFace + y * (n + 1) + x;
                    vertices[v] = dir * (planet.Radius + height);
                    colors[v] = HeightColor(height, planet.Amplitude);
                    if (x < n && y < n)
                    {
                        // Clockwise seen from outside, so the faces point out (Unity's front faces)
                        triangles[t++] = v; triangles[t++] = v + 1; triangles[t++] = v + n + 2;
                        triangles[t++] = v; triangles[t++] = v + n + 2; triangles[t++] = v + n + 1;
                    }
                }
            }
            var mesh = new Mesh { name = "Planet", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
