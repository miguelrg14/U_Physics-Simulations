// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     IMGUI helpers for the settings panel every demo draws on the right of the screen.
    ///     <code>
    ///     void OnGUI()
    ///     {
    ///         PanelGUI.Begin();
    ///         PanelGUI.Header("SIMULATION");
    ///         dt = PanelGUI.Slider("Time step", dt, 0.001f, 0.1f, "0.000 s");
    ///         PanelGUI.End();
    ///     }
    ///     </code>
    /// </summary>
    public static class PanelGUI
    {
        /// <summary> Width of the panel in reference pixels (1920x1080) </summary>
        public const float ReferenceWidth = 400f;

        static GUIStyle panel, header, text, muted, value;
        static float stylesScale = -1f;
        static Vector2 scroll;

        public static float Scale { get; private set; } = 1f;

        /// <summary> Width of the panel in screen pixels, margins included </summary>
        public static float ScreenWidth => Hidden ? 0f : (ReferenceWidth + 24f) * OverlayScale.Current;

        /// <summary> Draws the panel off screen, for pictures of the scene alone </summary>
        public static bool Hidden;

        /// <summary>
        ///     Screen pixels taken on the left by another overlay (the help panel while it is open)
        /// </summary>
        public static float LeftInset { get; set; }

        /// <summary>
        ///     Fraction of the screen width left free for the scene, between the left overlay and this panel
        /// </summary>
        public static float FreeScreenFraction => Mathf.Clamp01(1f - (ScreenWidth + LeftInset) / Mathf.Max(1, Screen.width));

        /// <summary> Fraction of the screen width taken on the left by <see cref="LeftInset"/> </summary>
        public static float LeftScreenFraction => Mathf.Clamp01(LeftInset / Mathf.Max(1, Screen.width));

        public static void Begin()
        {
            Scale = OverlayScale.Current;
            GUI.skin = LabSkin.Get(Scale);
            BuildStyles(Scale);

            float margin = 12 * Scale;
            float width = Mathf.Min(ReferenceWidth * Scale, Screen.width - margin * 2);
            var area = new Rect(Hidden ? Screen.width + margin : Screen.width - width - margin, margin, width, Screen.height - margin * 2);
            GUILayout.BeginArea(area);
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            GUILayout.BeginVertical(panel);
        }

        public static void End()
        {
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary> True when the mouse is over the panel, so demos can ignore clicks meant for it </summary>
        public static bool MouseOverPanel(Vector2 screenMouse)
        {
            // Screen coordinates have y up; the panel spans the whole height on the right
            return screenMouse.x > Screen.width - ScreenWidth;
        }

        public static void Title(string title, string subtitle = null)
        {
            GUILayout.Label(title, header);
            if (!string.IsNullOrEmpty(subtitle)) GUILayout.Label(subtitle, muted);
            Space(4);
        }

        public static void Header(string label)
        {
            Space(10);
            GUILayout.Label(label.ToUpperInvariant(), header);
        }

        public static void Text(string label) => GUILayout.Label(label, text);

        public static void Muted(string label) => GUILayout.Label(label, muted);

        public static void Space(float pixels) => GUILayout.Space(pixels * Scale);

        /// <summary> Label on the left, value on the right of the same line </summary>
        public static void Value(string label, string shown, Color? color = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, text);
            var style = value;
            if (color.HasValue) style = new GUIStyle(value) { normal = { textColor = color.Value } };
            GUILayout.Label(shown, style, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        public static float Slider(string label, float current, float min, float max, string format = "0.00")
        {
            Value(label, current.ToString(format));
            return GUILayout.HorizontalSlider(current, min, max);
        }

        public static int IntSlider(string label, int current, int min, int max)
        {
            Value(label, current.ToString());
            return Mathf.RoundToInt(GUILayout.HorizontalSlider(current, min, max));
        }

        /// <summary> Slider moving on a logarithmic scale, for values spanning several orders of magnitude </summary>
        public static float LogSlider(string label, float current, float min, float max, string format = "0.000")
        {
            Value(label, current.ToString(format));
            float t = Mathf.Log(Mathf.Max(current, min) / min) / Mathf.Log(max / min);
            t = GUILayout.HorizontalSlider(t, 0f, 1f);
            return min * Mathf.Pow(max / min, t);
        }

        public static bool Toggle(string label, bool current) => GUILayout.Toggle(current, label);

        public static bool Button(string label) => GUILayout.Button(label);

        public static int Toolbar(int selected, string[] options) => GUILayout.Toolbar(selected, options);

        public static T Toolbar<T>(T selected, string[] labels) where T : Enum
        {
            int index = Convert.ToInt32(selected);
            index = GUILayout.Toolbar(index, labels);
            return (T)Enum.ToObject(typeof(T), index);
        }

        /// <summary> Reserves a rectangle of the given height in the layout (for charts) </summary>
        public static Rect Reserve(float referenceHeight) =>
            GUILayoutUtility.GetRect(10, referenceHeight * Scale, GUILayout.ExpandWidth(true));

        static void BuildStyles(float scale)
        {
            if (Mathf.Approximately(scale, stylesScale) && panel != null) return;
            stylesScale = scale;
            panel = LabSkin.PanelStyle(scale, Mathf.RoundToInt(16 * scale));
            header = LabSkin.Label(14, scale, FontStyle.Bold, LabSkin.Accent);
            text = LabSkin.Label(15, scale, FontStyle.Normal, LabSkin.Text);
            muted = LabSkin.Label(14, scale, FontStyle.Normal, LabSkin.MutedText);
            value = LabSkin.Label(15, scale, FontStyle.Bold, Color.white, TextAnchor.UpperRight);
            value.wordWrap = false;
        }
    }
}
