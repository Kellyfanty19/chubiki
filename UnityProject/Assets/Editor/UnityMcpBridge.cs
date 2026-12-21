#if UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Chubiki.UnityEditorTools
{
    /// <summary>
    /// Local HTTP bridge running inside Unity 6.7 Editor (127.0.0.1:27182) for the Chubiki Antigravity MCP server.
    /// All Unity API calls are marshalled safely onto Unity's main thread via EditorApplication.update.
    /// </summary>
    [InitializeOnLoad]
    public static class UnityMcpBridge
    {
        public const int Port = 27182;
        private const string Prefix = "http://127.0.0.1:27182/";
        private const int MaxStoredLogs = 100;

        private static HttpListener? _listener;
        private static Thread? _listenerThread;
        private static volatile bool _running;

        private static readonly ConcurrentQueue<Action> MainThreadQueue = new();
        private static readonly ConcurrentQueue<object> RecentLogs = new();

        static UnityMcpBridge()
        {
            Application.logMessageReceived -= CaptureLog;
            Application.logMessageReceived += CaptureLog;

            EditorApplication.update -= DrainMainThreadQueue;
            EditorApplication.update += DrainMainThreadQueue;

            AssemblyReloadEvents.beforeAssemblyReload -= StopServer;
            AssemblyReloadEvents.beforeAssemblyReload += StopServer;

            EditorApplication.quitting -= StopServer;
            EditorApplication.quitting += StopServer;

            StartServer();
        }

        public static void StartServer()
        {
            if (_running)
            {
                return;
            }

            Exception? lastError = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    _listener = new HttpListener();
                    _listener.Prefixes.Add(Prefix);
                    _listener.Start();
                    _running = true;

                    _listenerThread = new Thread(ListenLoop)
                    {
                        IsBackground = true,
                        Name = "ChubikiUnityMcpBridge"
                    };
                    _listenerThread.Start();

                    Debug.Log($"[UnityMCP] Bridge запущен на {Prefix}");
                    return;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    _running = false;
                    try
                    {
                        _listener?.Abort();
                        _listener?.Close();
                    }
                    catch (Exception)
                    {
                        // Ignore cleanup error during retry.
                    }

                    _listener = null;
                    if (attempt < 2)
                    {
                        Thread.Sleep(150);
                    }
                }
            }

            if (lastError is not null)
            {
                Debug.LogWarning($"[UnityMCP] Не удалось запустить bridge на {Prefix}: {lastError.Message}");
            }
        }

        public static void StopServer()
        {
            _running = false;
            try
            {
                _listener?.Stop();
                _listener?.Abort();
                _listener?.Close();
            }
            catch (Exception)
            {
                // Ignore shutdown exceptions during domain reload.
            }

            try
            {
                _listenerThread?.Join(300);
            }
            catch (Exception)
            {
                // Ignore join errors during domain reload.
            }

            _listener = null;
            _listenerThread = null;
        }

        private static void CaptureLog(string condition, string stackTrace, LogType type)
        {
            RecentLogs.Enqueue(new
            {
                time = DateTime.Now.ToString("HH:mm:ss"),
                type = type.ToString(),
                message = condition,
                stackTrace = type == LogType.Error || type == LogType.Exception ? stackTrace : string.Empty
            });

            while (RecentLogs.Count > MaxStoredLogs)
            {
                RecentLogs.TryDequeue(out _);
            }
        }

        private static void DrainMainThreadQueue()
        {
            while (MainThreadQueue.TryDequeue(out Action? action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[UnityMCP] Ошибка на главном потоке: {ex}");
                }
            }
        }

        private static void ListenLoop()
        {
            while (_running && _listener is not null && _listener.IsListening)
            {
                try
                {
                    HttpListenerContext context = _listener.GetContext();
                    ThreadPool.QueueUserWorkItem(_ => HandleRequest(context));
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (!_running) break;
                }
            }
        }

        private static void HandleRequest(HttpListenerContext context)
        {
            try
            {
                string body;
                using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                }

                JObject req = string.IsNullOrWhiteSpace(body) ? new JObject() : JObject.Parse(body);
                string command = req.Value<string>("command") ?? "ping";
                JObject args = req["args"] as JObject ?? new JObject();

                object result = RunOnMainThread(() => ExecuteCommand(command, args));
                WriteJson(context.Response, 200, new { ok = true, result });
            }
            catch (Exception ex)
            {
                WriteJson(context.Response, 500, new { ok = false, error = ex.Message });
            }
        }

        private static object RunOnMainThread(Func<object> func)
        {
            using var done = new ManualResetEventSlim(false);
            object? result = null;
            Exception? captured = null;

            MainThreadQueue.Enqueue(() =>
            {
                try
                {
                    result = func();
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    done.Set();
                }
            });

            if (!done.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException("Unity Editor не ответил на главном потоке за 10 секунд.");
            }

            if (captured is not null)
            {
                throw captured;
            }

            return result ?? new { };
        }

        private static object ExecuteCommand(string command, JObject args) =>
            command switch
            {
                "ping" or "get_editor_state" => GetEditorState(),
                "list_scene_objects" => ListSceneObjects(),
                "get_object_info" => GetObjectInfo(args.Value<string>("name") ?? string.Empty),
                "create_gameobject" => CreateGameObject(args),
                "add_component" => AddComponentToObject(
                    args.Value<string>("objectName") ?? string.Empty,
                    args.Value<string>("componentType") ?? string.Empty),
                "set_active" => SetObjectActive(
                    args.Value<string>("name") ?? string.Empty,
                    args.Value<bool?>("active") ?? true),
                "save_scene" => SaveScene(),
                "refresh_assets" => RefreshAssets(),
                "toggle_play_mode" => TogglePlayMode(args.Value<bool?>("play")),
                "get_console_logs" => GetConsoleLogs(args.Value<int?>("limit") ?? 30),
                "run_menu_item" => new { executed = EditorApplication.ExecuteMenuItem(args.Value<string>("path") ?? string.Empty) },
                "capture_screenshot" => CaptureScreenshot(args),
                _ => throw new InvalidOperationException($"Неизвестная команда UnityMCP: '{command}'.")
            };

        private static object GetEditorState()
        {
            Scene active = SceneManager.GetActiveScene();
            return new
            {
                unityVersion = Application.unityVersion,
                productName = Application.productName,
                sceneName = active.name,
                scenePath = active.path,
                sceneDirty = active.isDirty,
                isPlaying = EditorApplication.isPlaying,
                isCompiling = EditorApplication.isCompiling,
                rootObjectCount = active.rootCount
            };
        }

        private static object ListSceneObjects()
        {
            Scene active = SceneManager.GetActiveScene();
            var list = new List<object>();

            foreach (GameObject root in active.GetRootGameObjects())
            {
                CollectHierarchy(root.transform, string.Empty, list);
            }

            return new { scene = active.name, count = list.Count, objects = list };
        }

        private static void CollectHierarchy(Transform tr, string parentPath, List<object> output)
        {
            string path = string.IsNullOrEmpty(parentPath) ? tr.name : $"{parentPath}/{tr.name}";
            string[] components = tr.GetComponents<Component>()
                .Select(c => c is null ? "MissingScript" : c.GetType().Name)
                .ToArray();

            output.Add(new
            {
                name = tr.name,
                path,
                active = tr.gameObject.activeSelf,
                tag = tr.gameObject.tag,
                components
            });

            for (int i = 0; i < tr.childCount; i++)
            {
                CollectHierarchy(tr.GetChild(i), path, output);
            }
        }

        private static GameObject? FindSceneObject(string nameOrPath)
        {
            if (string.IsNullOrWhiteSpace(nameOrPath))
            {
                return null;
            }

            Scene active = SceneManager.GetActiveScene();
            foreach (GameObject root in active.GetRootGameObjects())
            {
                if (root.name == nameOrPath)
                {
                    return root;
                }

                Transform? byPath = FindRecursive(root.transform, root.name, nameOrPath);
                if (byPath is not null)
                {
                    return byPath.gameObject;
                }
            }

            return null;
        }

        private static Transform? FindRecursive(Transform current, string currentPath, string target)
        {
            if (currentPath == target || current.name == target)
            {
                return current;
            }

            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                Transform? found = FindRecursive(child, $"{currentPath}/{child.name}", target);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        private static object GetObjectInfo(string nameOrPath)
        {
            GameObject? go = FindSceneObject(nameOrPath);
            if (go is null)
            {
                throw new InvalidOperationException($"Объект '{nameOrPath}' не найден в активной сцене.");
            }

            Vector3 pos = go.transform.position;
            Vector3 scale = go.transform.localScale;
            return new
            {
                name = go.name,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                tag = go.tag,
                layer = LayerMask.LayerToName(go.layer),
                position = new { pos.x, pos.y, pos.z },
                localScale = new { scale.x, scale.y, scale.z },
                childCount = go.transform.childCount,
                components = go.GetComponents<Component>()
                    .Select(c => c is null ? "MissingScript" : c.GetType().FullName)
                    .ToArray()
            };
        }

        private static object CreateGameObject(JObject args)
        {
            string name = args.Value<string>("name") ?? "NewGameObject";
            string? parentName = args.Value<string>("parent");
            string? tag = args.Value<string>("tag");
            float x = args.Value<float?>("x") ?? 0f;
            float y = args.Value<float?>("y") ?? 0f;
            float z = args.Value<float?>("z") ?? 0f;

            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, $"MCP Create {name}");

            if (!string.IsNullOrWhiteSpace(parentName))
            {
                GameObject? parent = FindSceneObject(parentName);
                if (parent is not null)
                {
                    go.transform.SetParent(parent.transform, worldPositionStays: false);
                }
            }

            go.transform.localPosition = new Vector3(x, y, z);

            if (!string.IsNullOrWhiteSpace(tag))
            {
                go.tag = tag;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return new { created = go.name, parent = go.transform.parent?.name };
        }

        private static object AddComponentToObject(string objectName, string componentTypeName)
        {
            GameObject? go = FindSceneObject(objectName);
            if (go is null)
            {
                throw new InvalidOperationException($"Объект '{objectName}' не найден.");
            }

            Type? type = ResolveComponentType(componentTypeName);
            if (type is null)
            {
                throw new InvalidOperationException($"Тип компонента '{componentTypeName}' не найден.");
            }

            Component added = Undo.AddComponent(go, type);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return new { objectName = go.name, addedComponent = added.GetType().FullName };
        }

        private static Type? ResolveComponentType(string typeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type? exact = asm.GetType(typeName, throwOnError: false, ignoreCase: true);
                if (exact is not null && typeof(Component).IsAssignableFrom(exact))
                {
                    return exact;
                }

                Type? byShortName = asm.GetTypes().FirstOrDefault(t =>
                    typeof(Component).IsAssignableFrom(t) &&
                    t.Name.Equals(typeName, StringComparison.OrdinalIgnoreCase));
                if (byShortName is not null)
                {
                    return byShortName;
                }
            }

            return null;
        }

        private static object SetObjectActive(string nameOrPath, bool active)
        {
            GameObject? go = FindSceneObject(nameOrPath);
            if (go is null)
            {
                throw new InvalidOperationException($"Объект '{nameOrPath}' не найден.");
            }

            if (!EditorApplication.isPlaying)
            {
                Undo.RecordObject(go, $"MCP SetActive {nameOrPath}");
            }

            go.SetActive(active);

            if (!EditorApplication.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            }

            return new { name = go.name, active = go.activeSelf };
        }

        private static object SaveScene()
        {
            bool saved = EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            return new { saved, scene = SceneManager.GetActiveScene().path };
        }

        private static object RefreshAssets()
        {
            AssetDatabase.Refresh();
            return new { refreshed = true };
        }

        private static object TogglePlayMode(bool? play)
        {
            bool target = play ?? !EditorApplication.isPlaying;
            EditorApplication.isPlaying = target;
            return new { isPlaying = target };
        }

        private static object GetConsoleLogs(int limit)
        {
            object[] items = RecentLogs.ToArray();
            int skip = Math.Max(0, items.Length - Math.Clamp(limit, 1, MaxStoredLogs));
            return new { count = items.Length - skip, logs = items.Skip(skip).ToArray() };
        }

        private static object CaptureScreenshot(JObject args)
        {
            string defaultPath = Path.Combine(Application.temporaryCachePath, "chubiki_shot.png");
            string path = args.Value<string>("path") ?? defaultPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                path = defaultPath;
            }

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string mode = (args.Value<string>("mode") ?? "camera").Trim().ToLowerInvariant();
            if (mode == "game")
            {
                int superSize = Math.Clamp(args.Value<int?>("superSize") ?? 1, 1, 2);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                ScreenCapture.CaptureScreenshot(path, superSize);

                try
                {
                    Type? gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                    if (gameViewType != null)
                    {
                        UnityEngine.Object[] views = Resources.FindObjectsOfTypeAll(gameViewType);
                        for (int i = 0; i < views.Length; i++)
                        {
                            if (views[i] is EditorWindow win && win != null)
                            {
                                win.Repaint();
                            }
                        }
                    }

                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                    EditorApplication.QueuePlayerLoopUpdate();
                }
                catch (Exception)
                {
                    // Repaint hints are best-effort.
                }

                return new
                {
                    requested = true,
                    mode = "game",
                    path,
                    isPlaying = EditorApplication.isPlaying
                };
            }

            int width = Math.Clamp(args.Value<int?>("width") ?? 1280, 128, 4096);
            int height = Math.Clamp(args.Value<int?>("height") ?? 720, 128, 4096);
            float? cameraX = args.Value<float?>("cameraX");
            float? cameraY = args.Value<float?>("cameraY");
            float? orthoSize = args.Value<float?>("orthoSize");

            Camera? cam = Camera.main;
            if (cam == null)
            {
                cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            }

            if (cam == null)
            {
                throw new InvalidOperationException("В активной сцене не найдена камера для capture_screenshot.");
            }

            Vector3 prevPos = cam.transform.position;
            float prevOrtho = cam.orthographicSize;
            RenderTexture? prevTarget = cam.targetTexture;
            RenderTexture? prevActive = RenderTexture.active;

            RenderTexture? rt = null;
            Texture2D? tex = null;
            byte[] pngBytes;

            try
            {
                if (cameraX.HasValue || cameraY.HasValue)
                {
                    cam.transform.position = new Vector3(
                        cameraX ?? prevPos.x,
                        cameraY ?? prevPos.y,
                        prevPos.z);
                }

                if (orthoSize.HasValue && cam.orthographic)
                {
                    cam.orthographicSize = Math.Max(0.5f, orthoSize.Value);
                }

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                tex = new Texture2D(width, height, TextureFormat.RGB24, false);

                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                pngBytes = tex.EncodeToPNG();
                File.WriteAllBytes(path, pngBytes);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                cam.transform.position = prevPos;
                cam.orthographicSize = prevOrtho;

                if (tex != null)
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                if (rt != null)
                {
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
            }

            return new
            {
                ok = true,
                mode = "camera",
                path,
                width,
                height,
                bytes = pngBytes.Length
            };
        }

        private static void WriteJson(HttpListenerResponse response, int statusCode, object payload)
        {
            try
            {
                string json = JsonConvert.SerializeObject(payload);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                response.StatusCode = statusCode;
                response.ContentType = "application/json; charset=utf-8";
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            finally
            {
                response.OutputStream.Close();
            }
        }

        // --- Unity Top Menu: Tools -> Chubiki MCP Bridge ---

        [MenuItem("Tools/Chubiki MCP Bridge/Status")]
        private static void MenuStatus() =>
            Debug.Log($"[UnityMCP] Статус: {(_running ? $"РАБОТАЕТ ({Prefix})" : "ОСТАНОВЛЕН")}");

        [MenuItem("Tools/Chubiki MCP Bridge/Restart Bridge")]
        private static void MenuRestart()
        {
            StopServer();
            StartServer();
        }

        [MenuItem("Tools/Chubiki MCP Bridge/Stop Bridge")]
        private static void MenuStop()
        {
            StopServer();
            Debug.Log("[UnityMCP] Bridge остановлен.");
        }
    }
}
#endif

