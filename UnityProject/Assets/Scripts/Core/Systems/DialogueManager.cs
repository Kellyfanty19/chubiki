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
    /// Loads JSON dialogue scenes from Data/Dialogues/ (or Unity StreamingAssets/Dialogues/)
    /// and manages node transitions (R4, R7).
    /// </summary>
    public class DialogueManager
    {
        private readonly string _dialoguesDirectory;
#if !UNITY_5_3_OR_NEWER
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };
#endif

        private DialogueScene? _currentScene;
        private Dictionary<string, DialogueNode> _nodeMap = new();

        public DialogueNode? CurrentNode { get; private set; }
        public string? CurrentSceneId => _currentScene?.SceneId;

        public DialogueManager(string dialoguesDirectory) =>
            _dialoguesDirectory = dialoguesDirectory;

        public DialogueNode LoadScene(string fileName)
        {
            string fullPath = Path.Combine(_dialoguesDirectory, fileName);

            if (!File.Exists(fullPath))
            {
                throw new ChubikiGameException($"Файл диалога не найден: {fileName}", fullPath);
            }

            try
            {
                string json = File.ReadAllText(fullPath);
                DialogueScene? scene = DeserializeScene(json);

                if (scene is null || scene.Nodes.Count == 0)
                {
                    throw new ChubikiGameException($"Сцена диалога пуста или повреждена: {fileName}", fullPath);
                }

                _currentScene = scene;
                _nodeMap = scene.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);

                if (!_nodeMap.TryGetValue(scene.StartNodeId, out DialogueNode? startNode))
                {
                    throw new ChubikiGameException(
                        $"Стартовый узел «{scene.StartNodeId}» не найден в файле {fileName}.",
                        fullPath);
                }

                CurrentNode = startNode;
                return startNode;
            }
            catch (ChubikiGameException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new ChubikiGameException($"Ошибка чтения файла диалога {fileName}.", fullPath, ex);
            }
            catch (Exception ex)
            {
                throw new ChubikiGameException($"Ошибка формата JSON в файле диалога {fileName}.", fullPath, ex);
            }
        }

        public DialogueNode? AdvanceToNode(string? nextNodeId)
        {
            if (string.IsNullOrWhiteSpace(nextNodeId))
            {
                CurrentNode = null;
                return null;
            }

            if (!_nodeMap.TryGetValue(nextNodeId, out DialogueNode? nextNode))
            {
                throw new ChubikiGameException(
                    $"Узел диалога «{nextNodeId}» не найден в сцене «{CurrentSceneId}».");
            }

            CurrentNode = nextNode;
            return nextNode;
        }

        public (DialogueNode? NextNode, DialogueChoice SelectedChoice) SelectChoice(int choiceIndex)
        {
            if (CurrentNode is null)
            {
                throw new ChubikiGameException("Нельзя выбрать реплику: активный узел диалога отсутствует.");
            }

            if (choiceIndex < 0 || choiceIndex >= CurrentNode.Choices.Count)
            {
                throw new ChubikiGameException(
                    $"Некорректный индекс выбора ({choiceIndex}) в узле «{CurrentNode.Id}».");
            }

            DialogueChoice choice = CurrentNode.Choices[choiceIndex];
            DialogueNode? nextNode = AdvanceToNode(choice.NextNodeId);
            return (nextNode, choice);
        }

        private DialogueScene? DeserializeScene(string json) =>
#if UNITY_5_3_OR_NEWER
            JsonConvert.DeserializeObject<DialogueScene>(json);
#else
            JsonSerializer.Deserialize<DialogueScene>(json, _jsonOptions);
#endif
    }
}

