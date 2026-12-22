#nullable enable
using System;
using System.Collections.Generic;

namespace Chubiki.Models
{
    /// <summary>
    /// Single dialogue beat in a visual novel scene (R4, R5).
    /// </summary>
    [Serializable]
    public class DialogueNode
    {
        public string Id { get; set; } = string.Empty;
        public string Speaker { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string? Hint { get; set; }
        public int MoodDelta { get; set; }
        public string? NextNodeId { get; set; }
        public string? TriggerChallengeId { get; set; }
        public List<DialogueChoice> Choices { get; set; } = new();

        public bool HasChoices => Choices.Count > 0;
    }
}

