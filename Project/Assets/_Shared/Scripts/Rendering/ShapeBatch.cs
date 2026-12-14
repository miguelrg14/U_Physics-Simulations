// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Immediate-mode shapes (lines, circles, discs, thick lines) collected into one mesh and drawn with
    ///     <see cref="Graphics.RenderMesh"/>, so it works the same in URP, in the editor and in WebGL.
    ///     Typical use, once per frame: <c>Clear()</c>, add shapes, <c>Render()</c>.
    ///     Shapes lie in the XY plane unless they take explicit 3D points.
    /// </summary>
    public sealed class ShapeBatch : IDisposable
    {
        static Material material;

        /// <summary> Unlit vertex-colour material with alpha blending, shared by every batch and by <see cref="LineChart"/> </summary>
        public static Material Material
        {
            get
            {
                if (material != null) return material;
                var shader = Resources.Load<Shader>("PhysicsSim-Shape");
                if (shader == null) return null;
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                return material;
            }
        }

        static Material overlayMaterial;

        /// <summary> Same material without depth test, for GL drawing on top of everything (charts in OnGUI) </summary>
        public static Material OverlayMaterial
        {
            get
            {
                if (overlayMaterial != null) return overlayMaterial;
                if (Material == null) return null;
                overlayMaterial = new Material(Material) { hideFlags = HideFlags.HideAndDontSave };
                overlayMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
                return overlayMaterial;
            }
        }

        readonly Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> triangles = new List<int>();
        readonly List<int> lines = new List<int>();

        /// <summary> Layer the batch renders on </summary>
        public int Layer = 0;

        public ShapeBatch()
        {
            mesh = new Mesh { name = "ShapeBatch", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
        }

        public void Dispose()
        {
            if (mesh == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }

        public void Clear()
        {
            vertices.Clear();
            colors.Clear();
            triangles.Clear();
            lines.Clear();
        }

        // ------------------------------------------------------------------ lines (1 pixel)

        public void Line(Vector3 a, Vector3 b, Color color)
        {
            int i = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            colors.Add(color);
            colors.Add(color);
            lines.Add(i);
            lines.Add(i + 1);
        }

        public void Polyline(IReadOnlyList<Vector3> points, Color color, bool closed = false)
        {
            if (points.Count < 2) return;
            int start = vertices.Count;
            for (int i = 0; i < points.Count; i++)
            {
                vertices.Add(points[i]);
                colors.Add(color);
            }
            for (int i = 1; i < points.Count; i++)
            {
                lines.Add(start + i - 1);
                lines.Add(start + i);
            }
            if (closed)
            {
                lines.Add(start + points.Count - 1);
                lines.Add(start);
            }
        }

        /// <summary> Polyline whose colour fades from transparent (oldest point) to <paramref name="color"/> </summary>
        public void Trail(IReadOnlyList<Vector3> points, Color color)
        {
            if (points.Count < 2) return;
            int start = vertices.Count;
            for (int i = 0; i < points.Count; i++)
            {
                vertices.Add(points[i]);
                colors.Add(new Color(color.r, color.g, color.b, color.a * (i + 1f) / points.Count));
            }
            for (int i = 1; i < points.Count; i++)
            {
                lines.Add(start + i - 1);
                lines.Add(start + i);
            }
        }

        public void Circle(Vector3 center, float radius, Color color, int segments = 48)
        {
            int start = vertices.Count;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                vertices.Add(center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                colors.Add(color);
                lines.Add(start + i);
                lines.Add(start + (i + 1) % segments);
            }
        }

        public void Rect(Rect rect, Color color, float z = 0f)
        {
            var a = new Vector3(rect.xMin, rect.yMin, z);
            var b = new Vector3(rect.xMax, rect.yMin, z);
            var c = new Vector3(rect.xMax, rect.yMax, z);
            var d = new Vector3(rect.xMin, rect.yMax, z);
            Line(a, b, color);
            Line(b, c, color);
            Line(c, d, color);
            Line(d, a, color);
        }

        // ------------------------------------------------------------------ filled shapes

        public void Disc(Vector3 center, float radius, Color color, int segments = 32)
        {
            int start = vertices.Count;
            vertices.Add(center);
            colors.Add(color);
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                vertices.Add(center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                colors.Add(color);
                triangles.Add(start);
                triangles.Add(start + 1 + (i + 1) % segments);
                triangles.Add(start + 1 + i);
            }
        }

        /// <summary> Filled convex polygon (triangle fan from the first point); culling is off, so winding does not matter </summary>
        public void ConvexPolygon(IReadOnlyList<Vector3> points, Color color)
        {
            if (points.Count < 3) return;
            int start = vertices.Count;
            for (int i = 0; i < points.Count; i++)
            {
                vertices.Add(points[i]);
                colors.Add(color);
            }
            for (int i = 1; i < points.Count - 1; i++)
            {
                triangles.Add(start);
                triangles.Add(start + i);
                triangles.Add(start + i + 1);
            }
        }

        /// <summary>
        ///     Filled polygon as a fan around <paramref name="center"/>: right for any shape every edge of which is
        ///     visible from the centre (convex or star-shaped, like a squashed soft body)
        /// </summary>
        public void StarPolygon(Vector3 center, IReadOnlyList<Vector3> points, Color color)
        {
            if (points.Count < 3) return;
            int start = vertices.Count;
            vertices.Add(center);
            colors.Add(color);
            for (int i = 0; i < points.Count; i++)
            {
                vertices.Add(points[i]);
                colors.Add(color);
                triangles.Add(start);
                triangles.Add(start + 1 + i);
                triangles.Add(start + 1 + (i + 1) % points.Count);
            }
        }

        public void FillRect(Rect rect, Color color, float z = 0f)
        {
            int start = vertices.Count;
            vertices.Add(new Vector3(rect.xMin, rect.yMin, z));
            vertices.Add(new Vector3(rect.xMin, rect.yMax, z));
            vertices.Add(new Vector3(rect.xMax, rect.yMax, z));
            vertices.Add(new Vector3(rect.xMax, rect.yMin, z));
            for (int i = 0; i < 4; i++) colors.Add(color);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        /// <summary> Line with a width in world units, as a quad in the XY plane </summary>
        public void ThickLine(Vector3 a, Vector3 b, float width, Color color)
        {
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 1e-12f) return;
            Vector3 side = new Vector3(-dir.y, dir.x, 0f).normalized * (width * 0.5f);
            int start = vertices.Count;
            vertices.Add(a - side);
            vertices.Add(a + side);
            vertices.Add(b + side);
            vertices.Add(b - side);
            for (int i = 0; i < 4; i++) colors.Add(color);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        public void ThickPolyline(IReadOnlyList<Vector3> points, float width, Color color)
        {
            for (int i = 1; i < points.Count; i++) ThickLine(points[i - 1], points[i], width, color);
        }

        // ------------------------------------------------------------------ drawing

        /// <summary> Uploads the shapes and queues them for every camera this frame </summary>
        public void Render()
        {
            var mat = Material;
            if (mat == null) return;

            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.subMeshCount = 2;
            mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            mesh.SetIndices(lines, MeshTopology.Lines, 1, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);

            var parameters = new RenderParams(mat) { layer = Layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            if (triangles.Count > 0) Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.identity);
            if (lines.Count > 0) Graphics.RenderMesh(parameters, mesh, 1, Matrix4x4.identity);
        }
    }
}
