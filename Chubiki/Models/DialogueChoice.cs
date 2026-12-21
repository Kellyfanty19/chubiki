#nullable enable
using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Selectable choice inside a dialogue node. Marked [Serializable] for Unity Inspector & JSON support.
    /// Supports psychological difficulty branching (Easy grace vs Hard backfire persuasion).
    /// </summary>
    [Serializable]
    public class DialogueChoice
    {
        public string Text { get; set; } = string.Empty;
        public string? NextNodeId { get; set; }
        public int MoodDelta { get; set; }
        public string? TriggerChallengeId { get; set; }

        public bool IsNegative { get; set; }
        public bool CanBeForgivenOnEasy { get; set; } = true;
        public string? GracefulNextNodeId { get; set; }
        public string? PersuadeNextNodeId { get; set; }
        public int PersuadeMoodDelta { get; set; } = -12;
    }
}
