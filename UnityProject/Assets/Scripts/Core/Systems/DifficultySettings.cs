using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Encapsulates Easy, Medium, and Hard difficulty parameters (R9) including psychological persuasion odds.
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
        public double NegativeChoiceGraceChance { get; }
        public double PositiveChoiceBackfireChance { get; }
        public double PositiveChoiceOffendChance { get; }

        private DifficultySettings(
            DifficultyLevel level,
            string displayName,
            int initialMood,
            int patienceLimit,
            bool alwaysShowHints,
            int? timeLimitSeconds,
            double negativeMoodMultiplier,
            double negativeChoiceGraceChance,
            double positiveChoiceBackfireChance,
            double positiveChoiceOffendChance)
        {
            Level = level;
            DisplayName = displayName;
            InitialMood = initialMood;
            PatienceLimit = patienceLimit;
            AlwaysShowHints = alwaysShowHints;
            TimeLimitSeconds = timeLimitSeconds;
            NegativeMoodMultiplier = negativeMoodMultiplier;
            NegativeChoiceGraceChance = negativeChoiceGraceChance;
            PositiveChoiceBackfireChance = positiveChoiceBackfireChance;
            PositiveChoiceOffendChance = positiveChoiceOffendChance;
        }

        public static DifficultySettings Easy => new(
            level: DifficultyLevel.Easy,
            displayName: "Лёгкий (Easy)",
            initialMood: 65,
            patienceLimit: 5,
            alwaysShowHints: true,
            timeLimitSeconds: null,
            negativeMoodMultiplier: 1.0,
            negativeChoiceGraceChance: 0.5,
            positiveChoiceBackfireChance: 0.0,
            positiveChoiceOffendChance: 0.0);

        public static DifficultySettings Medium => new(
            level: DifficultyLevel.Medium,
            displayName: "Средний (Medium)",
            initialMood: 55,
            patienceLimit: 4,
            alwaysShowHints: true,
            timeLimitSeconds: null,
            negativeMoodMultiplier: 1.4,
            negativeChoiceGraceChance: 0.0,
            positiveChoiceBackfireChance: 0.0,
            positiveChoiceOffendChance: 0.0);

        public static DifficultySettings Hard => new(
            level: DifficultyLevel.Hard,
            displayName: "Сложный (Hard)",
            initialMood: 45,
            patienceLimit: 3,
            alwaysShowHints: false,
            timeLimitSeconds: null,
            negativeMoodMultiplier: 1.8,
            negativeChoiceGraceChance: 0.0,
            positiveChoiceBackfireChance: 0.35,
            positiveChoiceOffendChance: 0.30);

        public static DifficultySettings FromLevel(DifficultyLevel level) =>
            level switch
            {
                DifficultyLevel.Medium => Medium,
                DifficultyLevel.Hard => Hard,
                _ => Easy
            };
    }
}
