// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PhysicsSim.Menu;
using PhysicsSim.Shared;

namespace PhysicsSim.Editor
{
    /// <summary>
    ///     Keeps the scenes and the build profile in step with the code:
    ///     <list type="bullet">
    ///         <item>creates the main menu scene if it is missing</item>
    ///         <item>creates the scene of every <see cref="DemoSceneAttribute"/> demo that has none, next to its script</item>
    ///         <item>puts the main menu first in the build settings, then every playable demo of the catalog</item>
    ///     </list>
    ///     From the command line: <c>Unity -batchmode -quit -projectPath Project -executeMethod PhysicsSim.Editor.ProjectSetup.Run</c>
    /// </summary>
    public static class ProjectSetup
    {
        const string MenuScenePath = "Assets/_Menu/Scenes/" + DemoCatalog.MenuScene + ".unity";

        [MenuItem("Lab/Rebuild scenes and build settings")]
        public static void Run()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            CreateMenuScene();
            foreach (var type in TypeCache.GetTypesWithAttribute<DemoSceneAttribute>())
                CreateDemoScene(type);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectSetup] Scenes and build settings are up to date");
        }

        /// <summary>
        ///     Windows player in <c>Builds/Windows</c> (next to the project), for local checks:
        ///     <c>Unity -batchmode -quit -projectPath Project -executeMethod PhysicsSim.Editor.ProjectSetup.BuildWindows</c>
        /// </summary>
        public static void BuildWindows()
        {
            Run();
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Path.Combine("Builds", "Windows", PlayerSettings.productName + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[ProjectSetup] Windows build: {report.summary.result}, {report.summary.totalErrors} errors");
            if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        static void CreateMenuScene()
        {
            if (File.Exists(MenuScenePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(MenuScenePath));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = LabSkin.Background;
            new GameObject("MainMenu", typeof(MainMenu));
            EditorSceneManager.SaveScene(scene, MenuScenePath);
            Debug.Log($"[ProjectSetup] Created {MenuScenePath}");
        }

        static void CreateDemoScene(Type type)
        {
            var attribute = (DemoSceneAttribute)Attribute.GetCustomAttribute(type, typeof(DemoSceneAttribute));
            string scriptPath = ScriptPath(type);
            if (scriptPath == null)
            {
                Debug.LogWarning($"[ProjectSetup] No script file found for {type.FullName}; scene {attribute.SceneName} not created");
                return;
            }

            // Assets/NN_Demo/Scripts/X.cs -> Assets/NN_Demo/Scenes/SceneName.unity
            string scriptFolder = Path.GetDirectoryName(scriptPath).Replace('\\', '/');
            string demoFolder = scriptFolder;
            while (Path.GetFileName(demoFolder) is "Scripts" or "Core" && demoFolder.Contains('/'))
                demoFolder = Path.GetDirectoryName(demoFolder).Replace('\\', '/');
            string scenePath = $"{demoFolder}/Scenes/{attribute.SceneName}.unity";
            if (File.Exists(scenePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(scenePath));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera();
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            new GameObject(type.Name, type);
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log($"[ProjectSetup] Created {scenePath}");
        }

        static Camera CreateCamera()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(18, 20, 28, 255);
            go.transform.position = new Vector3(0f, 0f, -10f);
            return camera;
        }

        static string ScriptPath(Type type)
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:MonoScript {type.Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script != null && script.GetClass() == type) return path;
            }
            return null;
        }

        static void UpdateBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MenuScenePath, true) };
            var allScenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
                                         .Select(AssetDatabase.GUIDToAssetPath)
                                         .ToList();
            foreach (var demo in DemoCatalog.Demos.Where(d => d.Playable))
            {
                string path = allScenes.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == demo.Scene);
                if (path == null)
                {
                    Debug.LogWarning($"[ProjectSetup] Scene {demo.Scene} of demo {demo.Number} not found");
                    continue;
                }
                if (scenes.All(s => s.path != path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
