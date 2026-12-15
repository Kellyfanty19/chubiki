using System;
using Chubiki.Systems;

namespace Chubiki.Models
{
    /// <summary>
    /// Abstract base class for all Chubik characters (R5, R6).
    /// Portable to Unity 2D (no Console or UnityEngine dependencies).
    /// </summary>
    public abstract class CharacterRole
    {
        private string _name = string.Empty;
        private string _color = "White";
        private string _location = "Белое пространство";
        private int _baseMoodBonus;

        public string Name
        {
            get => _name;
            protected set => _name = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Character name cannot be empty.", nameof(value))
                : value;
        }

        public string Color
        {
            get => _color;
            protected set => _color = string.IsNullOrWhiteSpace(value) ? "White" : value;
        }

        public string Location
        {
            get => _location;
            protected set => _location = string.IsNullOrWhiteSpace(value) ? "Белое пространство" : value;
        }

        public int BaseMoodBonus
        {
            get => _baseMoodBonus;
            protected set => _baseMoodBonus = Math.Clamp(value, 0, 50);
        }

        public string DialogueFile { get; protected set; } = string.Empty;
        public string ChallengeId { get; protected set; } = string.Empty;
        public bool IsFound { get; set; }

        protected CharacterRole(
            string name,
            string color,
            string location,
            int baseMoodBonus,
            string dialogueFile,
            string challengeId)
        {
            Name = name;
            Color = color;
            Location = location;
            BaseMoodBonus = baseMoodBonus;
            DialogueFile = dialogueFile;
            ChallengeId = challengeId;
        }

        public virtual string Greet() =>
            $"[{Name}] ({Color}) находится в локации «{Location}».";

        public abstract string ReactToChoice(int choiceIndex);

        public abstract ChallengeOutcome RunChallenge(DifficultySettings difficulty);
    }
}

