#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chubiki.Exceptions;
using Chubiki.Models;
#if UNITY_5_3_OR_NEWER
using Newtonsoft.Json;
#else
using System.Text.Json;
#endif

namespace Chubiki.Systems
{
    /// <summary>
    /// Загружает и кеширует JSON-сцены диалогов из Data/Dialogues/ (или Unity StreamingAssets/Dialogues/).
    /// Кеш предотвращает повторное чтение с диска и парсинг JSON (убирает микрофризы при открытии диалогов).
    /// </summary>
    public class DialogueManager
    {
        private readonly string _dialoguesDirectory;
        private readonly Dictionary<string, (DialogueScene Scene, Dictionary<string, DialogueNode> NodeMap)> _sceneCache =
            new(StringComparer.OrdinalIgnoreCase);

#if !UNITY_5_3_OR_NEWER
        private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };
#endif

        private DialogueScene? _currentScene;
        private Dictionary<string, DialogueNode> _nodeMap = new();

        public DialogueNode? CurrentNode { get; private set; }
        public string? CurrentSceneId => _currentScene?.SceneId;

        public DialogueManager(string dialoguesDirectory) => _dialoguesDirectory = dialoguesDirectory;

        /// <summary>Открывает сцену диалога по имени файла (при повторном вызове берёт из кеша).</summary>
        public DialogueNode LoadScene(string fileName)
        {
            if (_sceneCache.TryGetValue(fileName, out var cached))
            {
                _currentScene = cached.Scene;
                _nodeMap = cached.NodeMap;
                return CurrentNode = cached.NodeMap[cached.Scene.StartNodeId];
            }

            string fullPath = Path.Combine(_dialoguesDirectory, fileName);
            if (!File.Exists(fullPath))
                throw new ChubikiGameException($"Файл диалога не найден: {fileName}", fullPath);

            try
            {
                DialogueScene? scene = DeserializeScene(File.ReadAllText(fullPath));
                if (scene is null || scene.Nodes.Count == 0)
                    throw new ChubikiGameException($"Сцена диалога пуста или повреждена: {fileName}", fullPath);

                var nodeMap = scene.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
                if (!nodeMap.TryGetValue(scene.StartNodeId, out DialogueNode? startNode))
                    throw new ChubikiGameException($"Стартовый узел «{scene.StartNodeId}» не найден в {fileName}.", fullPath);

                _sceneCache[fileName] = (scene, nodeMap);
                _currentScene = scene;
                _nodeMap = nodeMap;
                return CurrentNode = startNode;
            }
            catch (ChubikiGameException) { throw; }
            catch (IOException ex) { throw new ChubikiGameException($"Ошибка чтения файла диалога {fileName}.", fullPath, ex); }
            catch (Exception ex) { throw new ChubikiGameException($"Ошибка формата JSON в файле диалога {fileName}.", fullPath, ex); }
        }

        /// <summary>Переходит к следующему узлу по его ID (или завершает диалог, если ID пустой).</summary>
        public DialogueNode? AdvanceToNode(string? nextNodeId)
        {
            if (string.IsNullOrWhiteSpace(nextNodeId)) return CurrentNode = null;
            if (!_nodeMap.TryGetValue(nextNodeId, out DialogueNode? nextNode))
                throw new ChubikiGameException($"Узел диалога «{nextNodeId}» не найден в сцене «{CurrentSceneId}».");
            return CurrentNode = nextNode;
        }

        /// <summary>Применяет выбор игрока в текущем узле и возвращает следующий узел + выбранный вариант.</summary>
        public (DialogueNode? NextNode, DialogueChoice SelectedChoice) SelectChoice(int choiceIndex)
        {
            if (CurrentNode is null)
                throw new ChubikiGameException("Нельзя выбрать реплику: активный узел диалога отсутствует.");
            if (choiceIndex < 0 || choiceIndex >= CurrentNode.Choices.Count)
                throw new ChubikiGameException($"Некорректный индекс выбора ({choiceIndex}) в узле «{CurrentNode.Id}».");

            DialogueChoice choice = CurrentNode.Choices[choiceIndex];
            return (AdvanceToNode(choice.NextNodeId), choice);
        }

        private DialogueScene? DeserializeScene(string json) =>
#if UNITY_5_3_OR_NEWER
            JsonConvert.DeserializeObject<DialogueScene>(json);
#else
            JsonSerializer.Deserialize<DialogueScene>(json, _jsonOptions);
#endif
    }
}
