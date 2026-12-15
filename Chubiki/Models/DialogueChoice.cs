using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Selectable choice inside a dialogue node. Marked [Serializable] for Unity Inspector & JSON support.
    /// </summary>
    [Serializable]
    public class DialogueChoice
    {
        public string Text { get; set; } = string.Empty;
        public string? NextNodeId { get; set; }
        public int MoodDelta { get; set; }
        public string? TriggerChallengeId { get; set; }
    }
}

