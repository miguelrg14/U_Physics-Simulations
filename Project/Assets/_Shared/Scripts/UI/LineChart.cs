// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Samples (x, y) of one line of a <see cref="LineChart"/>. Keeps at most <see cref="Capacity"/> points over
    ///     the whole run: when it fills up it drops every other point and from then on keeps one sample in two,
    ///     so a long run still fits with an even spacing.
    /// </summary>
    public class ChartSeries
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        public Color Color;
        public bool Visible = true;
        public int Capacity { get; }

        int stride = 1;
        int skipped;

        public ChartSeries(Color color, int capacity = 512)
        {
            Color = color;
            Capacity = Mathf.Max(8, capacity);
        }

        public void Add(float x, float y)
        {
            if (float.IsNaN(y) || float.IsInfinity(y)) return;
            if (++skipped < stride) return;
            skipped = 0;
            Points.Add(new Vector2(x, y));
            if (Points.Count < Capacity) return;

            for (int i = 0; i < Points.Count / 2; i++) Points[i] = Points[i * 2];
            Points.RemoveRange(Points.Count / 2, Points.Count - Points.Count / 2);
            stride *= 2;
        }

        public void Clear()
        {
            Points.Clear();
            stride = 1;
            skipped = 0;
        }
    }

    /// <summary>
    ///     Line chart drawn inside an IMGUI rectangle with GL lines. Call from OnGUI; it only draws on Repaint.
    /// </summary>
    public static class LineChart
    {
        static GUIStyle axisStyle;
        static float axisScale = -1f;

        /// <param name="rect">GUI rectangle, as returned by <see cref="PanelGUI.Reserve"/></param>
        /// <param name="yMin">Lower bound; NaN to fit the data</param>
        /// <param name="yMax">Upper bound; NaN to fit the data</param>
        /// <param name="format">Number format of the axis labels</param>
        public static void Draw(Rect rect, IReadOnlyList<ChartSeries> series, float yMin = float.NaN, float yMax = float.NaN,
                                string format = "0.##", string caption = null)
        {
            float scale = OverlayScale.Current;
            if (axisStyle == null || !Mathf.Approximately(scale, axisScale))
            {
                axisScale = scale;
                axisStyle = LabSkin.Label(12, scale, FontStyle.Normal, LabSkin.MutedText);
                axisStyle.clipping = TextClipping.Overflow; axisStyle.padding = new RectOffset();
                axisStyle.wordWrap = false;
            }

            // Range of the data
            float xMin = float.MaxValue, xMax = float.MinValue, dataMin = float.MaxValue, dataMax = float.MinValue;
            foreach (var s in series)
            {
                if (!s.Visible) continue;
                foreach (var p in s.Points)
                {
                    xMin = Mathf.Min(xMin, p.x);
                    xMax = Mathf.Max(xMax, p.x);
                    dataMin = Mathf.Min(dataMin, p.y);
                    dataMax = Mathf.Max(dataMax, p.y);
                }
            }
            bool empty = xMin > xMax;
            if (empty) { xMin = 0; xMax = 1; dataMin = 0; dataMax = 1; }
            if (float.IsNaN(yMin)) yMin = dataMin;
            if (float.IsNaN(yMax)) yMax = dataMax;
            if (yMax - yMin < 1e-6f) { yMax += 0.5f; yMin -= 0.5f; }
            if (xMax - xMin < 1e-6f) xMax = xMin + 1f;

            LabSkin.DrawRounded(rect, 4 * scale, new Color(1f, 1f, 1f, 0.04f));
            if (caption != null) GUI.Label(new Rect(rect.x + 6 * scale, rect.y + 2 * scale, rect.width, 18 * scale), caption, axisStyle);
            GUI.Label(new Rect(rect.x + 6 * scale, rect.yMax - 18 * scale, rect.width, 18 * scale), yMin.ToString(format), axisStyle);
            GUI.Label(new Rect(rect.xMax - 90 * scale, rect.y + 2 * scale, 84 * scale, 18 * scale),
                      yMax.ToString(format), new GUIStyle(axisStyle) { alignment = TextAnchor.UpperRight });

            if (Event.current.type != EventType.Repaint || empty) return;
            var material = ShapeBatch.OverlayMaterial;
            if (material == null) return;

            // GL works in screen pixels: convert the GUI rectangle (which may be inside an area or a scroll view)
            Rect screen = GUIUtility.GUIToScreenRect(rect);
            float pad = 4 * scale;
            Rect plot = new Rect(screen.x + pad, screen.y + pad, screen.width - pad * 2, screen.height - pad * 2);
            Vector3 ToPixel(Vector2 p) => new Vector3(
                plot.x + (p.x - xMin) / (xMax - xMin) * plot.width,
                plot.yMax - Mathf.Clamp01((p.y - yMin) / (yMax - yMin)) * plot.height, 0f);

            material.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
            GL.Begin(GL.LINES);

            // Zero line when the range crosses it
            if (yMin < 0f && yMax > 0f)
            {
                GL.Color(new Color(1f, 1f, 1f, 0.15f));
                GL.Vertex(ToPixel(new Vector2(xMin, 0f)));
                GL.Vertex(ToPixel(new Vector2(xMax, 0f)));
            }

            foreach (var s in series)
            {
                if (!s.Visible) continue;
                GL.Color(s.Color);
                for (int i = 1; i < s.Points.Count; i++)
                {
                    GL.Vertex(ToPixel(s.Points[i - 1]));
                    GL.Vertex(ToPixel(s.Points[i]));
                }
            }
            GL.End();
            GL.PopMatrix();
        }
    }
}
