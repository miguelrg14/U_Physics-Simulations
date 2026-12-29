// Miguel Rodríguez Gallego
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using PhysicsSim.Shared;

namespace PhysicsSim.Menu
{
    /// <summary>
    ///     Persistent helper created automatically on startup. Inside any demo it draws:
    ///     <list type="bullet">
    ///         <item>a help panel with the technique, controls and what to watch (H to toggle)</item>
    ///         <item>a "Menu" button (or Esc) to go back to the main menu</item>
    ///     </list>
    ///     In the editor, F12 saves a screenshot of the current demo as its menu thumbnail.
    /// </summary>
    public class DemoNavigator : MonoBehaviour
    {
        public const string ThumbnailsFolder = "DemoThumbnails";

        static DemoNavigator instance;

        bool showHelp = true;
        bool hideOverlay;
        bool hasDemoInfo;
        DemoInfo currentDemo;
        Vector2 helpScroll;

        GUIStyle panelStyle, titleStyle, accentStyle, textStyle, headerStyle, buttonStyle;
        float stylesScale = -1f;

        static bool InMenu => SceneManager.GetActiveScene().name == DemoCatalog.MenuScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[DemoNavigator]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DemoNavigator>();

            // Command line capture, for thumbnails and checks without a person at the keyboard:
            //   Player.exe -captureScene INT_Integrators -captureOut shot.png [-captureDelay 4]
            string captureScene = Argument("-captureScene");
            string captureOut = Argument("-captureOut");
            if (captureScene != null && captureOut != null)
            {
                float.TryParse(Argument("-captureDelay") ?? "4", System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out float delay);
                // -captureClean 1: the scene alone, without panels (thumbnails)
                if (Argument("-captureClean") != null) instance.hideOverlay = PanelGUI.Hidden = true;
                instance.StartCoroutine(instance.CaptureAndQuit(captureScene, captureOut, delay));
            }
        }

        static string Argument(string name)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        IEnumerator CaptureAndQuit(string scene, string path, float delay)
        {
            Application.runInBackground = true; // or it stops when another window is on top
            if (scene != DemoCatalog.MenuScene || !InMenu) SceneManager.LoadScene(scene);
            // The average frame of the last seconds goes to the log, for timings
            float window = Mathf.Min(4f, delay * 0.5f);
            yield return new WaitForSecondsRealtime(delay - window);
            int first = Time.frameCount;
            float start = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(window);
            float ms = (Time.realtimeSinceStartup - start) * 1000f / Mathf.Max(1, Time.frameCount - first);
            Debug.Log($"[Capture] {scene}: {ms:0.0} ms per frame, {1000f / ms:0} fps on {SystemInfo.graphicsDeviceName}");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            hasDemoInfo = DemoCatalog.TryGet(scene.name, out currentDemo);
            showHelp = true;
        }

        void Update()
        {
            if (InMenu) return;
            if (LabInput.KeyDown(Key.Escape)) BackToMenu();
            if (LabInput.KeyDown(Key.H)) showHelp = !showHelp;
#if UNITY_EDITOR
            if (LabInput.KeyDown(Key.F12)) StartCoroutine(CaptureThumbnail());
#endif
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout) PanelGUI.LeftInset = 0f;
            if (InMenu || hideOverlay) return;

            float scale = OverlayScale.Current;
            GUI.skin = LabSkin.Get(scale);
            BuildStyles(scale);
            GUI.depth = -1000;

            float margin = 12 * scale;
            var menuContent = new GUIContent("Menu  (Esc)");
            Vector2 menuSize = buttonStyle.CalcSize(menuContent);
            var menuRect = new Rect(margin, Screen.height - menuSize.y - margin, menuSize.x, menuSize.y);
            if (GUI.Button(menuRect, menuContent, buttonStyle)) BackToMenu();

            if (!hasDemoInfo) return;

            var helpContent = new GUIContent(showHelp ? "Hide help (H)" : "Help (H)");
            Vector2 helpSize = buttonStyle.CalcSize(helpContent);
            var helpRect = new Rect(menuRect.xMax + 8 * scale, menuRect.y, helpSize.x, helpSize.y);
            if (GUI.Button(helpRect, helpContent, buttonStyle)) showHelp = !showHelp;

            if (showHelp) DrawHelpPanel(scale, menuRect.y - margin);
        }

        void DrawHelpPanel(float scale, float bottom)
        {
            float margin = 12 * scale;
            // Leaves room for the settings panel on the right
            float width = Mathf.Min(400 * scale, Screen.width - PanelGUI.ScreenWidth - margin * 2);
            if (width < 160 * scale) return;
            var area = new Rect(margin, margin, width, Mathf.Max(0, bottom - margin));
            // 2D cameras frame the scene in the space between this panel and the settings panel
            PanelGUI.LeftInset = area.xMax;

            GUILayout.BeginArea(area);
            helpScroll = GUILayout.BeginScrollView(helpScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            GUILayout.BeginVertical(panelStyle);

            GUILayout.Label($"{currentDemo.Number} · {currentDemo.Title}".ToUpperInvariant(), accentStyle);
            GUILayout.Label(currentDemo.Technique, titleStyle);
            GUILayout.Label(currentDemo.Description, textStyle);

            GUILayout.Space(10 * scale);
            GUILayout.Label("CONTROLS", headerStyle);
            foreach (string control in currentDemo.Controls)
                GUILayout.Label("•  " + control, textStyle);

            if (!string.IsNullOrEmpty(currentDemo.WhatToWatch))
            {
                GUILayout.Space(10 * scale);
                GUILayout.Label("WHAT TO WATCH", headerStyle);
                GUILayout.Label(currentDemo.WhatToWatch, textStyle);
            }

            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void BuildStyles(float scale)
        {
            if (Mathf.Approximately(scale, stylesScale) && panelStyle != null) return;
            stylesScale = scale;

            panelStyle = LabSkin.PanelStyle(scale, Mathf.RoundToInt(18 * scale));
            titleStyle = LabSkin.Label(26, scale, FontStyle.Bold, Color.white);
            accentStyle = LabSkin.Label(13, scale, FontStyle.Bold, LabSkin.Accent);
            headerStyle = LabSkin.Label(13, scale, FontStyle.Bold, LabSkin.Accent);
            textStyle = LabSkin.Label(16, scale, FontStyle.Normal, new Color32(205, 210, 222, 255));

            int padX = Mathf.RoundToInt(14 * scale);
            int padY = Mathf.RoundToInt(8 * scale);
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = OverlayScale.Font(16, scale),
                wordWrap = false,
                padding = new RectOffset(padX, padX, padY, padY),
            };
        }

        public static void BackToMenu()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(DemoCatalog.MenuScene);
        }

#if UNITY_EDITOR
        /// <summary> Saves the current frame (without this overlay) as the menu thumbnail of the demo </summary>
        IEnumerator CaptureThumbnail()
        {
            string scene = SceneManager.GetActiveScene().name;
            string folder = $"Assets/_Menu/Resources/{ThumbnailsFolder}";
            System.IO.Directory.CreateDirectory(folder);
            string path = $"{folder}/{scene}.png";

            hideOverlay = true;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            yield return null;
            hideOverlay = false;

            UnityEditor.AssetDatabase.Refresh();
            Debug.Log($"[DemoNavigator] Thumbnail saved: {path}");
        }
#endif
    }
}
