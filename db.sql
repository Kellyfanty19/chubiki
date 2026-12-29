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
--   `VARCHAR(64)` для Nickname/Name (чтобы работал UNIQUE-индекс).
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

-- 2. История всех игровых сессий (win / lose / quit)
CREATE TABLE IF NOT EXISTS GameSessions (
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    PlayerId    INTEGER NOT NULL,
    Difficulty  TEXT    NOT NULL,
    StartedAt   TEXT    NOT NULL,
    EndedAt     TEXT,
    TimeSeconds REAL    NOT NULL DEFAULT 0,
    FinalMood   INTEGER NOT NULL DEFAULT 0,
    FoundCount  INTEGER NOT NULL DEFAULT 0,
    Score       INTEGER NOT NULL DEFAULT 0,
    Result      TEXT    NOT NULL DEFAULT 'in_progress',
    EndingTitle TEXT    NOT NULL DEFAULT '',
    FOREIGN KEY (PlayerId) REFERENCES Players(Id)
);

-- 3. Завершённые партии и таблица рекордов (рейтинг Топ-100, GROUP BY PlayerId)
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

-- 4. Активное сохранение незаконченной партии (1 слот на аккаунт)
CREATE TABLE IF NOT EXISTS GameSaves (
    PlayerId           INTEGER PRIMARY KEY,
    Difficulty         TEXT    NOT NULL,
    ElapsedSeconds     REAL    NOT NULL,
    PlayerMood         INTEGER NOT NULL,
    ButterflyPickedUp  INTEGER NOT NULL DEFAULT 0,
    ButterflyDelivered INTEGER NOT NULL DEFAULT 0,
    ChubikStates       TEXT    NOT NULL,
    WorldPositions     TEXT    NOT NULL DEFAULT '',
    SavedAt            TEXT    NOT NULL,
    FOREIGN KEY (PlayerId) REFERENCES Players(Id)
);

-- 5. Игровой контент (Часть C: персонажи по RoleType + подсказки/события)
CREATE TABLE IF NOT EXISTS GameContent (
    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
    Category      TEXT    NOT NULL,
    RoleType      TEXT    NOT NULL,
    Name          TEXT    NOT NULL UNIQUE,
    Color         TEXT    NOT NULL DEFAULT '',
    Location      TEXT    NOT NULL DEFAULT '',
    BaseMoodBonus INTEGER NOT NULL DEFAULT 10,
    DialogueFile  TEXT    NOT NULL DEFAULT '',
    ChallengeId   TEXT    NOT NULL DEFAULT '',
    TraitValue    INTEGER NOT NULL DEFAULT 0,
    BodyText      TEXT    NOT NULL DEFAULT ''
);

-- Индексы для быстрого выбора рекордов и фильтрации по игроку
CREATE INDEX IF NOT EXISTS idx_game_records_player  ON GameRecords(PlayerId);
CREATE INDEX IF NOT EXISTS idx_game_records_rank    ON GameRecords(FoundCount DESC, TimeSeconds ASC, FinalMood DESC);
CREATE INDEX IF NOT EXISTS idx_game_sessions_player ON GameSessions(PlayerId);

-- Начальное заполнение таблицы контента (12 записей: 4 Чубика + 8 подсказок)
INSERT OR IGNORE INTO GameContent (Category, RoleType, Name, Color, Location, BaseMoodBonus, DialogueFile, ChallengeId, TraitValue, BodyText) VALUES
    ('Chubik', 'Serious', 'Plob', 'Blue',   'Левая сторона карты (синий след)', 12, '01_plob.json', 'PlobWall',   4, 'Медленный и мудрый, любит бабочек и тихие разговоры.'),
    ('Chubik', 'Serious', 'Blim', 'Pink',   'Зона «хмуря» (розовая буря)',      14, '02_blim.json', 'BlimGaze',   3, 'Чувствительный, ценит живое внимание и ритм.'),
    ('Chubik', 'Comic',   'Nano', 'Yellow', 'Центр сверху (белая равнина)',     10, '03_nano.json', 'NanoEscort', 95,'Самый быстрый непоседа, любит гонки и азарт.'),
    ('Chubik', 'Comic',   'Dap',  'Orange', 'Цветочная поляна рядом с Блимом',  15, '04_dap.json',  'DapHills',   90,'Сердечко команды, помогает всем вместе.'),
    ('Tip', 'Tip', 'tip_shift',      '', '', 0, '', '', 0, 'Удерживай Shift, чтобы плавно разогнаться (×1.65 скорости).'),
    ('Tip', 'Tip', 'tip_plob_help',  '', '', 0, '', '', 0, 'Если забыл, какого цвета друг, спроси Плоба на [E].'),
    ('Tip', 'Tip', 'tip_butterfly',  '', '', 0, '', '', 0, 'Голубая точка на мини-карте — это бабочка для Плоба.'),
    ('Tip', 'Tip', 'tip_blim_rhythm','', '', 0, '', '', 0, 'У Блима нажимай WASD / стрелки, когда нота доходит до верхнего ряда.'),
    ('Tip', 'Tip', 'tip_dap_hills',  '', '', 0, '', '', 0, 'Холмы Дапа можно обходить или опускать обратно под землю на [E].'),
    ('Tip', 'Tip', 'tip_nano_chase', '', '', 0, '', '', 0, 'Если Нано убежал — следи за жёлтой стрелкой над игроком.'),
    ('Tip', 'Tip', 'tip_audio_esc',  '', '', 0, '', '', 0, 'В меню паузы [Esc] можно отдельно настроить громкость «блюм».'),
    ('Tip', 'Tip', 'tip_mood_hard',  '', '', 0, '', '', 0, 'На сложности Hard подсказки прячутся, если настроение ниже 45.');

-- ----------------------------------------------------------------------------
-- Примеры проверочных запросов (выполнить в sqlite3 после игры):
--
--   SELECT Id, Nickname, length(PasswordHash) AS HashLen, substr(PasswordHash, 1, 12) || '...' AS HashPreview, CreatedAt
--   FROM Players;
--   SELECT * FROM GameSessions ORDER BY Id DESC LIMIT 20;
--   SELECT * FROM GameSaves;
--   SELECT Id, Category, RoleType, Name, Color, BodyText FROM GameContent;
--   SELECT p.Nickname, COUNT(*) AS Total,
--          SUM(CASE WHEN s.Result = 'win' THEN 1 ELSE 0 END) AS Wins,
--          SUM(CASE WHEN s.Result = 'lose' THEN 1 ELSE 0 END) AS Losses,
--          SUM(CASE WHEN s.Result = 'quit' THEN 1 ELSE 0 END) AS Quits
--   FROM GameSessions s JOIN Players p ON p.Id = s.PlayerId GROUP BY p.Id;
--   SELECT p.Nickname, r.FoundCount, r.TimeSeconds, r.FinalMood, r.Difficulty, r.EndingTitle, r.PlayedAt
--   FROM GameRecords r
--   JOIN Players p ON p.Id = r.PlayerId
--   GROUP BY p.Id
--   ORDER BY r.FoundCount DESC, r.TimeSeconds ASC, r.FinalMood DESC
--   LIMIT 100;
-- ----------------------------------------------------------------------------
