using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Encapsulates Easy and Hard difficulty parameters (R9).
    /// </summary>
    public class DifficultySettings
    {
        public DifficultyLevel Level { get; }
        public string DisplayName { get; }
        public int InitialMood { get; }
        public int PatienceLimit { get; }
        public bool AlwaysShowHints { get; }
        public int? TimeLimitSeconds { get; }
        public double NegativeMoodMultiplier { get; }

        private DifficultySettings(
            DifficultyLevel level,
            string displayName,
            int initialMood,
            int patienceLimit,
            bool alwaysShowHints,
            int? timeLimitSeconds,
            double negativeMoodMultiplier)
        {
            Level = level;
            DisplayName = displayName;
            InitialMood = initialMood;
            PatienceLimit = patienceLimit;
            AlwaysShowHints = alwaysShowHints;
            TimeLimitSeconds = timeLimitSeconds;
            NegativeMoodMultiplier = negativeMoodMultiplier;
        }

        public static DifficultySettings Easy => new(
            level: DifficultyLevel.Easy,
            displayName: "Лёгкий (Easy)",
            initialMood: 60,
            patienceLimit: 5,
            alwaysShowHints: true,
            timeLimitSeconds: null,
            negativeMoodMultiplier: 1.0);

        public static DifficultySettings Hard => new(
            level: DifficultyLevel.Hard,
            displayName: "Сложный (Hard)",
            initialMood: 40,
            patienceLimit: 3,
            alwaysShowHints: false,
            timeLimitSeconds: 180,
            negativeMoodMultiplier: 1.5);

        public static DifficultySettings FromLevel(DifficultyLevel level) =>
            level switch
            {
                DifficultyLevel.Hard => Hard,
                _ => Easy
            };
    }
}

