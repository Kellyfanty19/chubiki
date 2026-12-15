using System;
using System.Collections.Generic;

namespace Chubiki.Models
{
    /// <summary>
    /// Container for a JSON dialogue scene file.
    /// </summary>
    [Serializable]
    public class DialogueScene
    {
        public string SceneId { get; set; } = string.Empty;
        public string StartNodeId { get; set; } = string.Empty;
        public List<DialogueNode> Nodes { get; set; } = new();
    }
}

