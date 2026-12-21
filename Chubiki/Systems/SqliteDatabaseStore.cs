#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Хранилище игроков и таблицы рекордов на базе нативной библиотеки libsqlite3 (без NuGet-пакетов).
    /// Таблицы: Players (Id, Nickname UNIQUE, CreatedAt) и GameRecords (PlayerId, TimeSeconds, FinalMood, Difficulty, PlayedAt, FoundCount, EndingTitle).
    /// Все SQL-запросы строго параметризованы (?1, ?2...), включён режим WAL для быстрой записи без фризов,
    /// а при недоступности SQLite система автоматически переключается на резервный records.txt.
    /// </summary>
    public class SqliteDatabaseStore : IPlayerRegistry, IRecordRepository
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int DefaultLimit = 100;
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";
        private static readonly IntPtr SQLITE_TRANSIENT = new(-1);

        private readonly string _dbFilePath;
        private readonly RecordManager? _fallbackRecords;
        private bool _initialized;
        private bool _sqliteAvailable;

        public string DatabasePath => _dbFilePath;

        /// <summary>Показывает, активна ли SQLite (иначе используется резервный records.txt).</summary>
        public bool IsSqliteActive
        {
            get
            {
                EnsureInitialized();
                return _sqliteAvailable;
            }
        }

        public SqliteDatabaseStore(string dbFilePath, RecordManager? fallbackRecords = null)
        {
            _dbFilePath = dbFilePath;
            _fallbackRecords = fallbackRecords;
        }

        /// <summary>Однократно создаёт файл БД, включает WAL-режим, создаёт таблицы и мигрирует старые схемы.</summary>
        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                string? directory = Path.GetDirectoryName(_dbFilePath);
                if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

                using var db = OpenDb();
                // WAL + NORMAL убирают заметные fsync-фризы при входе и сохранении рекорда
                Exec(db.Handle, "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;");

                Exec(db.Handle, @"
                    CREATE TABLE IF NOT EXISTS Players (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Nickname TEXT NOT NULL UNIQUE,
                        CreatedAt TEXT NOT NULL
                    );");

                Exec(db.Handle, @"
                    CREATE TABLE IF NOT EXISTS GameRecords (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        PlayerId INTEGER NOT NULL,
                        TimeSeconds REAL NOT NULL,
                        FinalMood INTEGER NOT NULL,
                        Difficulty TEXT NOT NULL,
                        PlayedAt TEXT NOT NULL,
                        FoundCount INTEGER NOT NULL DEFAULT 4,
                        EndingTitle TEXT NOT NULL DEFAULT 'Все Чубики собраны',
                        FOREIGN KEY (PlayerId) REFERENCES Players(Id)
                    );");

                // Безопасная миграция для старых файлов chubiki.db без новых колонок
                TryExec(db.Handle, "ALTER TABLE GameRecords ADD COLUMN FoundCount INTEGER NOT NULL DEFAULT 4;");
                TryExec(db.Handle, "ALTER TABLE GameRecords ADD COLUMN EndingTitle TEXT NOT NULL DEFAULT 'Все Чубики собраны';");

                _sqliteAvailable = true;
            }
            catch
            {
                _sqliteAvailable = false;
            }
        }

        /// <summary>Общая обёртка: проверяет доступность БД, открывает соединение и безопасно падает на fallback.</summary>
        private T WithDb<T>(Func<IntPtr, T> work, Func<T> fallback)
        {
            EnsureInitialized();
            if (!_sqliteAvailable) return fallback();

            try
            {
                using var db = OpenDb();
                return work(db.Handle);
            }
            catch
            {
                _sqliteAvailable = false;
                return fallback();
            }
        }

        /// <summary>Регистрирует нового игрока по нику или возвращает уже существующего (без дублей).</summary>
        public UserAccount RegisterOrGetByNickname(string nickname)
        {
            string cleanNick = string.IsNullOrWhiteSpace(nickname) ? "Игрок" : nickname.Trim();
            DateTime now = DateTime.Now;

            return WithDb(db =>
            {
                using (var insert = Prepare(db, "INSERT OR IGNORE INTO Players (Nickname, CreatedAt) VALUES (?1, ?2);"))
                {
                    BindText(insert.Handle, 1, cleanNick);
                    BindText(insert.Handle, 2, now.ToString(DateFormat, CultureInfo.InvariantCulture));
                    sqlite3_step(insert.Handle);
                }

                using var select = Prepare(db, "SELECT Id, Nickname, CreatedAt FROM Players WHERE Nickname = ?1 LIMIT 1;");
                BindText(select.Handle, 1, cleanNick);
                if (sqlite3_step(select.Handle) != SQLITE_ROW) return new UserAccount(0, cleanNick, now);

                return new UserAccount(
                    sqlite3_column_int(select.Handle, 0),
                    ReadText(select.Handle, 1, cleanNick),
                    ParseDate(ReadText(select.Handle, 2, string.Empty), now));
            }, () => new UserAccount(0, cleanNick, now));
        }

        /// <summary>Возвращает общее число зарегистрированных игроков в таблице Players.</summary>
        public int GetRegisteredPlayerCount() => WithDb(db =>
        {
            using var stmt = Prepare(db, "SELECT COUNT(*) FROM Players;");
            return sqlite3_step(stmt.Handle) == SQLITE_ROW ? sqlite3_column_int(stmt.Handle, 0) : 0;
        }, () => 0);

        /// <summary>Сохраняет рекорд в SQLite и одновременно дублирует его в резервный records.txt.</summary>
        public List<GameRecord> SaveRecord(GameRecord newRecord)
        {
            try { _fallbackRecords?.SaveRecord(newRecord); } catch { /* резервная копия не должна ломать сохранение */ }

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
                BindText(stmt.Handle, 5, newRecord.Date.ToString(DateFormat, CultureInfo.InvariantCulture));
                sqlite3_bind_int(stmt.Handle, 6, newRecord.FoundCount);
                BindText(stmt.Handle, 7, newRecord.EndingTitle);
                sqlite3_step(stmt.Handle);

                return LoadTopRecords(DefaultLimit);
            }, Fallback);
        }

        /// <summary>Загружает до <paramref name="limit"/> лучших рекордов (сначала больше собранных Чубиков, затем быстрее время).</summary>
        public List<GameRecord> LoadTopRecords(int limit = DefaultLimit)
        {
            int take = limit <= 0 ? DefaultLimit : limit;
            List<GameRecord> Fallback() => _fallbackRecords?.LoadTopRecords(take) ?? new List<GameRecord>();

            return WithDb(db =>
            {
                var results = new List<GameRecord>();
                using var stmt = Prepare(db, @"
                    SELECT p.Nickname, r.TimeSeconds, r.FinalMood, r.Difficulty, r.PlayedAt, p.Id, r.FoundCount, r.EndingTitle
                    FROM GameRecords r
                    JOIN Players p ON p.Id = r.PlayerId
                    ORDER BY r.FoundCount DESC, r.TimeSeconds ASC, r.FinalMood DESC
                    LIMIT ?1;");
                sqlite3_bind_int(stmt.Handle, 1, take);

                while (sqlite3_step(stmt.Handle) == SQLITE_ROW)
                {
                    int found = sqlite3_column_int(stmt.Handle, 6);
                    var diff = Enum.TryParse(ReadText(stmt.Handle, 3, "Easy"), true, out DifficultyLevel parsed)
                        ? parsed
                        : DifficultyLevel.Easy;

                    results.Add(new GameRecord(
                        ReadText(stmt.Handle, 0, "Игрок"),
                        sqlite3_column_double(stmt.Handle, 1),
                        sqlite3_column_int(stmt.Handle, 2),
                        diff,
                        ParseDate(ReadText(stmt.Handle, 4, string.Empty), DateTime.Now),
                        sqlite3_column_int(stmt.Handle, 5),
                        found,
                        ReadText(stmt.Handle, 7, GameRecord.GetDefaultEndingTitle(found))));
                }

                return results.Count == 0 ? Fallback() : results;
            }, Fallback);
        }

        // --- Низкоуровневые помощники для работы с libsqlite3 ---

        private DbHandle OpenDb()
        {
            int rc = sqlite3_open(ToUtf8Z(_dbFilePath), out IntPtr db);
            if (rc != SQLITE_OK)
            {
                if (db != IntPtr.Zero) sqlite3_close(db);
                throw new InvalidOperationException($"sqlite3_open failed: {rc}");
            }
            return new DbHandle(db);
        }

        private static void Exec(IntPtr db, string sql)
        {
            int rc = sqlite3_exec(db, ToUtf8Z(sql), IntPtr.Zero, IntPtr.Zero, out IntPtr errPtr);
            if (rc == SQLITE_OK) return;

            string msg = errPtr != IntPtr.Zero ? ReadUtf8(errPtr) : $"code {rc}";
            if (errPtr != IntPtr.Zero) sqlite3_free(errPtr);
            throw new InvalidOperationException($"sqlite3_exec failed: {msg}");
        }

        private static void TryExec(IntPtr db, string sql)
        {
            try { Exec(db, sql); } catch { /* колонка уже существует при повторной миграции */ }
        }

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

        private static string ReadText(IntPtr stmt, int col, string fallback)
        {
            IntPtr ptr = sqlite3_column_text(stmt, col);
            return ptr == IntPtr.Zero ? fallback : ReadUtf8(ptr);
        }

        private static DateTime ParseDate(string raw, DateTime fallback) =>
            DateTime.TryParseExact(raw, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ||
            DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)
                ? dt
                : fallback;

        private static byte[] ToUtf8Z(string value)
        {
            byte[] raw = Encoding.UTF8.GetBytes(value);
            byte[] buf = new byte[raw.Length + 1];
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

        // Автоматическое освобождение дескрипторов БД и SQL-выражений через `using var`
        private readonly struct DbHandle : IDisposable
        {
            public readonly IntPtr Handle;
            public DbHandle(IntPtr handle) => Handle = handle;
            public void Dispose() { if (Handle != IntPtr.Zero) sqlite3_close(Handle); }
        }

        private readonly struct StmtHandle : IDisposable
        {
            public readonly IntPtr Handle;
            public StmtHandle(IntPtr handle) => Handle = handle;
            public void Dispose() { if (Handle != IntPtr.Zero) sqlite3_finalize(Handle); }
        }

        // --- Нативные вызовы P/Invoke к системной libsqlite3 ---

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open(byte[] filename, out IntPtr db);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, out IntPtr errMsg);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern void sqlite3_free(IntPtr ptr);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int numBytes, out IntPtr stmt, IntPtr tail);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int numBytes, IntPtr destructor);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_int(IntPtr stmt, int index, int value);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr stmt);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_int(IntPtr stmt, int col);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern double sqlite3_column_double(IntPtr stmt, int col);
        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    }
}
