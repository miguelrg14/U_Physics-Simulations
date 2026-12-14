// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using PhysicsSim.Shared;

namespace PhysicsSim.Menu
{
    /// <summary>
    ///     Demo selection menu, drawn with IMGUI from <see cref="DemoCatalog"/>:
    ///     on the left the demos grouped by category, on the right a preview of the one under the mouse
    ///     (or chosen with the arrow keys) with a Play button. Planned demos are listed but cannot be played.
    ///     Adding a demo only takes a catalog entry and its scene.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        /// <summary> Demo shown when coming back, so the menu opens where the user left it </summary>
        static string lastScene;

        readonly List<DemoInfo> ordered = new List<DemoInfo>();
        readonly Dictionary<string, Texture2D> thumbnails = new Dictionary<string, Texture2D>();
        readonly Dictionary<int, Rect> rowRects = new Dictionary<int, Rect>();
        int current;
        Vector2 listScroll, detailScroll;

        GUIStyle title, subtitle, author, category, blurb, row, rowNumber, rowTag, detailTag, detailTitle, detailText, header, play;
        float stylesScale = -1f;

        void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            foreach (string c in DemoCatalog.Categories)
                foreach (var demo in DemoCatalog.Demos)
                    if (demo.Category == c) ordered.Add(demo);

            current = Mathf.Max(0, ordered.FindIndex(d => d.Playable && d.Scene == lastScene));
            if (!ordered[current].Playable) current = Mathf.Max(0, ordered.FindIndex(d => d.Playable));

            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = LabSkin.Background;
            }
        }

        void Update()
        {
            if (ordered.Count == 0) return;
            if (LabInput.MouseDelta.sqrMagnitude > 0f)
            {
                // Input System y goes up, GUI y goes down
                Vector2 mouse = LabInput.MousePosition;
                mouse.y = Screen.height - mouse.y;
                foreach (var pair in rowRects)
                    if (pair.Value.Contains(mouse)) current = pair.Key;
            }
            if (LabInput.KeyDown(Key.DownArrow)) current = (current + 1) % ordered.Count;
            if (LabInput.KeyDown(Key.UpArrow)) current = (current - 1 + ordered.Count) % ordered.Count;
            if (LabInput.KeyDown(Key.Enter) || LabInput.KeyDown(Key.NumpadEnter)) Play(ordered[current]);
        }

        void OnGUI()
        {
            float scale = OverlayScale.Current;
            GUI.skin = LabSkin.Get(scale);
            BuildStyles(scale);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0,
                            LabSkin.Background, 0, 0);

            float margin = 48 * scale;
            bool wide = Screen.width / scale > 1250f;
            float listWidth = wide ? Mathf.Min(620 * scale, Screen.width * 0.42f) : Screen.width - margin * 2;
            var listArea = new Rect(margin, margin, listWidth, Screen.height - margin * 2);
            DrawList(listArea, scale);

            if (wide && ordered.Count > 0)
            {
                float x = listArea.xMax + margin;
                DrawDetail(new Rect(x, margin, Screen.width - x - margin, Screen.height - margin * 2), ordered[current], scale);
            }
        }

        void DrawList(Rect area, float scale)
        {
            GUILayout.BeginArea(area);
            GUILayout.Label(DemoCatalog.AppTitle, title);
            GUILayout.Label(DemoCatalog.AppSubtitle, subtitle);
            GUILayout.Label(DemoCatalog.Author, author);
            GUILayout.Space(18 * scale);

            listScroll = GUILayout.BeginScrollView(listScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            string lastCategory = null;
            for (int i = 0; i < ordered.Count; i++)
            {
                var demo = ordered[i];
                if (demo.Category != lastCategory)
                {
                    lastCategory = demo.Category;
                    GUILayout.Space(12 * scale);
                    var c = new GUIStyle(category) { normal = { textColor = DemoCatalog.CategoryColor(demo.Category) } };
                    GUILayout.Label(demo.Category.ToUpperInvariant(), c);
                    GUILayout.Label(DemoCatalog.CategoryBlurb(demo.Category), blurb);
                    GUILayout.Space(4 * scale);
                }
                DrawRow(i, demo, scale);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawRow(int index, DemoInfo demo, float scale)
        {
            Rect rect = GUILayoutUtility.GetRect(10, 44 * scale, GUILayout.ExpandWidth(true));
            bool hover = rect.Contains(Event.current.mousePosition);
            // Remember where the row is on screen: Update() selects the row under the mouse between frames,
            // so the layout of the detail panel never changes in the middle of an OnGUI pass
            if (Event.current.type == EventType.Repaint)
                rowRects[index] = GUIUtility.GUIToScreenRect(rect);
            bool selected = index == current;

            if (selected || hover)
                LabSkin.DrawRounded(rect, 6 * scale, new Color32(30, 36, 52, 255));
            if (selected)
                LabSkin.DrawRounded(new Rect(rect.x, rect.y + 8 * scale, 4 * scale, rect.height - 16 * scale),
                                    2 * scale, DemoCatalog.CategoryColor(demo.Category));

            var numberRect = new Rect(rect.x + 16 * scale, rect.y, 40 * scale, rect.height);
            GUI.Label(numberRect, demo.Number, rowNumber);
            var titleStyle = demo.Playable ? row : new GUIStyle(row) { normal = { textColor = LabSkin.MutedText } };
            GUI.Label(new Rect(numberRect.xMax, rect.y, rect.width - 160 * scale, rect.height), demo.Title, titleStyle);
            if (!demo.Playable)
                GUI.Label(new Rect(rect.xMax - 110 * scale, rect.y, 100 * scale, rect.height), "PLANNED", rowTag);

            if (Event.current.type == EventType.MouseDown && hover)
            {
                current = index;
                if (demo.Playable) Play(demo);
                Event.current.Use();
            }
        }

        void DrawDetail(Rect area, DemoInfo demo, float scale)
        {
            LabSkin.DrawRounded(area, 12 * scale, new Color32(24, 28, 40, 255));
            float pad = 28 * scale;
            var inner = new Rect(area.x + pad, area.y + pad, area.width - pad * 2, area.height - pad * 2);

            GUILayout.BeginArea(inner);
            detailScroll = GUILayout.BeginScrollView(detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);

            // Thumbnail (16:9) or a placeholder with the category colour
            // 16:9, but never more than 45% of the panel, so the text below fits without scrolling
            Rect preview = GUILayoutUtility.GetRect(10, Mathf.Min(inner.width * 9f / 16f, inner.height * 0.45f), GUILayout.ExpandWidth(true));
            var thumbnail = Thumbnail(demo);
            if (thumbnail != null)
                GUI.DrawTexture(preview, thumbnail, ScaleMode.ScaleAndCrop);
            else
            {
                Color c = DemoCatalog.CategoryColor(demo.Category);
                LabSkin.DrawRounded(preview, 8 * scale, new Color(c.r, c.g, c.b, 0.12f));
                GUI.Label(preview, demo.Playable ? demo.Technique : "Coming soon",
                          new GUIStyle(detailTitle) { alignment = TextAnchor.MiddleCenter, normal = { textColor = c } });
            }

            GUILayout.Space(16 * scale);
            var tag = new GUIStyle(detailTag) { normal = { textColor = DemoCatalog.CategoryColor(demo.Category) } };
            GUILayout.Label($"{demo.Number} · {demo.Technique}".ToUpperInvariant(), tag);
            GUILayout.Label(demo.Title, detailTitle);
            GUILayout.Label(demo.Description, detailText);

            if (!string.IsNullOrEmpty(demo.WhatToWatch))
            {
                GUILayout.Space(12 * scale);
                GUILayout.Label("WHAT TO WATCH", header);
                GUILayout.Label(demo.WhatToWatch, detailText);
            }
            if (!string.IsNullOrEmpty(demo.Inspiration))
            {
                GUILayout.Space(12 * scale);
                GUILayout.Label("LEARNED FROM", header);
                GUILayout.Label(demo.Inspiration, detailText);
            }

            GUILayout.Space(18 * scale);
            GUI.enabled = demo.Playable;
            if (GUILayout.Button(demo.Playable ? "Play  (Enter)" : "Planned", play, GUILayout.Width(220 * scale)))
                Play(demo);
            GUI.enabled = true;

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        Texture2D Thumbnail(DemoInfo demo)
        {
            if (!demo.Playable) return null;
            if (!thumbnails.TryGetValue(demo.Scene, out var texture))
                thumbnails[demo.Scene] = texture = Resources.Load<Texture2D>($"{DemoNavigator.ThumbnailsFolder}/{demo.Scene}");
            return texture;
        }

        static void Play(DemoInfo demo)
        {
            if (!demo.Playable) return;
            lastScene = demo.Scene;
            SceneManager.LoadScene(demo.Scene);
        }

        void BuildStyles(float scale)
        {
            if (Mathf.Approximately(scale, stylesScale) && title != null) return;
            stylesScale = scale;

            title = LabSkin.Label(56, scale, FontStyle.Bold, Color.white);
            subtitle = LabSkin.Label(21, scale, FontStyle.Normal, LabSkin.MutedText);
            author = LabSkin.Label(18, scale, FontStyle.Bold, LabSkin.Accent);
            category = LabSkin.Label(14, scale, FontStyle.Bold, LabSkin.Accent);
            blurb = LabSkin.Label(15, scale, FontStyle.Normal, LabSkin.MutedText);
            row = LabSkin.Label(19, scale, FontStyle.Bold, LabSkin.Text, TextAnchor.MiddleLeft);
            row.wordWrap = false;
            rowNumber = LabSkin.Label(16, scale, FontStyle.Bold, LabSkin.MutedText, TextAnchor.MiddleLeft);
            rowTag = LabSkin.Label(12, scale, FontStyle.Bold, LabSkin.MutedText, TextAnchor.MiddleRight);
            detailTag = LabSkin.Label(14, scale, FontStyle.Bold, LabSkin.Accent);
            detailTitle = LabSkin.Label(32, scale, FontStyle.Bold, Color.white);
            detailText = LabSkin.Label(17, scale, FontStyle.Normal, new Color32(205, 210, 222, 255));
            header = LabSkin.Label(13, scale, FontStyle.Bold, LabSkin.Accent);
            play = new GUIStyle(GUI.skin.button) { fontSize = OverlayScale.Font(18, scale), fixedHeight = 48 * scale };
        }
    }
}
