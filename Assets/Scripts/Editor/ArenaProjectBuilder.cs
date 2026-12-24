using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VanguardArena.Core.Waves;
using VanguardArena.Runtime.Data;
using VanguardArena.Runtime.Systems;
using VanguardArena.Runtime.UI;

namespace VanguardArena.Editor
{
    /// <summary>
    /// Deterministic Unity Editor builder that natively generates ScriptableObject assets,
    /// wires MainArena.unity, configures Build Settings, and builds production WebGL output.
    /// Invocable from the Unity Menu or headless CI via -executeMethod.
    /// </summary>
    public static class ArenaProjectBuilder
    {
        private const string ResourcesFolder = "Assets/Resources";
        private const string ScenesFolder = "Assets/Scenes";
        private const string MainScenePath = "Assets/Scenes/MainArena.unity";
        private const string BalanceAssetPath = "Assets/Resources/ArenaBalance.asset";
        private const string WaveAssetPath = "Assets/Resources/WaveConfig.asset";

        [MenuItem("Tools/Vanguard Arena/1. Build Scene & Default Assets")]
        public static void BuildSceneAndAssets()
        {
            ConfigureArtTextureImporters();
            EnsureFolder(ResourcesFolder);
            EnsureFolder(ScenesFolder);

            ArenaBalanceSO balance = EnsureBalanceAsset();
            WaveConfigSO waveConfig = EnsureWaveConfigAsset();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = balance.CameraOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.048f, 0.075f, 1f);
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.AddComponent<AudioListener>();

            var gameManagerGo = new GameObject("GameManager");
            var gm = gameManagerGo.AddComponent<GameManager>();
            var soGm = new SerializedObject(gm);
            soGm.FindProperty("_balanceConfig").objectReferenceValue = balance;
            soGm.FindProperty("_waveConfig").objectReferenceValue = waveConfig;
            soGm.ApplyModifiedPropertiesWithoutUndo();

            var hudGo = new GameObject("ArenaHudController");
            var hud = hudGo.AddComponent<ArenaHudController>();
            var soHud = new SerializedObject(hud);
            soHud.FindProperty("_gameManager").objectReferenceValue = gm;
            soHud.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, MainScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScenePath, true) };

            PlayerSettings.companyName = "NguyenDinhBao";
            PlayerSettings.productName = "Vanguard Arena";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.template = "PROJECT:VanguardMinimal";

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ArenaProjectBuilder] Successfully built {MainScenePath} and default ScriptableObject configs.");
        }

        [MenuItem("Tools/Vanguard Arena/2. Build WebGL (Builds/WebGL)")]
        public static void BuildWebGL()
        {
            BuildSceneAndAssets();

            string outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "WebGL"));
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, true);
            }

            Directory.CreateDirectory(outputDir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = outputDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"[ArenaProjectBuilder] WebGL build failed: {summary.result} (errors: {summary.totalErrors})");
            }

            Debug.Log($"[ArenaProjectBuilder] WebGL build succeeded at {outputDir} ({summary.totalSize / (1024f * 1024f):0.00} MB, {summary.totalTime.TotalSeconds:0.0}s).");
        }

        public static ArenaBalanceSO EnsureBalanceAsset()
        {
            EnsureFolder(ResourcesFolder);
            ArenaBalanceSO asset = AssetDatabase.LoadAssetAtPath<ArenaBalanceSO>(BalanceAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ArenaBalanceSO>();
                AssetDatabase.CreateAsset(asset, BalanceAssetPath);
            }

            EditorUtility.SetDirty(asset);
            return asset;
        }

        public static WaveConfigSO EnsureWaveConfigAsset()
        {
            EnsureFolder(ResourcesFolder);
            WaveConfigSO asset = AssetDatabase.LoadAssetAtPath<WaveConfigSO>(WaveAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<WaveConfigSO>();
                asset.Document = WaveConfigValidator.CreateDefaultDocument();
                AssetDatabase.CreateAsset(asset, WaveAssetPath);
            }
            else if (asset.Document == null || asset.Document.SchemaVersion < 2)
            {
                asset.Document = WaveConfigValidator.CreateDefaultDocument();
            }

            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void ConfigureArtTextureImporters()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Art" });
            int updated = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    changed = true;
                }

                if (importer.npotScale != TextureImporterNPOTScale.None)
                {
                    importer.npotScale = TextureImporterNPOTScale.None;
                    changed = true;
                }

                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    changed = true;
                }

                if (importer.maxTextureSize < 4096)
                {
                    importer.maxTextureSize = 4096;
                    changed = true;
                }

                if (importer.filterMode != FilterMode.Bilinear)
                {
                    importer.filterMode = FilterMode.Bilinear;
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                    updated++;
                }
            }

            Debug.Log($"[ArenaProjectBuilder] Configured {updated}/{guids.Length} art textures (NPOT=None, MaxSize=4096).");
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string name = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
