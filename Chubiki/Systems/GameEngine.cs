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
    /// Главное Pure C# ядро игры «Чубики»: управляет сессией, 4 маскотами, настроением,
    /// психологией сложностей, сохранениями аккаунта в SQLite и таблицей рекордов.
    /// </summary>
    public class GameEngine
    {
        private readonly Stopwatch _sessionTimer = new();
        private readonly Random _rng = new();
        private double _elapsedOffsetSeconds;
        private int _activeDbSessionId;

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
        public bool IsReturningPlayer { get; private set; }
        public bool ResumedFromSave { get; private set; }

        public event Action<int, string>? OnMoodChanged;
        public event Action<CharacterRole?>? OnActiveChubikChanged;
        public event Action<CharacterRole, int, string>? OnCharacterMoodChanged;
        public event Action<CharacterRole>? OnChubikFound;
        public event Action<CharacterRole>? OnChubikOffended;
        public event Action<GameRecord>? OnVictory;
        public event Action<string>? OnDefeat;

        public double ElapsedSeconds => _elapsedOffsetSeconds + _sessionTimer.Elapsed.TotalSeconds;
        public int FoundCount => CountChubiks(true);
        public int OffendedCount => CountChubiks(false);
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
            string dbPath = !string.IsNullOrWhiteSpace(sqliteDbPath) ? sqliteDbPath! : Path.Combine(Path.GetDirectoryName(recordsFilePath) ?? ".", "chubiki.db");
            SqliteStore = new SqliteDatabaseStore(dbPath, RecordManager);
            PlayerRegistry = SqliteStore;
            RecordRepository = SqliteStore;
            Difficulty = DifficultySettings.Easy;
            Player = new Player("Игрок", Difficulty.InitialMood);
        }

        public List<GameRecord> LoadTopRecords(int limit = 100) => RecordRepository.LoadTopRecords(limit);
        public int GetRegisteredPlayerCount() => PlayerRegistry?.GetRegisteredPlayerCount() ?? 0;
        public bool TestDatabaseConnection() => SqliteStore?.TestConnection() ?? false;
        public PlayerStats? GetPlayerStats(int playerId) => SqliteStore?.GetPlayerStats(playerId);
        public List<GameContentItem> GetDatabaseTips() => SqliteStore?.LoadGameContent("Tip") ?? new List<GameContentItem>();
        public string? GetRandomDatabaseTip()
        {
            List<GameContentItem> tips = GetDatabaseTips();
            return tips.Count > 0 ? tips[_rng.Next(tips.Count)].BodyText : null;
        }

        public AuthResult RegisterAccount(string nickname, string password) =>
            PlayerRegistry is not null
                ? PlayerRegistry.Register(nickname, password)
                : AuthResult.Fail("База данных недоступна.");

        public AuthResult LoginAccount(string nickname, string password) =>
            PlayerRegistry is not null
                ? PlayerRegistry.Login(nickname, password)
                : AuthResult.Fail("База данных недоступна.");

        /// <summary>Запускает новую игровую сессию для уже авторизованного аккаунта (или гостя с Id = 0).</summary>
        public void StartNewSessionForAccount(UserAccount account, DifficultyLevel difficultyLevel)
        {
            Difficulty = DifficultySettings.FromLevel(difficultyLevel);
            string nick = string.IsNullOrWhiteSpace(account.Nickname) ? "Игрок" : account.Nickname.Trim();
            int? userId = account.Id > 0 ? account.Id : null;
            InitializeNewSession(nick, userId, account.IsExistingAccount);
        }

        /// <summary>Пытается загрузить незавершённое сохранение для уже проверенного аккаунта.</summary>
        public GameSaveData? TryResumeAccount(UserAccount account)
        {
            if (account.Id <= 0 || SqliteStore is null) return null;
            GameSaveData? save = SqliteStore.LoadGameState(account.Id);
            return save is null ? null : ApplyLoadedSave(account.Nickname, account.Id, save);
        }

        public GameSaveData? PeekSavedGame(int playerId) =>
            playerId > 0 && SqliteStore is not null ? SqliteStore.LoadGameState(playerId) : null;

        /// <summary>Запускает новую игровую сессию (если логин уже был в SQLite, входит в тот же аккаунт).</summary>
        public void StartNewSession(string playerName, DifficultyLevel difficultyLevel)
        {
            Difficulty = DifficultySettings.FromLevel(difficultyLevel);
            var (nick, userId, exists) = ResolveAccount(playerName);
            InitializeNewSession(nick, userId, exists);
        }

        private void InitializeNewSession(string nick, int? userId, bool exists)
        {
            Player = new Player(nick, Difficulty.InitialMood, userId);
            Chubiks = CreateDefaultChubiks();
            ActiveChubik = null;
            _elapsedOffsetSeconds = 0;
            IsReturningPlayer = exists;
            ResumedFromSave = false;

            foreach (var c in Chubiks)
            {
                c.IsFound = c.IsOffended = false;
                c.Mood = c.Name.ToLowerInvariant() switch
                {
                    "plob" => Math.Min(MoodSystem.MaxMood, Difficulty.InitialMood + 15),
                    "dap" => Math.Min(MoodSystem.MaxMood, Difficulty.InitialMood + 10),
                    "blim" => Math.Max(20, Difficulty.InitialMood - 5),
                    _ => Difficulty.InitialMood
                };
            }

            RecalculateAverageMood();
            _activeDbSessionId = userId is > 0 && SqliteStore is not null ? SqliteStore.StartSession(userId.Value, Difficulty.Level) : 0;
            _sessionTimer.Restart();
            IsSessionActive = true;
            OnActiveChubikChanged?.Invoke(null);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
        }

        /// <summary>Пытается войти в существующий аккаунт и восстановить незавершённый прогресс из SQLite.</summary>
        public GameSaveData? TryResumeAccountSession(string playerName)
        {
            var (nick, userId, exists) = ResolveAccount(playerName);
            if (!exists || userId is not > 0 || SqliteStore is null) return null;

            GameSaveData? save = SqliteStore.LoadGameState(userId.Value);
            return save is null ? null : ApplyLoadedSave(nick, userId.Value, save);
        }

        private GameSaveData ApplyLoadedSave(string nick, int userId, GameSaveData save)
        {
            Difficulty = DifficultySettings.FromLevel(save.Difficulty);
            Player = new Player(nick, save.PlayerMood, userId);
            Chubiks = CreateDefaultChubiks();
            ActiveChubik = null;
            _elapsedOffsetSeconds = save.ElapsedSeconds;
            IsReturningPlayer = true;
            ResumedFromSave = true;

            foreach (var c in Chubiks)
            {
                if (save.Chubiks.TryGetValue(c.Name, out var st)) (c.Mood, c.IsFound, c.IsOffended) = (st.Mood, st.IsFound, st.IsOffended);
                else c.Mood = Difficulty.InitialMood;
            }

            RecalculateAverageMood();
            _activeDbSessionId = userId > 0 && SqliteStore is not null ? SqliteStore.StartSession(userId, Difficulty.Level) : 0;
            _sessionTimer.Restart();
            IsSessionActive = true;
            OnActiveChubikChanged?.Invoke(null);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
            return save;
        }

        /// <summary>Сохраняет текущую активную сессию в SQLite (для входа в тот же аккаунт позже).</summary>
        public bool SaveProgressToSql(bool butterflyPickedUp = false, bool butterflyDelivered = false, string worldPositions = "")
        {
            if (!IsSessionActive || Player.UserId is not > 0 || SqliteStore is null || IsDefeat) return false;
            var save = new GameSaveData
            {
                PlayerId = Player.UserId.Value,
                Nickname = Player.Name,
                Difficulty = Difficulty.Level,
                ElapsedSeconds = ElapsedSeconds,
                PlayerMood = Player.Mood,
                ButterflyPickedUp = butterflyPickedUp,
                ButterflyDelivered = butterflyDelivered,
                WorldPositions = worldPositions ?? string.Empty,
                SavedAt = DateTime.Now
            };
            foreach (var c in Chubiks) save.Chubiks[c.Name] = (c.Mood, c.IsFound, c.IsOffended);
            return SqliteStore.SaveGameState(save);
        }

        public void ClearSavedProgress() { if (Player.UserId is > 0) SqliteStore?.DeleteGameState(Player.UserId.Value); }

        private (string Nickname, int? UserId, bool Exists) ResolveAccount(string playerName)
        {
            string nick = string.IsNullOrWhiteSpace(playerName) ? "Игрок" : playerName.Trim();
            if (PlayerRegistry is null) return (nick, null, false);
            try
            {
                UserAccount acc = PlayerRegistry.RegisterOrGetByNickname(nick);
                return (acc.Nickname, acc.Id > 0 ? acc.Id : null, acc.IsExistingAccount);
            }
            catch { return (nick, null, false); }
        }

        public void SetActiveChubik(CharacterRole? chubik)
        {
            ActiveChubik = chubik;
            OnActiveChubikChanged?.Invoke(chubik);
            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
        }

        public void StopSession() { _sessionTimer.Stop(); Player.SetElapsedSeconds(ElapsedSeconds); IsSessionActive = false; }
        public void PauseTimer() { if (IsSessionActive && _sessionTimer.IsRunning) _sessionTimer.Stop(); }
        public void ResumeTimer() { if (IsSessionActive && !_sessionTimer.IsRunning) _sessionTimer.Start(); }
        public CharacterRole? GetChubikByName(string name) => FindFirst(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Меняет настроение выбранного (или активного) Чубика и проверяет обиду/поражение.</summary>
        public int ApplyMoodChange(int rawDelta, CharacterRole? target = null)
        {
            CharacterRole? chubik = target ?? ActiveChubik;
            int appliedDelta;
            if (chubik is not null)
            {
                appliedDelta = MoodSystem.ApplyDeltaToCharacter(chubik, rawDelta, Difficulty);
                if (appliedDelta != 0) OnCharacterMoodChanged?.Invoke(chubik, chubik.Mood, MoodSystem.GetMoodLabel(chubik.Mood));
                if (!chubik.IsOffended && !chubik.IsFound && chubik.Mood <= MoodSystem.MinMood)
                {
                    chubik.IsOffended = true;
                    OnChubikOffended?.Invoke(chubik);
                }
                RecalculateAverageMood();
            }
            else appliedDelta = MoodSystem.ApplyDelta(Player, rawDelta, Difficulty);

            OnMoodChanged?.Invoke(DisplayedMood, GetDisplayedMoodLabel());
            if (IsDefeat) OnDefeat?.Invoke(GetDefeatReason() ?? "Поражение.");
            return appliedDelta;
        }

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
            IsAllResolved && FoundCount == 0 ? "Ты обидел всех Чубиков, они больше не вернутся."
                : IsTimeExpired ? $"Время вышло (лимит {Difficulty.TimeLimitSeconds} сек. на сложности {Difficulty.DisplayName})!" : null;

        public (string Title, string Description) GetEndingSummary() => FoundCount switch
        {
            >= 4 => ("ВСЕ ЧУБИКИ СОБРАНЫ!", "Все 4 Чубика снова вместе на экране регистрации!"),
            3 => ("Неполный состав", "Теперь твой сайт на один чубик меньше, история переписана. Попробуй снова..."),
            2 => ("Значительная потеря", "Значительная потеря, ты уверен, что чувствуешь себя спокойно зная об этом?"),
            1 => ("Любимчик!", $"Любимчик! Теперь у тебя один единственный и главный маскот - {ToRussianName(FindFirst(c => c.IsFound)?.Name ?? "Чубик")}"),
            _ => ("ПРОИГРЫШ", "Ты обидел всех Чубиков, они больше не вернутся.")
        };

        /// <summary>Обрабатывает выбор игрока с учётом психологии сложности (пощада на Easy, сомнение на Hard).</summary>
        public (DialogueNode? NextNode, DialogueChoice Choice, int ActualMoodDelta, bool TriggerChallenge, string? PsychologyNote) ResolveDialogueChoice(int choiceIndex)
        {
            DialogueNode current = DialogueManager.CurrentNode ?? throw new ChubikiGameException("Нельзя выбрать реплику: активный узел диалога отсутствует.");
            if (choiceIndex < 0 || choiceIndex >= current.Choices.Count) throw new ChubikiGameException($"Некорректный индекс выбора ({choiceIndex}) в узле «{current.Id}».");

            DialogueChoice choice = current.Choices[choiceIndex];
            bool isNegative = choice.IsNegative || choice.MoodDelta < 0;

            if (Difficulty.NegativeChoiceGraceChance > 0 && isNegative && choice.CanBeForgivenOnEasy && _rng.NextDouble() < Difficulty.NegativeChoiceGraceChance)
                return (DialogueManager.AdvanceToNode(choice.GracefulNextNodeId ?? choice.NextNodeId), choice, 0, false, "Чубик смягчился и согласился без споров!");

            if (Difficulty.PositiveChoiceBackfireChance > 0 && !isNegative && !string.IsNullOrWhiteSpace(choice.PersuadeNextNodeId) && _rng.NextDouble() < Difficulty.PositiveChoiceBackfireChance)
            {
                int persuadeDelta = ApplyMoodChange(choice.PersuadeMoodDelta);
                if (ActiveChubik?.IsOffended == true)
                    return (null, choice, persuadeDelta, false, "Чубик не поверил и обиделся — он уходит с карты!");
                return (DialogueManager.AdvanceToNode(choice.PersuadeNextNodeId), choice, persuadeDelta, false, "Чубик засомневался — настроение упало, придётся его уговаривать!");
            }

            if (Difficulty.PositiveChoiceOffendChance > 0 && !isNegative && choice.MoodDelta > 0 &&
                ActiveChubik is not null && !ActiveChubik.IsFound && !ActiveChubik.IsOffended &&
                !current.Id.StartsWith("plob_help", StringComparison.OrdinalIgnoreCase) &&
                _rng.NextDouble() < Difficulty.PositiveChoiceOffendChance)
            {
                int offendDelta = ApplyMoodChange(-20);
                if (ActiveChubik.IsOffended)
                    return (null, choice, offendDelta, false, "На Hard Чубик обиделся даже на добрые слова и ушёл с карты!");
                return (DialogueManager.AdvanceToNode(choice.NextNodeId), choice, offendDelta, !string.IsNullOrWhiteSpace(choice.TriggerChallengeId), $"На Hard Чубик обиделся даже на добрый ответ! ({offendDelta} настроения)");
            }

            int actualDelta = choice.MoodDelta != 0 ? ApplyMoodChange(choice.MoodDelta) : 0;
            bool chubikOffended = ActiveChubik?.IsOffended == true;
            return (chubikOffended ? null : DialogueManager.AdvanceToNode(choice.NextNodeId), choice, actualDelta, !chubikOffended && !string.IsNullOrWhiteSpace(choice.TriggerChallengeId), null);
        }

        public List<CharacterRole> GetRemainingChubiks() => Chubiks.Where(c => !c.IsResolved).ToList();

        public void MarkCharacterFound(CharacterRole character)
        {
            if (character is null) throw new ChubikiGameException("Нельзя отметить найденным пустого персонажа.");
            if (character.IsFound || character.IsOffended) return;
            character.IsFound = true;
            Player.MarkChubikFound(character.Name);
            ApplyMoodChange(character.BaseMoodBonus, character);
            OnChubikFound?.Invoke(character);
        }

        public GameRecord FinalizeVictoryRecord() => SaveSessionRecord(GetEndingSummary().Title, true);
        public GameRecord FinalizeDefeatRecord() => SaveSessionRecord("Проигрыш", false);

        /// <summary>Сохраняет прогресс в GameSaves, закрывает GameSessions со статусом 'quit' и останавливает сессию.</summary>
        public void QuitSession(bool butterflyPickedUp = false, bool butterflyDelivered = false, string worldPositions = "")
        {
            SaveProgressToSql(butterflyPickedUp, butterflyDelivered, worldPositions);
            EndActiveDbSession("quit", "Выход в меню");
            StopSession();
        }

        private void EndActiveDbSession(string result, string endingTitle)
        {
            if (_activeDbSessionId <= 0 || SqliteStore is null) return;
            int score = FoundCount * 100 + Player.Mood;
            SqliteStore.EndSession(_activeDbSessionId, ElapsedSeconds, Player.Mood, FoundCount, score, result, endingTitle);
            _activeDbSessionId = 0;
        }

        private GameRecord SaveSessionRecord(string endingTitle, bool raiseVictory)
        {
            StopSession();
            EndActiveDbSession(raiseVictory ? "win" : "lose", endingTitle);
            ClearSavedProgress();
            var record = new GameRecord(Player.Name, Player.ElapsedSeconds, Player.Mood, Difficulty.Level, DateTime.Now, Player.UserId, FoundCount, endingTitle);
            RecordRepository.SaveRecord(record);
            if (raiseVictory) OnVictory?.Invoke(record);
            return record;
        }

        private int CountChubiks(bool countFound)
        {
            int count = 0;
            for (int i = 0; i < Chubiks.Count; i++) if (countFound ? Chubiks[i].IsFound : Chubiks[i].IsOffended) count++;
            return count;
        }

        private CharacterRole? FindFirst(Func<CharacterRole, bool> predicate)
        {
            for (int i = 0; i < Chubiks.Count; i++) if (predicate(Chubiks[i])) return Chubiks[i];
            return null;
        }

        private void RecalculateAverageMood()
        {
            if (Chubiks.Count == 0) return;
            int sum = 0;
            for (int i = 0; i < Chubiks.Count; i++) sum += Chubiks[i].Mood;
            Player.SetMood((int)Math.Round(sum / (double)Chubiks.Count));
        }

        private static string ToRussianName(string id) => id.ToLowerInvariant() switch
        {
            "plob" => "Плоб", "blim" => "Блим", "nano" => "Нано", "dap" => "Дап", _ => id
        };

        /// <summary>Загружает Чубиков из таблицы SQLite GameContent по колонке RoleType (при сбое БД — резервный список).</summary>
        private List<CharacterRole> CreateDefaultChubiks()
        {
            List<GameContentItem>? rows = SqliteStore?.LoadGameContent("Chubik");
            if (rows is { Count: > 0 })
            {
                var loaded = new List<CharacterRole>(rows.Count);
                foreach (GameContentItem item in rows)
                {
                    if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.DialogueFile)) continue;
                    int trait = item.TraitValue > 0 ? item.TraitValue : (item.RoleType.Equals("Serious", StringComparison.OrdinalIgnoreCase) ? 3 : 90);
                    CharacterRole role = item.RoleType.Equals("Serious", StringComparison.OrdinalIgnoreCase)
                        ? new SeriousCharacter(item.Name, item.Color, item.Location, item.BaseMoodBonus, item.DialogueFile, item.ChallengeId, trait)
                        : new ComicCharacter(item.Name, item.Color, item.Location, item.BaseMoodBonus, item.DialogueFile, item.ChallengeId, trait);
                    loaded.Add(role);
                }
                if (loaded.Count > 0) return loaded;
            }

            return new List<CharacterRole>
            {
                new SeriousCharacter("Plob", "Blue", "Левая сторона карты (синий след)", 12, "01_plob.json", "PlobWall", 4),
                new SeriousCharacter("Blim", "Pink", "Зона «хмуря» (розовая буря)", 14, "02_blim.json", "BlimGaze", 3),
                new ComicCharacter("Nano", "Yellow", "Центр сверху (белая равнина)", 10, "03_nano.json", "NanoEscort", 95),
                new ComicCharacter("Dap", "Orange", "Цветочная поляна рядом с Блимом", 15, "04_dap.json", "DapHills", 90)
            };
        }
    }
}
