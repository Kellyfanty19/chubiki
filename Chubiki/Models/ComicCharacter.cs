using System;
using Chubiki.Systems;

namespace Chubiki.Models
{
    /// <summary>
    /// Playful/energetic Chubik type (Nano, Dap) with an energy level (R6).
    /// </summary>
    public class ComicCharacter : CharacterRole
    {
        private int _energyLevel;

        public int EnergyLevel
        {
            get => _energyLevel;
            set => _energyLevel = Math.Clamp(value, 1, 100);
        }

        public ComicCharacter(
            string name,
            string color,
            string location,
            int baseMoodBonus,
            string dialogueFile,
            string challengeId,
            int energyLevel)
            : base(name, color, location, baseMoodBonus, dialogueFile, challengeId) =>
            EnergyLevel = energyLevel;

        public override string Greet() =>
            $"{base.Greet()} Характер весёлый и энергичный (энергия: {EnergyLevel}%).";

        public override string ReactToChoice(int choiceIndex) =>
            choiceIndex switch
            {
                0 => $"{Name} весело подпрыгивает и сразу подхватывает идею!",
                1 => $"{Name} смеётся и зовёт двигаться дальше вместе!",
                _ => $"{Name} крутится вокруг тебя, излучая позитив!"
            };

        public override ChallengeOutcome RunChallenge(DifficultySettings difficulty)
        {
            int bonus = EnergyLevel >= 80 ? BaseMoodBonus + 5 : BaseMoodBonus;
            if (difficulty.Level == DifficultyLevel.Hard)
            {
                bonus = Math.Max(5, bonus - 2);
            }

            return new ChallengeOutcome(
                isSuccess: true,
                moodDelta: bonus,
                summary: $"{Name} с зарядом энергии {EnergyLevel}% радостно возвращается на место!");
        }
    }
}

