#nullable enable
using System;
using System.Collections.Generic;

namespace Chubiki.Models
{
    /// <summary>
    /// Снимок незаконченной игровой сессии для сохранения и продолжения аккаунта в SQLite.
    /// </summary>
    [Serializable]
    public class GameSaveData
    {
        public int PlayerId { get; set; }
        public string Nickname { get; set; } = "Игрок";
        public DifficultyLevel Difficulty { get; set; }
        public double ElapsedSeconds { get; set; }
        public int PlayerMood { get; set; }
        public bool ButterflyPickedUp { get; set; }
        public bool ButterflyDelivered { get; set; }
        public string WorldPositions { get; set; } = string.Empty;
        public Dictionary<string, (int Mood, bool IsFound, bool IsOffended)> Chubiks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public DateTime SavedAt { get; set; } = DateTime.Now;
    }
}

