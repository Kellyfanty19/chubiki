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
    /// Zero-dependency Pure C# SQLite store via native libsqlite3 P/Invoke.
    /// Implements IPlayerRegistry and IRecordRepository using strictly parameterized queries,
    /// mirroring saved records to records.txt (R8) and falling back safely if sqlite3 is unavailable.
    /// </summary>
    public class SqliteDatabaseStore : IPlayerRegistry, IRecordRepository
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private static readonly IntPtr SQLITE_TRANSIENT = new IntPtr(-1);
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";

        private readonly string _dbFilePath;
        private readonly RecordManager? _fallbackRecords;
        private bool _initialized;
        private bool _sqliteAvailable;

        public string DatabasePath => _dbFilePath;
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

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            try
            {
                string? directory = Path.GetDirectoryName(_dbFilePath);
                if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                IntPtr db = OpenDatabase();
                try
                {
                    ExecNonQuery(db, @"
                        CREATE TABLE IF NOT EXISTS Players (
                            Id INTEGER PRIMARY KEY AUTOINCREMENT,
                            Nickname TEXT NOT NULL UNIQUE,
                            CreatedAt TEXT NOT NULL
                        );");

                    ExecNonQuery(db, @"
                        CREATE TABLE IF NOT EXISTS GameRecords (
                            Id INTEGER PRIMARY KEY AUTOINCREMENT,
                            PlayerId INTEGER NOT NULL,
                            TimeSeconds REAL NOT NULL,
                            FinalMood INTEGER NOT NULL,
                            Difficulty TEXT NOT NULL,
                            PlayedAt TEXT NOT NULL,
                            FOREIGN KEY (PlayerId) REFERENCES Players(Id)
                        );");
                }
                finally
                {
                    sqlite3_close(db);
                }

                _sqliteAvailable = true;
            }
            catch (Exception)
            {
                _sqliteAvailable = false;
            }
        }

        public UserAccount RegisterOrGetByNickname(string nickname)
        {
            string cleanNickname = string.IsNullOrWhiteSpace(nickname) ? "Игрок" : nickname.Trim();
            DateTime now = DateTime.Now;

            EnsureInitialized();
            if (!_sqliteAvailable)
            {
                return new UserAccount(0, cleanNickname, now);
            }

            try
            {
                IntPtr db = OpenDatabase();
                try
                {
                    using (var insertStmt = Prepare(db, "INSERT OR IGNORE INTO Players (Nickname, CreatedAt) VALUES (?1, ?2);"))
                    {
                        BindText(insertStmt.Handle, 1, cleanNickname);
                        BindText(insertStmt.Handle, 2, now.ToString(DateFormat, CultureInfo.InvariantCulture));
                        sqlite3_step(insertStmt.Handle);
                    }

                    using (var selectStmt = Prepare(db, "SELECT Id, Nickname, CreatedAt FROM Players WHERE Nickname = ?1 LIMIT 1;"))
                    {
                        BindText(selectStmt.Handle, 1, cleanNickname);
                        if (sqlite3_step(selectStmt.Handle) == SQLITE_ROW)
                        {
                            int id = sqlite3_column_int(selectStmt.Handle, 0);
                            string dbNick = ReadColumnText(selectStmt.Handle, 1, cleanNickname);
                            string createdRaw = ReadColumnText(selectStmt.Handle, 2, string.Empty);
                            DateTime createdAt = ParseTimestamp(createdRaw, now);
                            return new UserAccount(id, dbNick, createdAt);
                        }
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
            catch (Exception)
            {
                _sqliteAvailable = false;
            }

            return new UserAccount(0, cleanNickname, now);
        }

        public int GetRegisteredPlayerCount()
        {
            EnsureInitialized();
            if (!_sqliteAvailable)
            {
                return 0;
            }

            try
            {
                IntPtr db = OpenDatabase();
                try
                {
                    using (var stmt = Prepare(db, "SELECT COUNT(*) FROM Players;"))
                    {
                        if (sqlite3_step(stmt.Handle) == SQLITE_ROW)
                        {
                            return sqlite3_column_int(stmt.Handle, 0);
                        }
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
            catch (Exception)
            {
                _sqliteAvailable = false;
            }

            return 0;
        }

        public List<GameRecord> SaveRecord(GameRecord newRecord)
        {
            // Keep records.txt synced for R8 compatibility and offline backup
            if (_fallbackRecords is not null)
            {
                try
                {
                    _fallbackRecords.SaveRecord(newRecord);
                }
                catch (Exception)
                {
                    // Ignore backup write error when SQLite succeeds
                }
            }

            EnsureInitialized();
            if (!_sqliteAvailable)
            {
                return _fallbackRecords is not null
                    ? _fallbackRecords.LoadTopRecords(5)
                    : new List<GameRecord> { newRecord };
            }

            try
            {
                int playerId = newRecord.UserId.HasValue && newRecord.UserId.Value > 0
                    ? newRecord.UserId.Value
                    : RegisterOrGetByNickname(newRecord.PlayerName).Id;
                newRecord.UserId = playerId;

                IntPtr db = OpenDatabase();
                try
                {
                    using (var stmt = Prepare(db, @"
                        INSERT INTO GameRecords (PlayerId, TimeSeconds, FinalMood, Difficulty, PlayedAt)
                        VALUES (?1, ?2, ?3, ?4, ?5);"))
                    {
                        sqlite3_bind_int(stmt.Handle, 1, playerId);
                        sqlite3_bind_double(stmt.Handle, 2, newRecord.TimeSeconds);
                        sqlite3_bind_int(stmt.Handle, 3, newRecord.FinalMood);
                        BindText(stmt.Handle, 4, newRecord.Difficulty.ToString());
                        BindText(stmt.Handle, 5, newRecord.Date.ToString(DateFormat, CultureInfo.InvariantCulture));
                        sqlite3_step(stmt.Handle);
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }

                return LoadTopRecords(5);
            }
            catch (Exception)
            {
                _sqliteAvailable = false;
                return _fallbackRecords is not null
                    ? _fallbackRecords.LoadTopRecords(5)
                    : new List<GameRecord> { newRecord };
            }
        }

        public List<GameRecord> LoadTopRecords(int limit = 5)
        {
            int take = limit <= 0 ? 5 : limit;

            EnsureInitialized();
            if (!_sqliteAvailable)
            {
                return _fallbackRecords is not null
                    ? _fallbackRecords.LoadTopRecords(take)
                    : new List<GameRecord>();
            }

            try
            {
                var results = new List<GameRecord>();
                IntPtr db = OpenDatabase();
                try
                {
                    using (var stmt = Prepare(db, @"
                        SELECT p.Nickname, r.TimeSeconds, r.FinalMood, r.Difficulty, r.PlayedAt, p.Id
                        FROM GameRecords r
                        JOIN Players p ON p.Id = r.PlayerId
                        ORDER BY r.TimeSeconds ASC, r.FinalMood DESC
                        LIMIT ?1;"))
                    {
                        sqlite3_bind_int(stmt.Handle, 1, take);
                        while (sqlite3_step(stmt.Handle) == SQLITE_ROW)
                        {
                            string nick = ReadColumnText(stmt.Handle, 0, "Игрок");
                            double timeSec = sqlite3_column_double(stmt.Handle, 1);
                            int mood = sqlite3_column_int(stmt.Handle, 2);
                            string diffRaw = ReadColumnText(stmt.Handle, 3, "Easy");
                            string dateRaw = ReadColumnText(stmt.Handle, 4, string.Empty);
                            int playerId = sqlite3_column_int(stmt.Handle, 5);

                            if (!Enum.TryParse(diffRaw, ignoreCase: true, out DifficultyLevel diff))
                            {
                                diff = DifficultyLevel.Easy;
                            }

                            DateTime playedAt = ParseTimestamp(dateRaw, DateTime.Now);
                            results.Add(new GameRecord(nick, timeSec, mood, diff, playedAt, playerId));
                        }
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }

                if (results.Count == 0 && _fallbackRecords is not null)
                {
                    return _fallbackRecords.LoadTopRecords(take);
                }

                return results;
            }
            catch (Exception)
            {
                _sqliteAvailable = false;
                return _fallbackRecords is not null
                    ? _fallbackRecords.LoadTopRecords(take)
                    : new List<GameRecord>();
            }
        }

        private IntPtr OpenDatabase()
        {
            byte[] pathBytes = ToNullTerminatedUtf8(_dbFilePath);
            int rc = sqlite3_open(pathBytes, out IntPtr db);
            if (rc != SQLITE_OK)
            {
                if (db != IntPtr.Zero)
                {
                    sqlite3_close(db);
                }

                throw new InvalidOperationException($"sqlite3_open failed with code {rc}");
            }

            return db;
        }

        private static void ExecNonQuery(IntPtr db, string sql)
        {
            byte[] sqlBytes = ToNullTerminatedUtf8(sql);
            int rc = sqlite3_exec(db, sqlBytes, IntPtr.Zero, IntPtr.Zero, out IntPtr errPtr);
            if (rc != SQLITE_OK)
            {
                string msg = errPtr != IntPtr.Zero ? ReadUtf8(errPtr) : $"code {rc}";
                if (errPtr != IntPtr.Zero)
                {
                    sqlite3_free(errPtr);
                }

                throw new InvalidOperationException($"sqlite3_exec failed: {msg}");
            }
        }

        private static StatementHandle Prepare(IntPtr db, string sql)
        {
            byte[] sqlBytes = ToNullTerminatedUtf8(sql);
            int rc = sqlite3_prepare_v2(db, sqlBytes, sqlBytes.Length - 1, out IntPtr stmt, IntPtr.Zero);
            if (rc != SQLITE_OK || stmt == IntPtr.Zero)
            {
                throw new InvalidOperationException($"sqlite3_prepare_v2 failed with code {rc}");
            }

            return new StatementHandle(stmt);
        }

        private static void BindText(IntPtr stmt, int index, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            sqlite3_bind_text(stmt, index, bytes, bytes.Length, SQLITE_TRANSIENT);
        }

        private static string ReadColumnText(IntPtr stmt, int columnIndex, string fallback)
        {
            IntPtr ptr = sqlite3_column_text(stmt, columnIndex);
            return ptr == IntPtr.Zero ? fallback : ReadUtf8(ptr);
        }

        private static DateTime ParseTimestamp(string raw, DateTime fallback)
        {
            if (DateTime.TryParseExact(raw, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
            {
                return dt;
            }

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                return dt;
            }

            return fallback;
        }

        private static byte[] ToNullTerminatedUtf8(string value)
        {
            byte[] raw = Encoding.UTF8.GetBytes(value);
            byte[] result = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, result, 0, raw.Length);
            return result;
        }

        private static string ReadUtf8(IntPtr ptr)
        {
            int length = 0;
            while (Marshal.ReadByte(ptr, length) != 0)
            {
                length++;
            }

            if (length == 0)
            {
                return string.Empty;
            }

            byte[] buffer = new byte[length];
            Marshal.Copy(ptr, buffer, 0, length);
            return Encoding.UTF8.GetString(buffer);
        }

        private sealed class StatementHandle : IDisposable
        {
            public IntPtr Handle { get; private set; }

            public StatementHandle(IntPtr handle) => Handle = handle;

            public void Dispose()
            {
                if (Handle != IntPtr.Zero)
                {
                    sqlite3_finalize(Handle);
                    Handle = IntPtr.Zero;
                }
            }
        }

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open(byte[] filename, out IntPtr db);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, out IntPtr errMsg);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern void sqlite3_free(IntPtr ptr);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int numBytes, out IntPtr stmt, IntPtr tail);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int numBytes, IntPtr destructor);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_int(IntPtr stmt, int index, int value);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_int(IntPtr stmt, int col);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern double sqlite3_column_double(IntPtr stmt, int col);

        [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    }
}
