#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Хранилище аккаунтов (логин + пароль SHA-256), сохранений прогресса (GameSaves) и таблицы рекордов на базе libsqlite3.
    /// Повторный вход с тем же логином (без учёта регистра, включая кириллицу) проверяет хеш пароля и возвращает тот же аккаунт.
    /// </summary>
    public class SqliteDatabaseStore : IPlayerRegistry, IRecordRepository
    {
        private const int SQLITE_OK = 0, SQLITE_ROW = 100, SQLITE_DONE = 101, DefaultLimit = 100;
        private const int MinLoginLength = 3, MaxLoginLength = 20, MinPasswordLength = 4;
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";
        private static readonly IntPtr SQLITE_TRANSIENT = new(-1);

        private readonly string _dbFilePath;
        private readonly RecordManager? _fallbackRecords;
        private bool _initialized, _sqliteAvailable;

        public string DatabasePath => _dbFilePath;
        public bool IsSqliteActive { get { EnsureInitialized(); return _sqliteAvailable; } }

        public SqliteDatabaseStore(string dbFilePath, RecordManager? fallbackRecords = null) =>
            (_dbFilePath, _fallbackRecords) = (dbFilePath, fallbackRecords);

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                string? dir = Path.GetDirectoryName(_dbFilePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                using var db = OpenDb();
                Exec(db.Handle, @"
                    PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;
                    CREATE TABLE IF NOT EXISTS Players (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT, Nickname TEXT NOT NULL UNIQUE,
                        PasswordHash TEXT NOT NULL DEFAULT '', CreatedAt TEXT NOT NULL);
                    CREATE TABLE IF NOT EXISTS GameSessions (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT, PlayerId INTEGER NOT NULL, Difficulty TEXT NOT NULL,
                        StartedAt TEXT NOT NULL, EndedAt TEXT, TimeSeconds REAL NOT NULL DEFAULT 0,
                        FinalMood INTEGER NOT NULL DEFAULT 0, FoundCount INTEGER NOT NULL DEFAULT 0,
                        Score INTEGER NOT NULL DEFAULT 0, Result TEXT NOT NULL DEFAULT 'in_progress',
                        EndingTitle TEXT NOT NULL DEFAULT '', FOREIGN KEY (PlayerId) REFERENCES Players(Id));
                    CREATE TABLE IF NOT EXISTS GameRecords (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT, PlayerId INTEGER NOT NULL, TimeSeconds REAL NOT NULL,
                        FinalMood INTEGER NOT NULL, Difficulty TEXT NOT NULL, PlayedAt TEXT NOT NULL,
                        FoundCount INTEGER NOT NULL DEFAULT 4, EndingTitle TEXT NOT NULL DEFAULT 'Все Чубики собраны',
                        FOREIGN KEY (PlayerId) REFERENCES Players(Id));
                    CREATE TABLE IF NOT EXISTS GameSaves (
                        PlayerId INTEGER PRIMARY KEY, Difficulty TEXT NOT NULL, ElapsedSeconds REAL NOT NULL,
                        PlayerMood INTEGER NOT NULL, ButterflyPickedUp INTEGER NOT NULL DEFAULT 0,
                        ButterflyDelivered INTEGER NOT NULL DEFAULT 0, ChubikStates TEXT NOT NULL,
                        WorldPositions TEXT NOT NULL DEFAULT '', SavedAt TEXT NOT NULL,
                        FOREIGN KEY (PlayerId) REFERENCES Players(Id));
                    CREATE TABLE IF NOT EXISTS GameContent (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT, Category TEXT NOT NULL, RoleType TEXT NOT NULL,
                        Name TEXT NOT NULL UNIQUE, Color TEXT NOT NULL DEFAULT '', Location TEXT NOT NULL DEFAULT '',
                        BaseMoodBonus INTEGER NOT NULL DEFAULT 10, DialogueFile TEXT NOT NULL DEFAULT '',
                        ChallengeId TEXT NOT NULL DEFAULT '', TraitValue INTEGER NOT NULL DEFAULT 0,
                        BodyText TEXT NOT NULL DEFAULT '');
                    CREATE INDEX IF NOT EXISTS idx_game_records_player  ON GameRecords(PlayerId);
                    CREATE INDEX IF NOT EXISTS idx_game_records_rank    ON GameRecords(FoundCount DESC, TimeSeconds ASC, FinalMood DESC);
                    CREATE INDEX IF NOT EXISTS idx_game_sessions_player ON GameSessions(PlayerId);
                    INSERT OR IGNORE INTO GameContent (Category, RoleType, Name, Color, Location, BaseMoodBonus, DialogueFile, ChallengeId, TraitValue, BodyText) VALUES
                        ('Chubik', 'Serious', 'Plob', 'Blue',   'Левая сторона карты (синий след)', 12, '01_plob.json', 'PlobWall',   4, 'Медленный и мудрый, любит бабочек и тихие разговоры.'),
                        ('Chubik', 'Serious', 'Blim', 'Pink',   'Зона «хмуря» (розовая буря)',      14, '02_blim.json', 'BlimGaze',   3, 'Чувствительный, ценит живое внимание и ритм.'),
                        ('Chubik', 'Comic',   'Nano', 'Yellow', 'Центр сверху (белая равнина)',     10, '03_nano.json', 'NanoEscort', 95,'Самый быстрый непоседа, любит гонки и азарт.'),
                        ('Chubik', 'Comic',   'Dap',  'Orange', 'Цветочная поляна рядом с Блимом',  15, '04_dap.json',  'DapHills',   90,'Сердечко команды, помогает всем вместе.'),
                        ('Tip', 'Tip', 'tip_shift',       '', '', 0, '', '', 0, 'Удерживай Shift, чтобы плавно разогнаться (×1.65 скорости).'),
                        ('Tip', 'Tip', 'tip_plob_help',   '', '', 0, '', '', 0, 'Если забыл, какого цвета друг, спроси Плоба на [E].'),
                        ('Tip', 'Tip', 'tip_butterfly',   '', '', 0, '', '', 0, 'Голубая точка на мини-карте — это бабочка для Плоба.'),
                        ('Tip', 'Tip', 'tip_blim_rhythm', '', '', 0, '', '', 0, 'У Блима нажимай WASD / стрелки, когда нота доходит до верхнего ряда.'),
                        ('Tip', 'Tip', 'tip_dap_hills',   '', '', 0, '', '', 0, 'Холмы Дапа можно обходить или опускать обратно под землю на [E].'),
                        ('Tip', 'Tip', 'tip_nano_chase',  '', '', 0, '', '', 0, 'Если Нано убежал — следи за жёлтой стрелкой над игроком.'),
                        ('Tip', 'Tip', 'tip_audio_esc',   '', '', 0, '', '', 0, 'В меню паузы [Esc] можно отдельно настроить громкость «блюм».'),
                        ('Tip', 'Tip', 'tip_mood_hard',   '', '', 0, '', '', 0, 'На сложности Hard подсказки прячутся, если настроение ниже 45.');");
                TryExec(db.Handle, "ALTER TABLE Players ADD COLUMN PasswordHash TEXT NOT NULL DEFAULT '';");
                TryExec(db.Handle, "ALTER TABLE GameSaves ADD COLUMN WorldPositions TEXT NOT NULL DEFAULT '';");
                TryExec(db.Handle, "ALTER TABLE GameRecords ADD COLUMN FoundCount INTEGER NOT NULL DEFAULT 4;");
                TryExec(db.Handle, "ALTER TABLE GameRecords ADD COLUMN EndingTitle TEXT NOT NULL DEFAULT 'Все Чубики собраны';");
                _sqliteAvailable = true;
            }
            catch { _sqliteAvailable = false; }
        }

        private T WithDb<T>(Func<IntPtr, T> work, Func<T> fallback)
        {
            EnsureInitialized();
            if (!_sqliteAvailable) return fallback();
            try { using var db = OpenDb(); return work(db.Handle); }
            catch { _sqliteAvailable = false; return fallback(); }
        }

        /// <summary>Проверяет доступность SQLite и целостность соединения.</summary>
        public bool TestConnection() => WithDb(db =>
        {
            using var stmt = Prepare(db, "SELECT 1;");
            return sqlite3_step(stmt.Handle) == SQLITE_ROW;
        }, () => false);

        /// <summary>Вычисляет SHA-256 хеш пароля (64 hex-символа в нижнем регистре).</summary>
        public static string HashPassword(string password)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(password ?? string.Empty));
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        private static string? ValidateCredentials(string nickname, string password, bool checkLoginRules)
        {
            string nick = (nickname ?? string.Empty).Trim();
            if (checkLoginRules)
            {
                if (nick.Length < MinLoginLength || nick.Length > MaxLoginLength)
                    return $"Логин должен содержать от {MinLoginLength} до {MaxLoginLength} символов.";
                if (nick.Any(char.IsWhiteSpace))
                    return "Логин не должен содержать пробелы.";
            }
            else if (string.IsNullOrWhiteSpace(nick))
            {
                return "Введите логин.";
            }

            if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
                return $"Пароль должен содержать минимум {MinPasswordLength} символа.";
            return null;
        }

        /// <summary>Регистрирует нового игрока с хешем пароля SHA-256; отклоняет занятый логин.</summary>
        public AuthResult Register(string nickname, string password)
        {
            string? err = ValidateCredentials(nickname, password, checkLoginRules: true);
            if (err is not null) return AuthResult.Fail(err);

            string nick = nickname.Trim();
            string hash = HashPassword(password);
            DateTime now = DateTime.Now;

            return WithDb(db =>
            {
                if (FindPlayerRow(db, nick, now) is not null)
                    return AuthResult.Fail("Такой игрок уже есть. Выберите другой логин или перейдите во «Вход».");

                using (var ins = Prepare(db, "INSERT INTO Players (Nickname, PasswordHash, CreatedAt) VALUES (?1, ?2, ?3);"))
                {
                    BindText(ins.Handle, 1, nick);
                    BindText(ins.Handle, 2, hash);
                    BindText(ins.Handle, 3, FormatDate(now));
                    int rc = sqlite3_step(ins.Handle);
                    if (rc != SQLITE_OK && rc != SQLITE_DONE && FindPlayerRow(db, nick, now) is not null)
                        return AuthResult.Fail("Такой игрок уже есть. Выберите другой логин или перейдите во «Вход».");
                }

                var created = FindPlayerRow(db, nick, now);
                if (created is null) return AuthResult.Fail("Не удалось создать аккаунт в базе данных.");
                created.Value.Account.IsExistingAccount = false;
                return AuthResult.Ok(created.Value.Account);
            }, () => AuthResult.Fail("База данных недоступна. Попробуйте режим «Гость»."));
        }

        /// <summary>Проверяет логин (без учёта регистра кириллицы/латиницы) и SHA-256 хеш пароля.</summary>
        public AuthResult Login(string nickname, string password)
        {
            string? err = ValidateCredentials(nickname, password, checkLoginRules: false);
            if (err is not null) return AuthResult.Fail(err);

            string nick = nickname.Trim();
            string hash = HashPassword(password);
            DateTime now = DateTime.Now;

            return WithDb(db =>
            {
                var found = FindPlayerRow(db, nick, now);
                if (found is null) return AuthResult.Fail("Неверный логин или пароль. Нет аккаунта? Нажмите «Регистрация».");

                var (account, storedHash) = found.Value;
                if (string.IsNullOrEmpty(storedHash))
                {
                    // Мягкое обновление старого аккаунта из версии без паролей
                    using var upd = Prepare(db, "UPDATE Players SET PasswordHash = ?1 WHERE Id = ?2;");
                    BindText(upd.Handle, 1, hash);
                    sqlite3_bind_int(upd.Handle, 2, account.Id);
                    sqlite3_step(upd.Handle);
                }
                else if (!storedHash.Equals(hash, StringComparison.OrdinalIgnoreCase))
                {
                    return AuthResult.Fail("Неверный логин или пароль.");
                }

                account.IsExistingAccount = true;
                return AuthResult.Ok(account);
            }, () => AuthResult.Fail("База данных недоступна. Попробуйте режим «Гость»."));
        }

        /// <summary>Регистрирует нового игрока или входит в существующий аккаунт (регистронезависимо, включая кириллицу).</summary>
        public UserAccount RegisterOrGetByNickname(string nickname)
        {
            string nick = string.IsNullOrWhiteSpace(nickname) ? "Игрок" : nickname.Trim();
            DateTime now = DateTime.Now;
            return WithDb(db =>
            {
                var existing = FindPlayerRow(db, nick, now);
                if (existing is not null) return existing.Value.Account;

                using (var ins = Prepare(db, "INSERT OR IGNORE INTO Players (Nickname, PasswordHash, CreatedAt) VALUES (?1, ?2, ?3);"))
                {
                    BindText(ins.Handle, 1, nick);
                    BindText(ins.Handle, 2, string.Empty);
                    BindText(ins.Handle, 3, FormatDate(now));
                    sqlite3_step(ins.Handle);
                }
                var created = FindPlayerRow(db, nick, now);
                if (created is not null) { created.Value.Account.IsExistingAccount = false; return created.Value.Account; }
                return new UserAccount(0, nick, now);
            }, () => new UserAccount(0, nick, now));
        }

        private static (UserAccount Account, string PasswordHash)? FindPlayerRow(IntPtr db, string nick, DateTime fallback)
        {
            using (var exact = Prepare(db, "SELECT Id, Nickname, PasswordHash, CreatedAt FROM Players WHERE Nickname = ?1 LIMIT 1;"))
            {
                BindText(exact.Handle, 1, nick);
                if (sqlite3_step(exact.Handle) == SQLITE_ROW) return ReadPlayerRow(exact.Handle, nick, fallback);
            }
            // Встроенный SQLite LOWER() не умеет в кириллицу — проверяем без учёта регистра в C#
            using var scan = Prepare(db, "SELECT Id, Nickname, PasswordHash, CreatedAt FROM Players;");
            while (sqlite3_step(scan.Handle) == SQLITE_ROW)
                if (ReadText(scan.Handle, 1, string.Empty).Equals(nick, StringComparison.OrdinalIgnoreCase))
                    return ReadPlayerRow(scan.Handle, nick, fallback);
            return null;
        }

        private static (UserAccount Account, string PasswordHash) ReadPlayerRow(IntPtr stmt, string fallbackNick, DateTime fallbackDate) =>
            (new UserAccount(sqlite3_column_int(stmt, 0), ReadText(stmt, 1, fallbackNick), ParseDate(ReadText(stmt, 3, ""), fallbackDate), true),
             ReadText(stmt, 2, string.Empty));

        public int GetRegisteredPlayerCount() => WithDb(db =>
        {
            using var stmt = Prepare(db, "SELECT COUNT(*) FROM Players;");
            return sqlite3_step(stmt.Handle) == SQLITE_ROW ? sqlite3_column_int(stmt.Handle, 0) : 0;
        }, () => 0);

        /// <summary>Сохраняет или обновляет незавершённый прогресс аккаунта (атомарный upsert в GameSaves).</summary>
        public bool SaveGameState(GameSaveData save) => save.PlayerId > 0 && WithDb(db =>
        {
            string states = string.Join("|", save.Chubiks.Select(kv =>
                $"{kv.Key}:{kv.Value.Mood}:{(kv.Value.IsFound ? 1 : 0)}:{(kv.Value.IsOffended ? 1 : 0)}"));
            using var stmt = Prepare(db, @"
                INSERT INTO GameSaves (PlayerId, Difficulty, ElapsedSeconds, PlayerMood, ButterflyPickedUp, ButterflyDelivered, ChubikStates, WorldPositions, SavedAt)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9)
                ON CONFLICT(PlayerId) DO UPDATE SET
                    Difficulty=excluded.Difficulty, ElapsedSeconds=excluded.ElapsedSeconds, PlayerMood=excluded.PlayerMood,
                    ButterflyPickedUp=excluded.ButterflyPickedUp, ButterflyDelivered=excluded.ButterflyDelivered,
                    ChubikStates=excluded.ChubikStates, WorldPositions=excluded.WorldPositions, SavedAt=excluded.SavedAt;");
            sqlite3_bind_int(stmt.Handle, 1, save.PlayerId);
            BindText(stmt.Handle, 2, save.Difficulty.ToString());
            sqlite3_bind_double(stmt.Handle, 3, Math.Max(0, save.ElapsedSeconds));
            sqlite3_bind_int(stmt.Handle, 4, Math.Clamp(save.PlayerMood, 0, 100));
            sqlite3_bind_int(stmt.Handle, 5, save.ButterflyPickedUp ? 1 : 0);
            sqlite3_bind_int(stmt.Handle, 6, save.ButterflyDelivered ? 1 : 0);
            BindText(stmt.Handle, 7, states);
            BindText(stmt.Handle, 8, save.WorldPositions ?? string.Empty);
            BindText(stmt.Handle, 9, FormatDate(DateTime.Now));
            sqlite3_step(stmt.Handle);
            return true;
        }, () => false);

        /// <summary>Загружает сохранённую сессию аккаунта по PlayerId (или null, если сохранения нет).</summary>
        public GameSaveData? LoadGameState(int playerId) => playerId <= 0 ? null : WithDb<GameSaveData?>(db =>
        {
            using var stmt = Prepare(db, @"
                SELECT p.Nickname, s.Difficulty, s.ElapsedSeconds, s.PlayerMood, s.ButterflyPickedUp, s.ButterflyDelivered, s.ChubikStates, s.SavedAt, s.WorldPositions
                FROM GameSaves s JOIN Players p ON p.Id = s.PlayerId WHERE s.PlayerId = ?1 LIMIT 1;");
            sqlite3_bind_int(stmt.Handle, 1, playerId);
            if (sqlite3_step(stmt.Handle) != SQLITE_ROW) return null;

            var save = new GameSaveData
            {
                PlayerId = playerId,
                Nickname = ReadText(stmt.Handle, 0, "Игрок"),
                Difficulty = Enum.TryParse(ReadText(stmt.Handle, 1, "Easy"), true, out DifficultyLevel d) ? d : DifficultyLevel.Easy,
                ElapsedSeconds = Math.Max(0, sqlite3_column_double(stmt.Handle, 2)),
                PlayerMood = Math.Clamp(sqlite3_column_int(stmt.Handle, 3), 0, 100),
                ButterflyPickedUp = sqlite3_column_int(stmt.Handle, 4) != 0,
                ButterflyDelivered = sqlite3_column_int(stmt.Handle, 5) != 0,
                SavedAt = ParseDate(ReadText(stmt.Handle, 7, ""), DateTime.Now),
                WorldPositions = ReadText(stmt.Handle, 8, string.Empty)
            };

            foreach (string entry in ReadText(stmt.Handle, 6, "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split(':');
                if (parts.Length == 4 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mood))
                    save.Chubiks[parts[0]] = (Math.Clamp(mood, 0, 100), parts[2] == "1", parts[3] == "1");
            }
            return save;
        }, () => null);

        /// <summary>Удаляет незавершённое сохранение аккаунта (после победы или поражения).</summary>
        public void DeleteGameState(int playerId)
        {
            if (playerId <= 0) return;
            WithDb(db =>
            {
                using var stmt = Prepare(db, "DELETE FROM GameSaves WHERE PlayerId = ?1;");
                sqlite3_bind_int(stmt.Handle, 1, playerId);
                sqlite3_step(stmt.Handle);
                return true;
            }, () => false);
        }

        public List<GameRecord> SaveRecord(GameRecord newRecord)
        {
            try { _fallbackRecords?.SaveRecord(newRecord); } catch { }
            List<GameRecord> Fallback() => _fallbackRecords?.LoadTopRecords(DefaultLimit) ?? new List<GameRecord> { newRecord };
            return WithDb(db =>
            {
                int playerId = newRecord.UserId is > 0 ? newRecord.UserId.Value : RegisterOrGetByNickname(newRecord.PlayerName).Id;
                newRecord.UserId = playerId;
                using var stmt = Prepare(db, @"
                    INSERT INTO GameRecords (PlayerId, TimeSeconds, FinalMood, Difficulty, PlayedAt, FoundCount, EndingTitle)
                    VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7);");
                sqlite3_bind_int(stmt.Handle, 1, playerId);
                sqlite3_bind_double(stmt.Handle, 2, newRecord.TimeSeconds);
                sqlite3_bind_int(stmt.Handle, 3, newRecord.FinalMood);
                BindText(stmt.Handle, 4, newRecord.Difficulty.ToString());
                BindText(stmt.Handle, 5, FormatDate(newRecord.Date));
                sqlite3_bind_int(stmt.Handle, 6, newRecord.FoundCount);
                BindText(stmt.Handle, 7, newRecord.EndingTitle);
                sqlite3_step(stmt.Handle);
                return LoadTopRecords(DefaultLimit);
            }, Fallback);
        }

        /// <summary>Открывает запись новой партии в GameSessions и возвращает её Id.</summary>
        public int StartSession(int playerId, DifficultyLevel difficulty) => playerId <= 0 ? 0 : WithDb(db =>
        {
            using (var ins = Prepare(db, "INSERT INTO GameSessions (PlayerId, Difficulty, StartedAt, Result) VALUES (?1, ?2, ?3, 'in_progress');"))
            {
                sqlite3_bind_int(ins.Handle, 1, playerId);
                BindText(ins.Handle, 2, difficulty.ToString());
                BindText(ins.Handle, 3, FormatDate(DateTime.Now));
                sqlite3_step(ins.Handle);
            }
            using var idStmt = Prepare(db, "SELECT last_insert_rowid();");
            return sqlite3_step(idStmt.Handle) == SQLITE_ROW ? sqlite3_column_int(idStmt.Handle, 0) : 0;
        }, () => 0);

        /// <summary>Закрывает запись партии в GameSessions со статусом win, lose или quit.</summary>
        public void EndSession(int sessionId, double timeSeconds, int finalMood, int foundCount, int score, string result, string endingTitle)
        {
            if (sessionId <= 0) return;
            WithDb(db =>
            {
                using var upd = Prepare(db, @"
                    UPDATE GameSessions
                    SET EndedAt = ?1, TimeSeconds = ?2, FinalMood = ?3, FoundCount = ?4, Score = ?5, Result = ?6, EndingTitle = ?7
                    WHERE Id = ?8;");
                BindText(upd.Handle, 1, FormatDate(DateTime.Now));
                sqlite3_bind_double(upd.Handle, 2, Math.Max(0, timeSeconds));
                sqlite3_bind_int(upd.Handle, 3, Math.Clamp(finalMood, 0, 100));
                sqlite3_bind_int(upd.Handle, 4, Math.Clamp(foundCount, 0, 4));
                sqlite3_bind_int(upd.Handle, 5, Math.Max(0, score));
                BindText(upd.Handle, 6, string.IsNullOrWhiteSpace(result) ? "quit" : result);
                BindText(upd.Handle, 7, endingTitle ?? string.Empty);
                sqlite3_bind_int(upd.Handle, 8, sessionId);
                sqlite3_step(upd.Handle);
                return true;
            }, () => false);
        }

        /// <summary>Возвращает личную статистику игрока из GameSessions (с откатом на GameRecords для старых записей).</summary>
        public PlayerStats? GetPlayerStats(int playerId) => playerId <= 0 ? null : WithDb<PlayerStats?>(db =>
        {
            string nick = "Игрок";
            using (var pStmt = Prepare(db, "SELECT Nickname FROM Players WHERE Id = ?1 LIMIT 1;"))
            {
                sqlite3_bind_int(pStmt.Handle, 1, playerId);
                if (sqlite3_step(pStmt.Handle) != SQLITE_ROW) return null;
                nick = ReadText(pStmt.Handle, 0, "Игрок");
            }

            var stats = new PlayerStats { PlayerId = playerId, Nickname = nick };
            using (var sStmt = Prepare(db, @"
                SELECT COUNT(*),
                       COALESCE(SUM(CASE WHEN Result = 'win' THEN 1 ELSE 0 END), 0),
                       COALESCE(SUM(CASE WHEN Result = 'lose' THEN 1 ELSE 0 END), 0),
                       COALESCE(SUM(CASE WHEN Result = 'quit' THEN 1 ELSE 0 END), 0),
                       COALESCE(MAX(FoundCount), 0),
                       COALESCE(MAX(FinalMood), 0),
                       MIN(CASE WHEN Result = 'win' AND TimeSeconds > 0 THEN TimeSeconds END),
                       MAX(COALESCE(EndedAt, StartedAt))
                FROM GameSessions WHERE PlayerId = ?1;"))
            {
                sqlite3_bind_int(sStmt.Handle, 1, playerId);
                if (sqlite3_step(sStmt.Handle) == SQLITE_ROW)
                {
                    stats.TotalSessions = sqlite3_column_int(sStmt.Handle, 0);
                    stats.Wins = sqlite3_column_int(sStmt.Handle, 1);
                    stats.Losses = sqlite3_column_int(sStmt.Handle, 2);
                    stats.Quits = sqlite3_column_int(sStmt.Handle, 3);
                    stats.BestFoundCount = sqlite3_column_int(sStmt.Handle, 4);
                    stats.BestMood = sqlite3_column_int(sStmt.Handle, 5);
                    double bestTime = sqlite3_column_double(sStmt.Handle, 6);
                    stats.BestWinTimeSeconds = bestTime > 0 ? bestTime : null;
                    string last = ReadText(sStmt.Handle, 7, "");
                    if (!string.IsNullOrWhiteSpace(last)) stats.LastPlayedAt = ParseDate(last, DateTime.Now);
                }
            }

            if (stats.TotalSessions == 0)
            {
                using var rStmt = Prepare(db, @"
                    SELECT COUNT(*),
                           COALESCE(SUM(CASE WHEN FoundCount > 0 THEN 1 ELSE 0 END), 0),
                           COALESCE(SUM(CASE WHEN FoundCount = 0 THEN 1 ELSE 0 END), 0),
                           COALESCE(MAX(FoundCount), 0),
                           COALESCE(MAX(FinalMood), 0),
                           MIN(CASE WHEN FoundCount > 0 AND TimeSeconds > 0 THEN TimeSeconds END),
                           MAX(PlayedAt)
                    FROM GameRecords WHERE PlayerId = ?1;");
                sqlite3_bind_int(rStmt.Handle, 1, playerId);
                if (sqlite3_step(rStmt.Handle) == SQLITE_ROW && sqlite3_column_int(rStmt.Handle, 0) > 0)
                {
                    stats.TotalSessions = sqlite3_column_int(rStmt.Handle, 0);
                    stats.Wins = sqlite3_column_int(rStmt.Handle, 1);
                    stats.Losses = sqlite3_column_int(rStmt.Handle, 2);
                    stats.BestFoundCount = sqlite3_column_int(rStmt.Handle, 3);
                    stats.BestMood = sqlite3_column_int(rStmt.Handle, 4);
                    double bt = sqlite3_column_double(rStmt.Handle, 5);
                    stats.BestWinTimeSeconds = bt > 0 ? bt : null;
                    string last = ReadText(rStmt.Handle, 6, "");
                    if (!string.IsNullOrWhiteSpace(last)) stats.LastPlayedAt = ParseDate(last, DateTime.Now);
                }
            }
            return stats;
        }, () => null);

        /// <summary>Загружает игровой контент из таблицы GameContent (Часть C).</summary>
        public List<GameContentItem> LoadGameContent(string? category = null) => WithDb(db =>
        {
            var items = new List<GameContentItem>();
            string sql = string.IsNullOrWhiteSpace(category)
                ? "SELECT Id, Category, RoleType, Name, Color, Location, BaseMoodBonus, DialogueFile, ChallengeId, TraitValue, BodyText FROM GameContent ORDER BY Id;"
                : "SELECT Id, Category, RoleType, Name, Color, Location, BaseMoodBonus, DialogueFile, ChallengeId, TraitValue, BodyText FROM GameContent WHERE Category = ?1 ORDER BY Id;";
            using var stmt = Prepare(db, sql);
            if (!string.IsNullOrWhiteSpace(category)) BindText(stmt.Handle, 1, category!.Trim());
            while (sqlite3_step(stmt.Handle) == SQLITE_ROW)
            {
                items.Add(new GameContentItem
                {
                    Id = sqlite3_column_int(stmt.Handle, 0),
                    Category = ReadText(stmt.Handle, 1, "Tip"),
                    RoleType = ReadText(stmt.Handle, 2, "Tip"),
                    Name = ReadText(stmt.Handle, 3, ""),
                    Color = ReadText(stmt.Handle, 4, ""),
                    Location = ReadText(stmt.Handle, 5, ""),
                    BaseMoodBonus = sqlite3_column_int(stmt.Handle, 6),
                    DialogueFile = ReadText(stmt.Handle, 7, ""),
                    ChallengeId = ReadText(stmt.Handle, 8, ""),
                    TraitValue = sqlite3_column_int(stmt.Handle, 9),
                    BodyText = ReadText(stmt.Handle, 10, "")
                });
            }
            return items;
        }, () => new List<GameContentItem>());

        public List<GameRecord> LoadTopRecords(int limit = DefaultLimit)
        {
            int take = limit <= 0 ? DefaultLimit : limit;
            List<GameRecord> Fallback() => _fallbackRecords?.LoadTopRecords(take) ?? new List<GameRecord>();
            return WithDb(db =>
            {
                var results = new List<GameRecord>();
                // GROUP BY p.Id + MAX(...) оставляет строго 1 лучший результат каждого игрока
                using var stmt = Prepare(db, @"
                    SELECT p.Nickname, r.TimeSeconds, r.FinalMood, r.Difficulty, r.PlayedAt, p.Id, r.FoundCount, r.EndingTitle,
                           MAX(r.FoundCount * 100000000 - CAST(MIN(r.TimeSeconds, 99999) * 10 AS INTEGER) * 100 + r.FinalMood) AS RankScore
                    FROM GameRecords r
                    JOIN Players p ON p.Id = r.PlayerId
                    GROUP BY p.Id
                    ORDER BY r.FoundCount DESC, r.TimeSeconds ASC, r.FinalMood DESC
                    LIMIT ?1;");
                sqlite3_bind_int(stmt.Handle, 1, take);
                while (sqlite3_step(stmt.Handle) == SQLITE_ROW)
                {
                    int found = sqlite3_column_int(stmt.Handle, 6);
                    var diff = Enum.TryParse(ReadText(stmt.Handle, 3, "Easy"), true, out DifficultyLevel d) ? d : DifficultyLevel.Easy;
                    results.Add(new GameRecord(
                        ReadText(stmt.Handle, 0, "Игрок"), sqlite3_column_double(stmt.Handle, 1), sqlite3_column_int(stmt.Handle, 2),
                        diff, ParseDate(ReadText(stmt.Handle, 4, ""), DateTime.Now), sqlite3_column_int(stmt.Handle, 5),
                        found, ReadText(stmt.Handle, 7, GameRecord.GetDefaultEndingTitle(found))));
                }
                return results.Count == 0 ? Fallback() : results;
            }, Fallback);
        }

        private DbHandle OpenDb()
        {
            int rc = sqlite3_open(ToUtf8Z(_dbFilePath), out IntPtr db);
            if (rc == SQLITE_OK) { TryExec(db, "PRAGMA foreign_keys = ON;"); return new DbHandle(db); }
            if (db != IntPtr.Zero) sqlite3_close(db);
            throw new InvalidOperationException($"sqlite3_open failed: {rc}");
        }

        private static void Exec(IntPtr db, string sql)
        {
            int rc = sqlite3_exec(db, ToUtf8Z(sql), IntPtr.Zero, IntPtr.Zero, out IntPtr errPtr);
            if (rc == SQLITE_OK) return;
            string msg = errPtr != IntPtr.Zero ? ReadUtf8(errPtr) : $"code {rc}";
            if (errPtr != IntPtr.Zero) sqlite3_free(errPtr);
            throw new InvalidOperationException($"sqlite3_exec failed: {msg}");
        }

        private static void TryExec(IntPtr db, string sql) { try { Exec(db, sql); } catch { } }

        private static StmtHandle Prepare(IntPtr db, string sql)
        {
            byte[] bytes = ToUtf8Z(sql);
            int rc = sqlite3_prepare_v2(db, bytes, bytes.Length - 1, out IntPtr stmt, IntPtr.Zero);
            if (rc != SQLITE_OK || stmt == IntPtr.Zero) throw new InvalidOperationException($"sqlite3_prepare_v2 failed: {rc}");
            return new StmtHandle(stmt);
        }

        private static void BindText(IntPtr stmt, int index, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            sqlite3_bind_text(stmt, index, bytes, bytes.Length, SQLITE_TRANSIENT);
        }

        private static string ReadText(IntPtr stmt, int col, string fallback) =>
            sqlite3_column_text(stmt, col) is var ptr && ptr != IntPtr.Zero ? ReadUtf8(ptr) : fallback;

        private static string FormatDate(DateTime dt) => dt.ToString(DateFormat, CultureInfo.InvariantCulture);

        private static DateTime ParseDate(string raw, DateTime fallback) =>
            DateTime.TryParseExact(raw, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ||
            DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt : fallback;

        private static byte[] ToUtf8Z(string value)
        {
            byte[] raw = Encoding.UTF8.GetBytes(value), buf = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, buf, 0, raw.Length);
            return buf;
        }

        private static string ReadUtf8(IntPtr ptr)
        {
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return string.Empty;
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private readonly struct DbHandle : IDisposable { public readonly IntPtr Handle; public DbHandle(IntPtr h) => Handle = h; public void Dispose() { if (Handle != IntPtr.Zero) sqlite3_close(Handle); } }
        private readonly struct StmtHandle : IDisposable { public readonly IntPtr Handle; public StmtHandle(IntPtr h) => Handle = h; public void Dispose() { if (Handle != IntPtr.Zero) sqlite3_finalize(Handle); } }

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open(byte[] filename, out IntPtr db);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr arg, out IntPtr err);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern void sqlite3_free(IntPtr ptr);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr stmt, IntPtr tail);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(IntPtr stmt, int idx, byte[] val, int n, IntPtr dtor);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_int(IntPtr stmt, int idx, int val);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_double(IntPtr stmt, int idx, double val);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr stmt);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_int(IntPtr stmt, int col);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern double sqlite3_column_double(IntPtr stmt, int col);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    }
}
