// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Flat dark IMGUI skin shared by the menu, the demo panels and the in-demo navigation.
    ///     Call <c>GUI.skin = LabSkin.Get(scale)</c> at the start of OnGUI, before building styles from <c>GUI.skin</c>.
    /// </summary>
    public static class LabSkin
    {
        public static readonly Color Accent = new Color32(96, 190, 235, 255);
        public static readonly Color Text = new Color32(222, 227, 238, 255);
        public static readonly Color MutedText = new Color32(150, 158, 176, 255);
        public static readonly Color Background = new Color32(14, 16, 23, 255);
        public static readonly Color PanelColor = new Color(0.07f, 0.078f, 0.11f, 0.92f);

        static readonly Color Button = new Color32(42, 48, 68, 255);
        static readonly Color ButtonHover = new Color32(56, 64, 90, 255);
        static readonly Color ButtonPressed = new Color32(70, 80, 112, 255);
        static readonly Color Selected = new Color32(34, 84, 110, 255);
        static readonly Color SelectedHover = new Color32(42, 102, 132, 255);
        static readonly Color Track = new Color32(52, 58, 80, 255);

        static readonly Dictionary<int, GUISkin> skins = new Dictionary<int, GUISkin>();
        static readonly Dictionary<(int, Color), Texture2D> rects = new Dictionary<(int, Color), Texture2D>();

        public static GUISkin Get(float scale)
        {
            int key = Mathf.RoundToInt(scale * 100f);
            if (skins.TryGetValue(key, out var cached) && cached != null) return cached;

            var skin = Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
#if UNITY_WEBGL && !UNITY_EDITOR
            // The default font borrows bullets, minus signs and dashes from the system, and a browser has none to lend
            // Unity's own skin gets it too: text drawn before this one is set uses that
            GUI.skin.font = skin.font = Resources.Load<Font>("WebFont-Inter");
#endif
            int S(float v) => Mathf.Max(1, Mathf.RoundToInt(v * scale));

            // Buttons, also used by Toolbar and SelectionGrid ("on" is the selected option)
            int radius = S(5);
            var button = new GUIStyle(skin.button)
            {
                fontSize = S(14),
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(radius + 1, radius + 1, radius + 1, radius + 1),
                padding = new RectOffset(S(8), S(8), S(7), S(7)),
                margin = new RectOffset(S(2), S(2), S(3), S(3)),
                overflow = new RectOffset(0, 0, 0, 0),
            };
            Set(button.normal, RoundedRect(radius, Button), Text);
            Set(button.hover, RoundedRect(radius, ButtonHover), Color.white);
            Set(button.active, RoundedRect(radius, ButtonPressed), Color.white);
            Set(button.focused, RoundedRect(radius, Button), Text);
            Set(button.onNormal, RoundedRect(radius, Selected), Color.white);
            Set(button.onHover, RoundedRect(radius, SelectedHover), Color.white);
            Set(button.onActive, RoundedRect(radius, SelectedHover), Color.white);
            Set(button.onFocused, RoundedRect(radius, Selected), Color.white);
            skin.button = button;

            // Checkbox drawn as a small rounded square on the left of the text
            int box = S(16);
            var toggle = new GUIStyle(skin.toggle)
            {
                fontSize = S(15),
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                border = new RectOffset(box, 0, box, 0),
                padding = new RectOffset(box + S(8), 0, 0, S(2)),
                margin = new RectOffset(S(2), S(2), S(5), S(5)),
                imagePosition = ImagePosition.TextOnly,
            };
            var off = BoxTexture(box, false);
            var on = BoxTexture(box, true);
            Set(toggle.normal, off, Text);
            Set(toggle.hover, off, Color.white);
            Set(toggle.active, off, Color.white);
            Set(toggle.focused, off, Text);
            Set(toggle.onNormal, on, Text);
            Set(toggle.onHover, on, Color.white);
            Set(toggle.onActive, on, Color.white);
            Set(toggle.onFocused, on, Text);
            skin.toggle = toggle;

            // Slider: rounded track, accent thumb
            int thumb = S(16);
            var track = RoundedRect(S(3), Track);
            skin.horizontalSlider = new GUIStyle(skin.horizontalSlider)
            {
                border = new RectOffset(S(3), S(3), S(3), S(3)),
                fixedHeight = S(6),
                margin = new RectOffset(S(4), S(4), S(9), S(9)),
                padding = new RectOffset(0, 0, 0, 0),
                overflow = new RectOffset(0, 0, 0, 0),
                normal = { background = track }, hover = { background = track }, active = { background = track }, focused = { background = track },
            };
            var thumbNormal = RoundedRect(thumb / 2, Accent);
            var thumbHover = RoundedRect(thumb / 2, Color.white);
            skin.horizontalSliderThumb = new GUIStyle(skin.horizontalSliderThumb)
            {
                border = new RectOffset(0, 0, 0, 0),
                fixedWidth = thumb,
                fixedHeight = thumb,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                overflow = new RectOffset(0, 0, S(5), S(5)),
                normal = { background = thumbNormal }, hover = { background = thumbHover }, active = { background = thumbHover }, focused = { background = thumbNormal },
            };

            // Thin scrollbar without arrow buttons
            int bar = S(6);
            skin.verticalScrollbar = new GUIStyle(skin.verticalScrollbar)
            {
                fixedWidth = bar,
                border = new RectOffset(bar / 2, bar / 2, bar / 2, bar / 2),
                margin = new RectOffset(S(4), 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
                normal = { background = RoundedRect(Mathf.Max(1, bar / 2), new Color(1f, 1f, 1f, 0.05f)) },
            };
            skin.verticalScrollbarThumb = new GUIStyle(skin.verticalScrollbarThumb)
            {
                fixedWidth = bar,
                border = new RectOffset(bar / 2, bar / 2, bar / 2, bar / 2),
                normal = { background = RoundedRect(Mathf.Max(1, bar / 2), new Color(1f, 1f, 1f, 0.28f)) },
            };
            skin.verticalScrollbarUpButton = new GUIStyle { fixedHeight = 0, fixedWidth = 0 };
            skin.verticalScrollbarDownButton = new GUIStyle { fixedHeight = 0, fixedWidth = 0 };

            skin.label = new GUIStyle(skin.label) { fontSize = S(15), wordWrap = true, normal = { textColor = Text } };

            return skins[key] = skin;
        }

        /// <summary> A fixed-width system font, or null in a web build, where there are none: styles then keep the skin's font </summary>
        public static Font Monospace(int size)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return null;
#else
            return Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Cascadia Mono", "Courier New", "Menlo", "monospace" }, size);
#endif
        }

        /// <summary> Dark rounded panel with <paramref name="padding"/> pixels inside </summary>
        public static GUIStyle PanelStyle(float scale, int padding)
        {
            int radius = Mathf.Max(2, Mathf.RoundToInt(10 * scale));
            return new GUIStyle
            {
                padding = new RectOffset(padding, padding, padding, padding),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(radius, radius, radius, radius),
                normal = { background = RoundedRect(radius, PanelColor) },
            };
        }

        /// <summary> Label style with a size in reference pixels </summary>
        public static GUIStyle Label(float size, float scale, FontStyle style, Color color, TextAnchor anchor = TextAnchor.UpperLeft) =>
            new GUIStyle(GUI.skin.label)
            {
                fontSize = OverlayScale.Font(size, scale),
                fontStyle = style,
                wordWrap = true,
                alignment = anchor,
                normal = { textColor = color },
            };

        static readonly Dictionary<(int, Color), GUIStyle> roundedStyles = new Dictionary<(int, Color), GUIStyle>();

        /// <summary>
        ///     Draws a filled rounded rectangle in GUI coordinates. Unlike <c>GUI.DrawTexture</c>, the corners keep
        ///     their radius whatever the size of the rectangle (the texture is 9-sliced).
        /// </summary>
        public static void DrawRounded(Rect rect, float radius, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            int r = Mathf.Max(1, Mathf.RoundToInt(radius));
            if (!roundedStyles.TryGetValue((r, color), out var style) || style.normal.background == null)
            {
                style = new GUIStyle
                {
                    border = new RectOffset(r, r, r, r),
                    normal = { background = RoundedRect(r, color) },
                };
                roundedStyles[(r, color)] = style;
            }
            style.Draw(rect, false, false, false, false);
        }

        /// <summary>
        ///     9-sliceable rounded rectangle: (2r+1)² pixels, anti-aliased corners. Cached by radius and colour.
        /// </summary>
        public static Texture2D RoundedRect(int radius, Color color)
        {
            radius = Mathf.Max(1, radius);
            if (rects.TryGetValue((radius, color), out var cached) && cached != null) return cached;

            int size = radius * 2 + 1;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance from the pixel centre to the rounded square of half-size radius + 0.5
                float px = Mathf.Abs(x + 0.5f - size * 0.5f);
                float py = Mathf.Abs(y + 0.5f - size * 0.5f);
                float d = new Vector2(Mathf.Max(px - 0.5f, 0f), Mathf.Max(py - 0.5f, 0f)).magnitude - radius;
                float alpha = Mathf.Clamp01(0.5f - d);
                pixels[y * size + x] = new Color(color.r, color.g, color.b, color.a * alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return rects[(radius, color)] = texture;
        }

        static void Set(GUIStyleState state, Texture2D background, Color textColor)
        {
            state.background = background;
            state.textColor = textColor;
        }

        static Texture2D BoxTexture(int size, bool on)
        {
            // One extra transparent column and row: the style stretches those, so only the box is drawn
            int full = size + 1;
            var texture = new Texture2D(full, full, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
            };
            var pixels = new Color[full * full];
            float radius = size * 0.22f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius);
                float py = Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius);
                float d = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude + Mathf.Min(Mathf.Max(px, py), 0f) - radius;
                float alpha = Mathf.Clamp01(0.5f - d);
                Color c = on ? Accent : (d > -1.5f ? new Color(0.55f, 0.6f, 0.7f) : new Color(0.12f, 0.13f, 0.18f));
                // Rows go bottom to top: the box takes the top rows so it sits in the top-left slice
                pixels[(y + 1) * full + x] = new Color(c.r, c.g, c.b, alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }
    }
}
