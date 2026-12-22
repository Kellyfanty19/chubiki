#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Chubiki.Exceptions;

namespace Chubiki.Models
{
    /// <summary>
    /// Запись одного прохождения для таблицы рекордов (SQLite и резервный records.txt).
    /// Новый формат (7 колонок): Имя;ВремяСек;Настроение;Сложность;Дата;Собрано;Концовка.
    /// Обратно совместим со старым форматом из 5 колонок.
    /// </summary>
    [Serializable]
    public class GameRecord
    {
        private string _playerName = "Игрок";
        private double _timeSeconds;
        private int _finalMood;
        private int _foundCount = 4;
        private string _endingTitle = "Все Чубики собраны";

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

        public int FoundCount
        {
            get => _foundCount;
            set => _foundCount = Math.Clamp(value, 0, 4);
        }

        public string EndingTitle
        {
            get => _endingTitle;
            set => _endingTitle = string.IsNullOrWhiteSpace(value)
                ? GetDefaultEndingTitle(_foundCount)
                : value.Replace(";", ",").Trim();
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
            int? userId = null,
            int foundCount = 4,
            string? endingTitle = null)
        {
            PlayerName = playerName;
            TimeSeconds = timeSeconds;
            FinalMood = finalMood;
            Difficulty = difficulty;
            Date = date;
            UserId = userId;
            FoundCount = foundCount;
            EndingTitle = endingTitle ?? GetDefaultEndingTitle(FoundCount);
        }

        /// <summary>Возвращает название концовки по количеству собранных Чубиков.</summary>
        public static string GetDefaultEndingTitle(int foundCount) => foundCount switch
        {
            >= 4 => "Все Чубики собраны",
            3 => "Неполный состав",
            2 => "Значительная потеря",
            1 => "Любимчик!",
            _ => "Проигрыш"
        };

        /// <summary>Сериализует запись в одну строку для records.txt (разделитель ';').</summary>
        public string ToFileLine() => string.Join(";",
            PlayerName,
            TimeSeconds.ToString("F1", CultureInfo.InvariantCulture),
            FinalMood.ToString(CultureInfo.InvariantCulture),
            Difficulty.ToString(),
            Date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            FoundCount.ToString(CultureInfo.InvariantCulture),
            EndingTitle);

        /// <summary>Разбирает строку из records.txt (поддерживает старые 5- и новые 7-колоночные записи).</summary>
        public static GameRecord Parse(string line)
        {
            string[] parts = line.Split(';');
            if (parts.Length < 5)
                throw new ChubikiGameException($"Некорректный формат строки рекорда: «{line}».");

            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double timeSec) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mood) ||
                !Enum.TryParse(parts[3], true, out DifficultyLevel difficulty) ||
                !DateTime.TryParseExact(parts[4], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
            {
                throw new ChubikiGameException($"Ошибка разбора значений в строке рекорда: «{line}».");
            }

            int found = parts.Length >= 6 && int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pf)
                ? Math.Clamp(pf, 0, 4)
                : 4;
            string? title = parts.Length >= 7 && !string.IsNullOrWhiteSpace(parts[6]) ? parts[6].Trim() : null;

            return new GameRecord(parts[0], timeSec, mood, difficulty, date, null, found, title);
        }
    }
}
