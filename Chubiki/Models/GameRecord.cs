using System;
using System.Globalization;
using Chubiki.Exceptions;

namespace Chubiki.Models
{
    /// <summary>
    /// Completed game playthrough record saved to records.txt (R5, R8).
    /// Format: Name;TimeSec;Mood;Difficulty;Date
    /// </summary>
    [Serializable]
    public class GameRecord
    {
        private string _playerName = "Игрок";
        private double _timeSeconds;
        private int _finalMood;

        public string PlayerName
        {
            get => _playerName;
            set => _playerName = string.IsNullOrWhiteSpace(value) ? "Игрок" : value.Replace(";", ",").Trim();
        }

        public double TimeSeconds
        {
            get => _timeSeconds;
            set => _timeSeconds = value < 0 ? 0 : value;
        }

        public int FinalMood
        {
            get => _finalMood;
            set => _finalMood = Math.Clamp(value, 0, 100);
        }

        public int? UserId { get; set; }
        public DifficultyLevel Difficulty { get; set; }
        public DateTime Date { get; set; }

        public GameRecord(
            string playerName,
            double timeSeconds,
            int finalMood,
            DifficultyLevel difficulty,
            DateTime date,
            int? userId = null)
        {
            PlayerName = playerName;
            TimeSeconds = timeSeconds;
            FinalMood = finalMood;
            Difficulty = difficulty;
            Date = date;
            UserId = userId;
        }

        public string ToFileLine() =>
            string.Join(";",
                PlayerName,
                TimeSeconds.ToString("F1", CultureInfo.InvariantCulture),
                FinalMood.ToString(CultureInfo.InvariantCulture),
                Difficulty.ToString(),
                Date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));

        public static GameRecord Parse(string line)
        {
            string[] parts = line.Split(';');
            if (parts.Length < 5)
            {
                throw new ChubikiGameException($"Некорректный формат строки рекорда: «{line}».");
            }

            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double timeSec) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mood) ||
                !Enum.TryParse(parts[3], ignoreCase: true, out DifficultyLevel difficulty) ||
                !DateTime.TryParseExact(parts[4], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
            {
                throw new ChubikiGameException($"Ошибка разбора значений в строке рекорда: «{line}».");
            }

            return new GameRecord(parts[0], timeSec, mood, difficulty, date);
        }
    }
}

