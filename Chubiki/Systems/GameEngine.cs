using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        private readonly Random _rng = new();

        public Player Player { get; private set; }
        public DifficultySettings Difficulty { get; private set; }
        public List<CharacterRole> Chubiks { get; private set; } = new();
        public CharacterRole? ActiveChubik { get; private set; }

        public MoodSystem MoodSystem { get; } = new();
        public DialogueManager DialogueManager { get; }
        public ChallengeManager ChallengeManager { get; } = new();
        public RecordManager RecordManager { get; }
        public IPlayerRegistry? PlayerRegistry { get; }
        public IRecordRepository RecordRepository { get; }
        public SqliteDatabaseStore? SqliteStore { get; }

        public bool IsSessionActive { get; private set; }

        // Event-driven hooks for Unity 2D HUD, Fungus Flowchart, audio & animations
        public event Action<int, string>? OnMoodChanged;
        public event Action<CharacterRole?>? OnActiveChubikChanged;
        public event Action<CharacterRole, int, string>? OnCharacterMoodChanged;
        public event Action<CharacterRole>? OnChubikFound;
        public event Action<CharacterRole>? OnChubikOffended;
        public event Action<GameRecord>? OnVictory;
        public event Action<string>? OnDefeat;

        public double ElapsedSeconds => _sessionTimer.Elapsed.TotalSeconds;
        public int FoundCount => Chubiks.Count(c => c.IsFound);
        public int OffendedCount => Chubiks.Count(c => c.IsOffended);
        public bool IsAllResolved => Chubiks.Count > 0 && Chubiks.All(c => c.IsResolved);
        public bool IsVictory => IsAllResolved && FoundCount > 0;
        public CharacterRole? OffendedChubik => Chubiks.FirstOrDefault(c => c.IsOffended);
        public int DisplayedMood => ActiveChubik?.Mood ?? Player.Mood;

        public bool IsTimeExpired =>
            Difficulty.TimeLimitSeconds.HasValue && ElapsedSeconds >= Difficulty.TimeLimitSeconds.Value;

        public bool IsDefeat => (IsAllResolved && FoundCount == 0) || IsTimeExpired;

        public GameEngine(string dialoguesDirectory, string recordsFilePath, string? sqliteDbPath = null)
        {
            DialogueManager = new DialogueManager(dialoguesDirectory);
            RecordManager = new RecordManager(recordsFilePath);

            string dbPath = !string.IsNullOrWhiteSpace(sqliteDbPath)
                ? sqliteDbPath!
                : Path.Combine(Path.GetDirectoryName(recordsFilePath) ?? ".", "chubiki.db");

            SqliteStore = new SqliteDatabaseStore(dbPath, RecordManager);
            PlayerRegistry = SqliteStore;
            RecordRepository = SqliteStore;

            Difficulty = DifficultySettings.Easy;
            Player = new Player("Игрок", Difficulty.InitialMood);
        }

        public List<GameRecord> LoadTopRecords(int limit = 5) => RecordRepository.LoadTopRecords(limit);

        public int GetRegisteredPlayerCount() => PlayerRegistry?.GetRegisteredPlayerCount() ?? 0;

        public void StartNewSession(string playerName, DifficultyLevel difficultyLevel)
        {
            Difficulty = DifficultySettings.FromLevel(difficultyLevel);

            string resolvedName = string.IsNullOrWhiteSpace(playerName) ? "Игрок" : playerName.Trim();
            int? userId = null;

            if (PlayerRegistry is not null)
            {
                try
                {
                    UserAccount account = PlayerRegistry.RegisterOrGetByNickname(resolvedName);
                    resolvedName = account.Nickname;
                    userId = account.Id > 0 ? account.Id : (int?)null;
                }
                catch (Exception)
                {
                    // Fallback gracefully without blocking gameplay
                }
            }

            Player = new Player(resolvedName, Difficulty.InitialMood, userId);
            Chubiks = CreateDefaultChubiks();
            ActiveChubik = null;

            foreach (CharacterRole chubik in Chubiks)
            {
                chubik.IsFound = false;
                chubik.IsOffended = false;
                chubik.Mood = chubik.Name.Equals("Dap", StringComparison.OrdinalIgnoreCase)
                    ? Math.Min(MoodSystem.MaxMood, Difficulty.InitialMood + 10)
                    : Difficulty.InitialMood;
            }

            Player.Mood = Chubiks.Count > 0
                ? (int)Math.Round(Chubiks.Average(c => c.Mood))
                : Difficulty.InitialMood;

            _sessionTimer.Reset();
            _sessionTimer.Start();
            IsSessionActive = true;

            OnActiveChubikChanged?.Invoke(null);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
        }

        public void SetActiveChubik(CharacterRole? chubik)
        {
            ActiveChubik = chubik;
            OnActiveChubikChanged?.Invoke(chubik);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
        }

        public void StopSession()
        {
            _sessionTimer.Stop();
            Player.ElapsedSeconds = ElapsedSeconds;
            IsSessionActive = false;
        }

        public void PauseTimer()
        {
            if (IsSessionActive && _sessionTimer.IsRunning)
            {
                _sessionTimer.Stop();
            }
        }

        public void ResumeTimer()
        {
            if (IsSessionActive && !_sessionTimer.IsRunning)
            {
                _sessionTimer.Start();
            }
        }

        public CharacterRole? GetChubikByName(string name) =>
            Chubiks.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        public int ApplyMoodChange(int rawDelta, CharacterRole? target = null)
        {
            int appliedDelta = 0;
            CharacterRole? chubik = target ?? ActiveChubik;

            if (chubik is not null)
            {
                appliedDelta = MoodSystem.ApplyDeltaToCharacter(chubik, rawDelta, Difficulty);
                if (appliedDelta != 0)
                {
                    OnCharacterMoodChanged?.Invoke(chubik, chubik.Mood, MoodSystem.GetMoodLabel(chubik.Mood));
                }

                if (!chubik.IsOffended && !chubik.IsFound && chubik.Mood <= MoodSystem.MinMood)
                {
                    chubik.IsOffended = true;
                    OnChubikOffended?.Invoke(chubik);
                }
            }
            else
            {
                appliedDelta = MoodSystem.ApplyDelta(Player, rawDelta, Difficulty);
            }

            if (Chubiks.Count > 0)
            {
                Player.Mood = (int)Math.Round(Chubiks.Average(c => c.Mood));
            }

            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());

            if (IsDefeat)
            {
                OnDefeat?.Invoke(GetDefeatReason() ?? "Поражение.");
            }

            return appliedDelta;
        }

        public string GetCurrentMoodLabel() => MoodSystem.GetMoodLabel(Player.Mood);
        public string GetDisplayedMoodLabel() => MoodSystem.GetMoodLabel(DisplayedMood);
        public bool ShouldShowHint() => MoodSystem.ShouldShowHint(DisplayedMood, Difficulty);

        public string? GetDefeatReason()
        {
            if (IsAllResolved && FoundCount == 0)
            {
                return "Ты обидел всех Чубиков, они больше не вернутся.";
            }

            return IsTimeExpired
                ? $"Время вышло (лимит {Difficulty.TimeLimitSeconds} сек. на сложности {Difficulty.DisplayName})!"
                : null;
        }

        public (string Title, string Description) GetEndingSummary()
        {
            int found = FoundCount;
            if (found >= 4)
            {
                return ("ВСЕ ЧУБИКИ СОБРАНЫ!", "Все 4 Чубика снова вместе на экране регистрации!");
            }

            if (found == 3)
            {
                return ("Неполный состав", "Теперь твой сайт на один чубик меньше, история переписана. Попробуй снова...");
            }

            if (found == 2)
            {
                return ("Значительная потеря", "Значительная потеря, ты уверен, что чувствуешь себя спокойно зная об этом?");
            }

            if (found == 1)
            {
                CharacterRole favorite = Chubiks.First(c => c.IsFound);
                string ruName = favorite.Name.ToLowerInvariant() switch
                {
                    "plob" => "Плоб",
                    "blim" => "Блим",
                    "nano" => "Нано",
                    "dap" => "Дап",
                    _ => favorite.Name
                };
                return ("Любимчик!", $"Любимчик! Теперь у тебя один единственный и главный маскот - {ruName}");
            }

            return ("ПРОИГРЫШ", "Ты обидел всех Чубиков, они больше не вернутся.");
        }

        /// <summary>
        /// Resolves a dialogue choice applying difficulty psychology rules:
        /// - Easy: 50/50 a negative choice is forgiven without penalty or challenge.
        /// - Medium: negative choices always produce negative results.
        /// - Hard: positive choices have a 50% chance to backfire into an extended persuasion node.
        /// </summary>
        public (DialogueNode? NextNode, DialogueChoice Choice, int ActualMoodDelta, bool TriggerChallenge, string? PsychologyNote) ResolveDialogueChoice(int choiceIndex)
        {
            DialogueNode? current = DialogueManager.CurrentNode;
            if (current is null)
            {
                throw new ChubikiGameException("Нельзя выбрать реплику: активный узел диалога отсутствует.");
            }

            if (choiceIndex < 0 || choiceIndex >= current.Choices.Count)
            {
                throw new ChubikiGameException($"Некорректный индекс выбора ({choiceIndex}) в узле «{current.Id}».");
            }

            DialogueChoice choice = current.Choices[choiceIndex];
            bool isNegative = choice.IsNegative || choice.MoodDelta < 0;

            if (Difficulty.NegativeChoiceGraceChance > 0 &&
                isNegative &&
                choice.CanBeForgivenOnEasy &&
                _rng.NextDouble() < Difficulty.NegativeChoiceGraceChance)
            {
                DialogueNode? next = DialogueManager.AdvanceToNode(choice.GracefulNextNodeId ?? choice.NextNodeId);
                return (next, choice, 0, false, "Чубик смягчился и согласился без споров!");
            }

            if (Difficulty.PositiveChoiceBackfireChance > 0 &&
                !isNegative &&
                !string.IsNullOrWhiteSpace(choice.PersuadeNextNodeId) &&
                _rng.NextDouble() < Difficulty.PositiveChoiceBackfireChance)
            {
                int backfireDelta = ApplyMoodChange(choice.PersuadeMoodDelta);
                DialogueNode? next = DialogueManager.AdvanceToNode(choice.PersuadeNextNodeId);
                return (next, choice, backfireDelta, false, "Чубик засомневался — настроение упало, придётся его уговаривать!");
            }

            int actualDelta = choice.MoodDelta != 0 ? ApplyMoodChange(choice.MoodDelta) : 0;
            bool triggerChallenge = !string.IsNullOrWhiteSpace(choice.TriggerChallengeId);
            DialogueNode? standardNext = DialogueManager.AdvanceToNode(choice.NextNodeId);
            return (standardNext, choice, actualDelta, triggerChallenge, null);
        }

        public List<CharacterRole> GetRemainingChubiks() =>
            Chubiks.Where(c => !c.IsResolved).ToList();

        public void MarkCharacterFound(CharacterRole character)
        {
            if (character is null)
            {
                throw new ChubikiGameException("Нельзя отметить найденным пустого персонажа.");
            }

            if (!character.IsFound && !character.IsOffended)
            {
                character.IsFound = true;
                Player.MarkChubikFound(character.Name);
                ApplyMoodChange(character.BaseMoodBonus, character);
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
                DateTime.Now,
                Player.UserId);

            RecordRepository.SaveRecord(record);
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

