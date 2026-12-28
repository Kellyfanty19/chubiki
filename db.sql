-- ============================================================================
-- Chubiki («Чубики») — скрипт создания базы данных с нуля (SQLite)
-- Полностью соответствует схеме в Chubiki/Systems/SqliteDatabaseStore.cs
--
-- Использование (SQLite):
--   sqlite3 chubiki.db < db.sql
--
-- Пути, которые игра использует автоматически:
--   • Unity 2D:     ~/.config/unity3d/DefaultCompany/Chubiki/chubiki.db
--   • ConsoleUI:    Chubiki/bin/Release/net10.0/Data/chubiki.db
--
-- Примечание для MySQL / MariaDB:
--   В MySQL замените `INTEGER PRIMARY KEY AUTOINCREMENT` на
--   `INT PRIMARY KEY AUTO_INCREMENT`, уберите строки PRAGMA и используйте
--   `VARCHAR(64)` для Nickname (чтобы работал UNIQUE-индекс).
-- ============================================================================

PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;

-- 1. Аккаунты игроков (вход по логину без учёта регистра + пароль SHA-256)
CREATE TABLE IF NOT EXISTS Players (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    Nickname     TEXT    NOT NULL UNIQUE,
    PasswordHash TEXT    NOT NULL DEFAULT '',
    CreatedAt    TEXT    NOT NULL
);

-- 2. Завершённые партии и таблица рекордов (рейтинг Топ-100)
CREATE TABLE IF NOT EXISTS GameRecords (
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    PlayerId    INTEGER NOT NULL,
    TimeSeconds REAL    NOT NULL,
    FinalMood   INTEGER NOT NULL,
    Difficulty  TEXT    NOT NULL,
    PlayedAt    TEXT    NOT NULL,
    FoundCount  INTEGER NOT NULL DEFAULT 4,
    EndingTitle TEXT    NOT NULL DEFAULT 'Все Чубики собраны',
    FOREIGN KEY (PlayerId) REFERENCES Players(Id)
);

-- 3. Активное сохранение незаконченной партии (1 слот на аккаунт)
CREATE TABLE IF NOT EXISTS GameSaves (
    PlayerId           INTEGER PRIMARY KEY,
    Difficulty         TEXT    NOT NULL,
    ElapsedSeconds     REAL    NOT NULL,
    PlayerMood         INTEGER NOT NULL,
    ButterflyPickedUp  INTEGER NOT NULL DEFAULT 0,
    ButterflyDelivered INTEGER NOT NULL DEFAULT 0,
    ChubikStates       TEXT    NOT NULL,
    SavedAt            TEXT    NOT NULL,
    FOREIGN KEY (PlayerId) REFERENCES Players(Id)
);

-- Индексы для быстрого выбора рекордов и фильтрации по игроку
CREATE INDEX IF NOT EXISTS idx_game_records_player ON GameRecords(PlayerId);
CREATE INDEX IF NOT EXISTS idx_game_records_rank   ON GameRecords(FoundCount DESC, TimeSeconds ASC, FinalMood DESC);

-- ----------------------------------------------------------------------------
-- Примеры проверочных запросов (выполнить в sqlite3 после игры):
--
--   SELECT Id, Nickname, length(PasswordHash) AS HashLen, substr(PasswordHash, 1, 12) || '...' AS HashPreview, CreatedAt
--   FROM Players;
--   SELECT * FROM GameSaves;
--   SELECT p.Nickname, r.FoundCount, r.TimeSeconds, r.FinalMood,
--          r.Difficulty, r.EndingTitle, r.PlayedAt
--   FROM GameRecords r
--   JOIN Players p ON p.Id = r.PlayerId
--   ORDER BY r.FoundCount DESC, r.TimeSeconds ASC, r.FinalMood DESC
--   LIMIT 100;
-- ----------------------------------------------------------------------------

