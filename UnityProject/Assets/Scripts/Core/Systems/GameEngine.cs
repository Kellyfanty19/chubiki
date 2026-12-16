using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Chubiki.Exceptions;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Core Pure C# game engine with event-driven hooks for Unity 2D HUD, animations, and Fungus/Ink.
    /// Zero Console or UnityEngine dependencies.
    /// </summary>
    public class GameEngine
    {
        private readonly Stopwatch _sessionTimer = new();

        public Player Player { get; private set; }
        public DifficultySettings Difficulty { get; private set; }
        public List<CharacterRole> Chubiks { get; private set; } = new();

        public MoodSystem MoodSystem { get; } = new();
        public DialogueManager DialogueManager { get; }
        public ChallengeManager ChallengeManager { get; } = new();
        public RecordManager RecordManager { get; }

        public bool IsSessionActive { get; private set; }

        // Event-driven hooks for Unity 2D HUD, Fungus Flowchart, audio & animations
        public event Action<int, string>? OnMoodChanged;
        public event Action<CharacterRole>? OnChubikFound;
        public event Action<GameRecord>? OnVictory;
        public event Action<string>? OnDefeat;

        public double ElapsedSeconds => _sessionTimer.Elapsed.TotalSeconds;
        public bool IsVictory => Chubiks.Count > 0 && Chubiks.All(c => c.IsFound);

        public bool IsTimeExpired =>
            Difficulty.TimeLimitSeconds.HasValue && ElapsedSeconds >= Difficulty.TimeLimitSeconds.Value;

        public bool IsDefeat => Player.Mood <= MoodSystem.MinMood || IsTimeExpired;

        public GameEngine(string dialoguesDirectory, string recordsFilePath)
        {
            DialogueManager = new DialogueManager(dialoguesDirectory);
            RecordManager = new RecordManager(recordsFilePath);
            Difficulty = DifficultySettings.Easy;
            Player = new Player("Игрок", Difficulty.InitialMood);
        }

        public void StartNewSession(string playerName, DifficultyLevel difficultyLevel)
        {
            Difficulty = DifficultySettings.FromLevel(difficultyLevel);
            Player = new Player(playerName, Difficulty.InitialMood);
            Chubiks = CreateDefaultChubiks();

            _sessionTimer.Reset();
            _sessionTimer.Start();
            IsSessionActive = true;

            OnMoodChanged?.Invoke(Player.Mood, GetCurrentMoodLabel());
        }

        public void StopSession()
        {
            _sessionTimer.Stop();
            Player.ElapsedSeconds = ElapsedSeconds;
            IsSessionActive = false;
        }

        public CharacterRole? GetChubikByName(string name) =>
            Chubiks.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        public int ApplyMoodChange(int rawDelta)
        {
            int actual = MoodSystem.ApplyDelta(Player, rawDelta, Difficulty);
            if (actual != 0)
            {
                OnMoodChanged?.Invoke(Player.Mood, GetCurrentMoodLabel());
            }

            if (IsDefeat)
            {
                OnDefeat?.Invoke(GetDefeatReason() ?? "Поражение.");
            }

            return actual;
        }

        public string GetCurrentMoodLabel() => MoodSystem.GetMoodLabel(Player.Mood);
        public bool ShouldShowHint() => MoodSystem.ShouldShowHint(Player.Mood, Difficulty);

        public string? GetDefeatReason() =>
            Player.Mood <= MoodSystem.MinMood
                ? "Настроение упало до нуля — Чубики разбежались ещё дальше!"
                : IsTimeExpired
                    ? $"Время вышло (лимит {Difficulty.TimeLimitSeconds} сек. на сложности {Difficulty.DisplayName})!"
                    : null;

        public List<CharacterRole> GetRemainingChubiks() =>
            Chubiks.Where(c => !c.IsFound).ToList();

        public void MarkCharacterFound(CharacterRole character)
        {
            if (character is null)
            {
                throw new ChubikiGameException("Нельзя отметить найденным пустого персонажа.");
            }

            if (!character.IsFound)
            {
                character.IsFound = true;
                Player.MarkChubikFound(character.Name);
                ApplyMoodChange(character.BaseMoodBonus);
                OnChubikFound?.Invoke(character);
            }
        }

        public GameRecord FinalizeVictoryRecord()
        {
            StopSession();
            var record = new GameRecord(
                Player.Name,
                Player.ElapsedSeconds,
                Player.Mood,
                Difficulty.Level,
                DateTime.Now);

            RecordManager.SaveRecord(record);
            OnVictory?.Invoke(record);
            return record;
        }

        private static List<CharacterRole> CreateDefaultChubiks() => new()
        {
            new SeriousCharacter(
                name: "Plob",
                color: "Blue",
                location: "Левая сторона карты (синий след)",
                baseMoodBonus: 12,
                dialogueFile: "01_plob.json",
                challengeId: "PlobWall",
                patienceThreshold: 4),

            new SeriousCharacter(
                name: "Blim",
                color: "Pink",
                location: "Зона «хмуря» (розовая буря)",
                baseMoodBonus: 14,
                dialogueFile: "02_blim.json",
                challengeId: "BlimGaze",
                patienceThreshold: 3),

            new ComicCharacter(
                name: "Nano",
                color: "Yellow",
                location: "Центр сверху (белая равнина)",
                baseMoodBonus: 10,
                dialogueFile: "03_nano.json",
                challengeId: "NanoEscort",
                energyLevel: 95),

            new ComicCharacter(
                name: "Dap",
                color: "Orange",
                location: "Цветочная поляна рядом с Блимом",
                baseMoodBonus: 15,
                dialogueFile: "04_dap.json",
                challengeId: "DapHills",
                energyLevel: 90)
        };
    }
}

