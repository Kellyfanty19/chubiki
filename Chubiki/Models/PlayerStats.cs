#nullable enable
using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Агрегированная статистика партий конкретного игрока из SQLite (GameSessions / GameRecords).
    /// </summary>
    [Serializable]
    public class PlayerStats
    {
        public int PlayerId { get; set; }
        public string Nickname { get; set; } = "Игрок";
        public int TotalSessions { get; set; }
        public int Wins { get; set; }
        public int Losses { get; set; }
        public int Quits { get; set; }
        public int BestFoundCount { get; set; }
        public int BestMood { get; set; }
        public double? BestWinTimeSeconds { get; set; }
        public DateTime? LastPlayedAt { get; set; }
    }
}

