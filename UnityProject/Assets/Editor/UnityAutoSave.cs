#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Chubiki.UnityEditorTools
{
    /// <summary>
    /// Automatic scene & asset saver for Unity Editor (every 5 minutes by default + before entering Play Mode).
    /// Runs automatically on Editor startup via [InitializeOnLoad]; no GameObject attachment required.
    /// </summary>
    [InitializeOnLoad]
    public static class UnityAutoSave
    {
        private const string EnabledPrefKey = "Chubiki_AutoSave_Enabled";
        private const string SaveOnPlayPrefKey = "Chubiki_AutoSave_OnPlay";
        private const string IntervalMinutesPrefKey = "Chubiki_AutoSave_IntervalMinutes";

        private const int DefaultIntervalMinutes = 5;

        private static double _nextSaveTime;

        private static bool IsEnabled
        {
            get => EditorPrefs.GetBool(EnabledPrefKey, true);
            set => EditorPrefs.SetBool(EnabledPrefKey, value);
        }

        private static bool SaveBeforePlay
        {
            get => EditorPrefs.GetBool(SaveOnPlayPrefKey, true);
            set => EditorPrefs.SetBool(SaveOnPlayPrefKey, value);
        }

        private static int IntervalMinutes
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(IntervalMinutesPrefKey, DefaultIntervalMinutes), 1, 60);
            set => EditorPrefs.SetInt(IntervalMinutesPrefKey, Mathf.Clamp(value, 1, 60));
        }

        static UnityAutoSave()
        {
            ScheduleNextSave();
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnEditorUpdate()
        {
            if (!IsEnabled || IsEditorBusy())
            {
                return;
            }

            if (EditorApplication.timeSinceStartup >= _nextSaveTime)
            {
                TrySaveDirtyScenes("таймеру");
                ScheduleNextSave();
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (IsEnabled && SaveBeforePlay && state == PlayModeStateChange.ExitingEditMode)
            {
                TrySaveDirtyScenes("перед запуском Play Mode");
                ScheduleNextSave();
            }
        }

        private static void TrySaveDirtyScenes(string reason)
        {
            if (!HasUnsavedNamedScene())
            {
                return;
            }

            bool saved = EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            if (saved)
            {
                Debug.Log($"[AutoSave] Сцена и ассеты автоматически сохранены ({reason}) в {DateTime.Now:HH:mm:ss}.");
            }
        }

        private static bool HasUnsavedNamedScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.isDirty && !string.IsNullOrEmpty(scene.path))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsEditorBusy() =>
            EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.isCompiling ||
            EditorApplication.isUpdating ||
            BuildPipeline.isBuildingPlayer;

        private static void ScheduleNextSave() =>
            _nextSaveTime = EditorApplication.timeSinceStartup + IntervalMinutes * 60.0;

        // --- Unity Top Menu: Tools -> Chubiki AutoSave ---

        [MenuItem("Tools/Chubiki AutoSave/Enabled", priority = 1)]
        private static void ToggleEnabled()
        {
            IsEnabled = !IsEnabled;
            ScheduleNextSave();
            Debug.Log($"[AutoSave] Автосохранение: {(IsEnabled ? $"ВКЛ (каждые {IntervalMinutes} мин.)" : "ВЫКЛ")}.");
        }

        [MenuItem("Tools/Chubiki AutoSave/Enabled", true)]
        private static bool ToggleEnabledValidate()
        {
            Menu.SetChecked("Tools/Chubiki AutoSave/Enabled", IsEnabled);
            return true;
        }

        [MenuItem("Tools/Chubiki AutoSave/Save Before Play Mode", priority = 2)]
        private static void ToggleSaveBeforePlay()
        {
            SaveBeforePlay = !SaveBeforePlay;
            Debug.Log($"[AutoSave] Сохранение перед Play Mode: {(SaveBeforePlay ? "ВКЛ" : "ВЫКЛ")}.");
        }

        [MenuItem("Tools/Chubiki AutoSave/Save Before Play Mode", true)]
        private static bool ToggleSaveBeforePlayValidate()
        {
            Menu.SetChecked("Tools/Chubiki AutoSave/Save Before Play Mode", SaveBeforePlay);
            return true;
        }

        [MenuItem("Tools/Chubiki AutoSave/Interval: 3 min", priority = 20)]
        private static void SetInterval3() => SetInterval(3);

        [MenuItem("Tools/Chubiki AutoSave/Interval: 3 min", true)]
        private static bool ValidateInterval3()
        {
            Menu.SetChecked("Tools/Chubiki AutoSave/Interval: 3 min", IntervalMinutes == 3);
            return true;
        }

        [MenuItem("Tools/Chubiki AutoSave/Interval: 5 min", priority = 21)]
        private static void SetInterval5() => SetInterval(5);

        [MenuItem("Tools/Chubiki AutoSave/Interval: 5 min", true)]
        private static bool ValidateInterval5()
        {
            Menu.SetChecked("Tools/Chubiki AutoSave/Interval: 5 min", IntervalMinutes == 5);
            return true;
        }

        [MenuItem("Tools/Chubiki AutoSave/Interval: 10 min", priority = 22)]
        private static void SetInterval10() => SetInterval(10);

        [MenuItem("Tools/Chubiki AutoSave/Interval: 10 min", true)]
        private static bool ValidateInterval10()
        {
            Menu.SetChecked("Tools/Chubiki AutoSave/Interval: 10 min", IntervalMinutes == 10);
            return true;
        }

        [MenuItem("Tools/Chubiki AutoSave/Save Now", priority = 40)]
        private static void SaveNow()
        {
            if (IsEditorBusy())
            {
                Debug.LogWarning("[AutoSave] Нельзя сохранить во время Play Mode или компиляции.");
                return;
            }

            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            ScheduleNextSave();
            Debug.Log($"[AutoSave] Ручное сохранение выполнено в {DateTime.Now:HH:mm:ss}.");
        }

        private static void SetInterval(int minutes)
        {
            IntervalMinutes = minutes;
            ScheduleNextSave();
            Debug.Log($"[AutoSave] Интервал автосохранения установлен: каждые {minutes} мин.");
        }
    }
}
#endif

