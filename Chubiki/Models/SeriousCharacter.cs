using System;
using Chubiki.Systems;

namespace Chubiki.Models
{
    /// <summary>
    /// Serious/sensitive Chubik type (Plob, Blim) with a patience threshold (R6).
    /// </summary>
    public class SeriousCharacter : CharacterRole
    {
        private int _patienceThreshold;

        public int PatienceThreshold
        {
            get => _patienceThreshold;
            set => _patienceThreshold = Math.Clamp(value, 1, 10);
        }

        public SeriousCharacter(
            string name,
            string color,
            string location,
            int baseMoodBonus,
            string dialogueFile,
            string challengeId,
            int patienceThreshold)
            : base(name, color, location, baseMoodBonus, dialogueFile, challengeId) =>
            PatienceThreshold = patienceThreshold;

        public override string Greet() =>
            $"{base.Greet()} Характер серьёзный (порог терпения: {PatienceThreshold}).";

        public override string ReactToChoice(int choiceIndex) =>
            choiceIndex switch
            {
                0 => $"{Name} хмурится: ему важно, чтобы его действительно выслушали.",
                1 => $"{Name} чуть смягчается — кажется, такой подход ему ближе.",
                _ => $"{Name} внимательно наблюдает за твоими действиями."
            };

        public override int GetChallengePatience(DifficultySettings difficulty) =>
            Math.Min(PatienceThreshold, difficulty.PatienceLimit);

        public override ChallengeOutcome RunChallenge(DifficultySettings difficulty)
        {
            int effectivePatience = GetChallengePatience(difficulty);
            int bonus = Math.Max(5, BaseMoodBonus - (difficulty.Level == DifficultyLevel.Hard ? 3 : 0));

            return new ChallengeOutcome(
                isSuccess: true,
                moodDelta: bonus,
                summary: $"{Name} оценил твоё терпение (лимит: {effectivePatience}) и готов вернуться к друзьям.");
        }
    }
}

