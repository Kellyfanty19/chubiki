using System;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Manages mood clamping (0..100), mood labels, penalties, and hint visibility.
    /// </summary>
    public class MoodSystem
    {
        public const int MinMood = 0;
        public const int MaxMood = 100;
        private const int HardHintThreshold = 45;

        public int ClampMood(int value) => Math.Clamp(value, MinMood, MaxMood);

        public int ApplyDelta(Player player, int rawDelta, DifficultySettings difficulty)
        {
            int adjustedDelta = rawDelta < 0
                ? (int)Math.Round(rawDelta * difficulty.NegativeMoodMultiplier)
                : rawDelta;

            int previous = player.Mood;
            player.Mood = ClampMood(player.Mood + adjustedDelta);
            return player.Mood - previous;
        }

        public int ApplyDeltaToCharacter(CharacterRole character, int rawDelta, DifficultySettings difficulty)
        {
            int adjustedDelta = rawDelta < 0
                ? (int)Math.Round(rawDelta * difficulty.NegativeMoodMultiplier)
                : rawDelta;

            int previous = character.Mood;
            character.Mood = ClampMood(character.Mood + adjustedDelta);
            return character.Mood - previous;
        }

        public string GetMoodLabel(int mood) =>
            mood switch
            {
                >= 85 => "Радостное",
                >= 60 => "Хорошее",
                >= 35 => "Нейтральное",
                >= 15 => "Грустное",
                _ => "Отчаяние"
            };

        public bool ShouldShowHint(int mood, DifficultySettings difficulty) =>
            difficulty.AlwaysShowHints || mood >= HardHintThreshold;
    }
}

