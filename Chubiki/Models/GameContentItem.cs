#nullable enable
using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Элемент игрового контента из таблицы SQLite GameContent (Часть C: персонажи по RoleType и подсказки).
    /// </summary>
    [Serializable]
    public class GameContentItem
    {
        public int Id { get; set; }
        public string Category { get; set; } = "Tip";
        public string RoleType { get; set; } = "Tip";
        public string Name { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public int BaseMoodBonus { get; set; } = 10;
        public string DialogueFile { get; set; } = string.Empty;
        public string ChallengeId { get; set; } = string.Empty;
        public int TraitValue { get; set; }
        public string BodyText { get; set; } = string.Empty;
    }
}

