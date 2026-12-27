#if UNITY_EDITOR
#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Chubiki.EditorTools
{
    /// <summary>
    /// Инструменты сборки (билда) игры «Чубики» из меню Unity (Tools → Chubiki Build)
    /// и в headless-режиме через unity build --execute-method.
    /// </summary>
    public static class ChubikiBuildTools
    {
        private const string FallbackScenePath = "Assets/Scenes/SampleScene.unity";

        private static string BuildsRootDir =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds"));

        [MenuItem("Tools/Chubiki Build/Build Linux x64 (Chubiki)")]
        public static void BuildLinuxStandalone()
        {
            string exePath = Path.Combine(BuildsRootDir, "Chubiki_Linux", "Chubiki.x86_64");
            BuildForTarget(BuildTarget.StandaloneLinux64, exePath, revealAfterBuild: true);
        }

        [MenuItem("Tools/Chubiki Build/Build Windows x64 (Chubiki.exe)")]
        public static void BuildWindowsStandalone()
        {
            string exePath = Path.Combine(BuildsRootDir, "Chubiki_Windows", "Chubiki.exe");
            BuildForTarget(BuildTarget.StandaloneWindows64, exePath, revealAfterBuild: true);
        }

        [MenuItem("Tools/Chubiki Build/Open Builds Folder")]
        public static void OpenBuildsFolder()
        {
            Directory.CreateDirectory(BuildsRootDir);
            EditorUtility.RevealInFinder(BuildsRootDir);
        }

        /// <summary>Точка входа для CLI-сборки Linux x64 (поддерживает -buildOutput).</summary>
        public static void BuildLinuxHeadless()
        {
            string exePath = ResolveOutputPath(Path.Combine(BuildsRootDir, "Chubiki_Linux", "Chubiki.x86_64"));
            bool ok = BuildForTarget(BuildTarget.StandaloneLinux64, exePath, revealAfterBuild: false);
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        /// <summary>Точка входа для CLI-сборки Windows x64 (поддерживает -buildOutput).</summary>
        public static void BuildWindowsHeadless()
        {
            string exePath = ResolveOutputPath(Path.Combine(BuildsRootDir, "Chubiki_Windows", "Chubiki.exe"));
            bool ok = BuildForTarget(BuildTarget.StandaloneWindows64, exePath, revealAfterBuild: false);
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static bool BuildForTarget(BuildTarget target, string outputPath, bool revealAfterBuild)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[ChubikiBuild] Сначала выйди из Play Mode, потом запускай сборку.");
                return false;
            }

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                Debug.LogError(
                    $"[ChubikiBuild] Модуль сборки {target} не установлен. " +
                    "Открой Unity Hub → Installs → Add modules и установи нужный Standalone Build Support.");
                return false;
            }

            // Запуск билда сразу в нативном разрешении монитора (безрамочный полный экран 16:9 UI 1920x1080)
            PlayerSettings.productName = "Chubiki";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && !string.IsNullOrWhiteSpace(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                scenes = new[] { FallbackScenePath };
                Debug.LogWarning($"[ChubikiBuild] В Build Settings нет включённых сцен — используется {FallbackScenePath}.");
            }

            EditorSceneManager.SaveOpenScenes();
            string? outDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };

            Debug.Log($"[ChubikiBuild] Начинаю сборку {target} → {outputPath} ({scenes.Length} сцен(ы))...");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                double sizeMb = summary.totalSize / (1024d * 1024d);
                Debug.Log($"[ChubikiBuild] ГОТОВО! {target}: {sizeMb:F1} МБ за {summary.totalTime.TotalSeconds:F1} с → {outputPath}");
                if (revealAfterBuild && !Application.isBatchMode) EditorUtility.RevealInFinder(outputPath);
                return true;
            }

            Debug.LogError(
                $"[ChubikiBuild] Сборка {target} завершилась со статусом {summary.result} " +
                $"(ошибок: {summary.totalErrors}, предупреждений: {summary.totalWarnings}).");
            return false;
        }

        private static string ResolveOutputPath(string defaultPath)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("-buildOutput", StringComparison.OrdinalIgnoreCase))
                {
                    string candidate = args[i + 1];
                    if (!string.IsNullOrWhiteSpace(candidate)) return Path.GetFullPath(candidate);
                }
            }
            return defaultPath;
        }
    }
}
#endif

