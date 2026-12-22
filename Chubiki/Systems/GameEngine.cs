#nullable enable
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
    /// Главное Pure C# ядро игры «Чубики» (без зависимостей от UnityEngine и System.Console).
    /// Управляет сессией, 4 маскотами, личным и общим настроением, психологией сложностей (Easy/Medium/Hard),
    /// 5 концовками и сохранением рекордов через SQLite (с резервом в records.txt).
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

        // События для реактивного обновления HUD, анимаций и звука в Unity/консоли
        public event Action<int, string>? OnMoodChanged;
        public event Action<CharacterRole?>? OnActiveChubikChanged;
        public event Action<CharacterRole, int, string>? OnCharacterMoodChanged;
        public event Action<CharacterRole>? OnChubikFound;
        public event Action<CharacterRole>? OnChubikOffended;
        public event Action<GameRecord>? OnVictory;
        public event Action<string>? OnDefeat;

        public double ElapsedSeconds => _sessionTimer.Elapsed.TotalSeconds;
        public int FoundCount => CountChubiks(countFound: true);
        public int OffendedCount => CountChubiks(countFound: false);
        public bool IsAllResolved => Chubiks.Count > 0 && FoundCount + OffendedCount == Chubiks.Count;
        public bool IsVictory => IsAllResolved && FoundCount > 0;
        public int DisplayedMood => ActiveChubik?.Mood ?? Player.Mood;
        public bool IsTimeExpired => Difficulty.TimeLimitSeconds.HasValue && ElapsedSeconds >= Difficulty.TimeLimitSeconds.Value;
        public bool IsDefeat => (IsAllResolved && FoundCount == 0) || IsTimeExpired;
        public CharacterRole? OffendedChubik => FindFirst(c => c.IsOffended);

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

        public List<GameRecord> LoadTopRecords(int limit = 100) => RecordRepository.LoadTopRecords(limit);
        public int GetRegisteredPlayerCount() => PlayerRegistry?.GetRegisteredPlayerCount() ?? 0;

        /// <summary>Запускает новую игровую сессию, регистрирует ник в SQLite и сбрасывает 4 Чубиков.</summary>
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
                    userId = account.Id > 0 ? account.Id : null;
                }
                catch { /* не блокируем игру, если БД временно недоступна */ }
            }

            Player = new Player(resolvedName, Difficulty.InitialMood, userId);
            Chubiks = CreateDefaultChubiks();
            ActiveChubik = null;

            foreach (var c in Chubiks)
            {
                c.IsFound = false;
                c.IsOffended = false;
                // Персональный старт (нигде в UI не раскрывается): Плоб самый стойкий, Дап самый позитивный
                c.Mood = c.Name.ToLowerInvariant() switch
                {
                    "plob" => Math.Min(MoodSystem.MaxMood, Difficulty.InitialMood + 15),
                    "dap" => Math.Min(MoodSystem.MaxMood, Difficulty.InitialMood + 10),
                    "blim" => Math.Max(20, Difficulty.InitialMood - 5),
                    _ => Difficulty.InitialMood
                };
            }

            RecalculateAverageMood();
            _sessionTimer.Restart();
            IsSessionActive = true;

            OnActiveChubikChanged?.Invoke(null);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
        }

        /// <summary>Переключает активного Чубика (его настроение показывается в HUD).</summary>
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

        public void PauseTimer() { if (IsSessionActive && _sessionTimer.IsRunning) _sessionTimer.Stop(); }
        public void ResumeTimer() { if (IsSessionActive && !_sessionTimer.IsRunning) _sessionTimer.Start(); }

        public CharacterRole? GetChubikByName(string name) =>
            FindFirst(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Меняет настроение выбранного (или активного) Чубика и проверяет обиду/поражение.</summary>
        public int ApplyMoodChange(int rawDelta, CharacterRole? target = null)
        {
            CharacterRole? chubik = target ?? ActiveChubik;
            int appliedDelta;

            if (chubik is not null)
            {
                appliedDelta = MoodSystem.ApplyDeltaToCharacter(chubik, rawDelta, Difficulty);
                if (appliedDelta != 0)
                    OnCharacterMoodChanged?.Invoke(chubik, chubik.Mood, MoodSystem.GetMoodLabel(chubik.Mood));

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

            RecalculateAverageMood();
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
            if (IsDefeat) OnDefeat?.Invoke(GetDefeatReason() ?? "Поражение.");
            return appliedDelta;
        }

        /// <summary>Принудительно переводит Чубика в состояние обиды (например, уход Плоба по сюжетной ветке).</summary>
        public void ForceOffendCharacter(CharacterRole chubik)
        {
            if (chubik is null || chubik.IsOffended || chubik.IsFound) return;
            chubik.Mood = MoodSystem.MinMood;
            chubik.IsOffended = true;
            OnCharacterMoodChanged?.Invoke(chubik, chubik.Mood, MoodSystem.GetMoodLabel(chubik.Mood));
            OnChubikOffended?.Invoke(chubik);
            RecalculateAverageMood();
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
            if (IsDefeat) OnDefeat?.Invoke(GetDefeatReason() ?? "Поражение.");
        }

        public string GetCurrentMoodLabel() => MoodSystem.GetMoodLabel(Player.Mood);
        public string GetDisplayedMoodLabel() => MoodSystem.GetMoodLabel(DisplayedMood);
        public bool ShouldShowHint() => MoodSystem.ShouldShowHint(DisplayedMood, Difficulty);

        public string? GetDefeatReason() =>
            IsAllResolved && FoundCount == 0
                ? "Ты обидел всех Чубиков, они больше не вернутся."
                : IsTimeExpired
                    ? $"Время вышло (лимит {Difficulty.TimeLimitSeconds} сек. на сложности {Difficulty.DisplayName})!"
                    : null;

        /// <summary>Формирует заголовок и описание для одной из 5 концовок (4/4, 3/4, 2/4, 1/4, 0/4).</summary>
        public (string Title, string Description) GetEndingSummary() => FoundCount switch
        {
            >= 4 => ("ВСЕ ЧУБИКИ СОБРАНЫ!", "Все 4 Чубика снова вместе на экране регистрации!"),
            3 => ("Неполный состав", "Теперь твой сайт на один чубик меньше, история переписана. Попробуй снова..."),
            2 => ("Значительная потеря", "Значительная потеря, ты уверен, что чувствуешь себя спокойно зная об этом?"),
            1 => ("Любимчик!", $"Любимчик! Теперь у тебя один единственный и главный маскот - {ToRussianName(FindFirst(c => c.IsFound)?.Name ?? "Чубик")}"),
            _ => ("ПРОИГРЫШ", "Ты обидел всех Чубиков, они больше не вернутся.")
        };

        /// <summary>Обрабатывает ответ игрока с учётом психологии сложности (пощада на Easy, сомнение на Hard).</summary>
        public (DialogueNode? NextNode, DialogueChoice Choice, int ActualMoodDelta, bool TriggerChallenge, string? PsychologyNote) ResolveDialogueChoice(int choiceIndex)
        {
            DialogueNode? current = DialogueManager.CurrentNode
                ?? throw new ChubikiGameException("Нельзя выбрать реплику: активный узел диалога отсутствует.");

            if (choiceIndex < 0 || choiceIndex >= current.Choices.Count)
                throw new ChubikiGameException($"Некорректный индекс выбора ({choiceIndex}) в узле «{current.Id}».");

            DialogueChoice choice = current.Choices[choiceIndex];
            bool isNegative = choice.IsNegative || choice.MoodDelta < 0;

            // Easy: 50% шанс мягкого исхода на первую грубость
            if (Difficulty.NegativeChoiceGraceChance > 0 && isNegative && choice.CanBeForgivenOnEasy &&
                _rng.NextDouble() < Difficulty.NegativeChoiceGraceChance)
            {
                return (DialogueManager.AdvanceToNode(choice.GracefulNextNodeId ?? choice.NextNodeId),
                    choice, 0, false, "Чубик смягчился и согласился без споров!");
            }

            // Hard: 50% шанс, что даже добрый ответ вызовет сомнение и потребует уговоров
            if (Difficulty.PositiveChoiceBackfireChance > 0 && !isNegative &&
                !string.IsNullOrWhiteSpace(choice.PersuadeNextNodeId) &&
                _rng.NextDouble() < Difficulty.PositiveChoiceBackfireChance)
            {
                int backfireDelta = ApplyMoodChange(choice.PersuadeMoodDelta);
                return (DialogueManager.AdvanceToNode(choice.PersuadeNextNodeId),
                    choice, backfireDelta, false, "Чубик засомневался — настроение упало, придётся его уговаривать!");
            }

            int actualDelta = choice.MoodDelta != 0 ? ApplyMoodChange(choice.MoodDelta) : 0;
            bool triggerChallenge = !string.IsNullOrWhiteSpace(choice.TriggerChallengeId);
            return (DialogueManager.AdvanceToNode(choice.NextNodeId), choice, actualDelta, triggerChallenge, null);
        }

        public List<CharacterRole> GetRemainingChubiks() => Chubiks.Where(c => !c.IsResolved).ToList();

        /// <summary>Отмечает Чубика возвращённым на подиум и начисляет бонус к настроению.</summary>
        public void MarkCharacterFound(CharacterRole character)
        {
            if (character is null) throw new ChubikiGameException("Нельзя отметить найденным пустого персонажа.");
            if (character.IsFound || character.IsOffended) return;

            character.IsFound = true;
            Player.MarkChubikFound(character.Name);
            ApplyMoodChange(character.BaseMoodBonus, character);
            OnChubikFound?.Invoke(character);
        }

        public GameRecord FinalizeVictoryRecord() => SaveSessionRecord(GetEndingSummary().Title, raiseVictory: true);
        public GameRecord FinalizeDefeatRecord() => SaveSessionRecord("Проигрыш", raiseVictory: false);

        // --- Вспомогательные методы (без LINQ в горячих путях Update) ---

        private GameRecord SaveSessionRecord(string endingTitle, bool raiseVictory)
        {
            StopSession();
            var record = new GameRecord(
                Player.Name, Player.ElapsedSeconds, Player.Mood, Difficulty.Level,
                DateTime.Now, Player.UserId, FoundCount, endingTitle);

            RecordRepository.SaveRecord(record);
            if (raiseVictory) OnVictory?.Invoke(record);
            return record;
        }

        private int CountChubiks(bool countFound)
        {
            int count = 0;
            for (int i = 0; i < Chubiks.Count; i++)
                if (countFound ? Chubiks[i].IsFound : Chubiks[i].IsOffended) count++;
            return count;
        }

        private CharacterRole? FindFirst(Func<CharacterRole, bool> predicate)
        {
            for (int i = 0; i < Chubiks.Count; i++)
                if (predicate(Chubiks[i])) return Chubiks[i];
            return null;
        }

        private void RecalculateAverageMood()
        {
            if (Chubiks.Count == 0) return;
            int sum = 0;
            for (int i = 0; i < Chubiks.Count; i++) sum += Chubiks[i].Mood;
            Player.Mood = (int)Math.Round(sum / (double)Chubiks.Count);
        }

        private static string ToRussianName(string id) => id.ToLowerInvariant() switch
        {
            "plob" => "Плоб",
            "blim" => "Блим",
            "nano" => "Нано",
            "dap" => "Дап",
            _ => id
        };

        private static List<CharacterRole> CreateDefaultChubiks() => new()
        {
            new SeriousCharacter("Plob", "Blue", "Левая сторона карты (синий след)", 12, "01_plob.json", "PlobWall", 4),
            new SeriousCharacter("Blim", "Pink", "Зона «хмуря» (розовая буря)", 14, "02_blim.json", "BlimGaze", 3),
            new ComicCharacter("Nano", "Yellow", "Центр сверху (белая равнина)", 10, "03_nano.json", "NanoEscort", 95),
            new ComicCharacter("Dap", "Orange", "Цветочная поляна рядом с Блимом", 15, "04_dap.json", "DapHills", 90)
        };
    }
}
