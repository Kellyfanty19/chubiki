using System;
using System.Collections.Generic;

namespace Chubiki.Models
{
    /// <summary>
    /// Represents the player state during a visual novel session (R5).
    /// </summary>
    [Serializable]
    public class Player
    {
        private string _name = "Игрок";
        private int _mood;
        private double _elapsedSeconds;
        private readonly List<string> _foundChubiks = new();

        public string Name
        {
            get => _name;
            set => _name = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Имя игрока не может быть пустым.", nameof(value))
                : value.Trim();
        }

        public int Mood
        {
            get => _mood;
            set => _mood = Math.Clamp(value, 0, 100);
        }

        public double ElapsedSeconds
        {
            get => _elapsedSeconds;
            set => _elapsedSeconds = value < 0 ? 0 : value;
        }

        public int? UserId { get; set; }
        public IReadOnlyList<string> FoundChubiks => _foundChubiks;
        public int FoundCount => _foundChubiks.Count;

        public Player(string name, int initialMood, int? userId = null)
        {
            Name = name;
            Mood = initialMood;
            UserId = userId;
        }

        public bool HasFound(string chubikName) => _foundChubiks.Contains(chubikName);

        public void MarkChubikFound(string chubikName)
        {
            if (!string.IsNullOrWhiteSpace(chubikName) && !_foundChubiks.Contains(chubikName))
            {
                _foundChubiks.Add(chubikName);
            }
        }
    }
}

