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
            private set => _name = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Имя игрока не может быть пустым.", nameof(value))
                : value.Trim();
        }

        public int Mood
        {
            get => _mood;
            private set => _mood = Math.Clamp(value, 0, 100);
        }

        public double ElapsedSeconds
        {
            get => _elapsedSeconds;
            private set => _elapsedSeconds = value < 0 ? 0 : value;
        }

        public int? UserId { get; private set; }
        public IReadOnlyList<string> FoundChubiks => _foundChubiks;
        public int FoundCount => _foundChubiks.Count;

        public Player(string name) : this(name, 65, null) { }

        public Player(string name, int initialMood, int? userId = null)
        {
            Name = name;
            Mood = initialMood;
            UserId = userId;
        }

        /// <summary>Изменяет настроение на delta (с ограничением 0..100) и возвращает фактическое изменение.</summary>
        public int ChangeMood(int delta)
        {
            int previous = _mood;
            Mood = _mood + delta;
            return _mood - previous;
        }

        public void SetMood(int value) => Mood = value;
        public void SetElapsedSeconds(double seconds) => ElapsedSeconds = seconds;
        public void AssignUserId(int? userId) => UserId = userId;
        public bool IsAlive() => _mood > 0;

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

