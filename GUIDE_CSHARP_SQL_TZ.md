# Полное руководство по проекту Chubiki («Чубики»): SQL, все C#-файлы и проверка по ТЗ

Этот файл объединяет в одном месте:
1. **Как работает SQL (SQLite)** в игре (схема таблиц, вход в аккаунт, сохранения, защита и fallback).
2. **Архитектуру и зеркалирование** (`Chubiki/` ↔ `UnityProject/`).
3. **Разбор всех 46 уникальных C#-файлов** проекта (ядро, консоль, Unity 2D, инструменты редактора).
4. **Честный аудит соответствия ТЗ** (`ТЗ_по_игре`, R1–R10 и `INSTRUCTION.txt`, Раздел 8) + список того, что осталось доделать перед сдачей.

---

## 1. Как работает SQL (SQLite) в проекте

В репозитории **нет отдельных `.sql`-файлов** — вся работа с базой данных, создание таблиц, миграции и параметризованные SQL-запросы находятся прямо в **[`Chubiki/Systems/SqliteDatabaseStore.cs`](Chubiki/Systems/SqliteDatabaseStore.cs)** (и зеркалируются в `UnityProject/Assets/Scripts/Core/Systems/SqliteDatabaseStore.cs`).

Вместо тяжёлых NuGet-пакетов используется прямой **P/Invoke** к системной нативной библиотеке **`libsqlite3`** (`[DllImport("sqlite3")]`). Благодаря этому SQL одинаково работает и в Unity 6.7, и в консольной сборке .NET без дополнительных зависимостей.

### Где хранятся файлы БД и резервной копии
| Среда | Путь к SQLite (`chubiki.db`) | Путь к резервному `records.txt` |
|---|---|---|
| **Unity 6.7 (игра)** | `Application.persistentDataPath/chubiki.db` (на Linux: `~/.config/unity3d/DefaultCompany/Chubiki/chubiki.db`) | `Application.persistentDataPath/records.txt` |
| **ConsoleUI (.NET)** | `AppContext.BaseDirectory/Data/chubiki.db` | `AppContext.BaseDirectory/Data/records.txt` |

### Режим работы и инициализация (`EnsureInitialized`)
При первом обращении к БД один раз создаются каталог и таблицы, включается быстрый режим **WAL** (`Write-Ahead Logging`), чтобы записи не вызывали фризов:
```sql
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
```
Также выполняется безопасная миграция (`TryExec`): добавляются колонки `FoundCount` и `EndingTitle` в `GameRecords`, если файл `chubiki.db` был создан более старой версией игры.

### Схема всех 3 таблиц SQLite

```sql
-- 1. Зарегистрированные аккаунты игроков (без пароля; вход по нику)
CREATE TABLE IF NOT EXISTS Players (
    Id        INTEGER PRIMARY KEY AUTOINCREMENT,
    Nickname  TEXT    NOT NULL UNIQUE,
    CreatedAt TEXT    NOT NULL
);

-- 2. Таблица завершённых прохождений (рекорды, сортировка по собранным Чубикам и времени)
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

-- 3. Слот незавершённого сохранения (1 активное сохранение на аккаунт)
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
```

**Связи:** `GameRecords.PlayerId` и `GameSaves.PlayerId` ссылаются на `Players.Id` (`FOREIGN KEY`). Поле `ChubikStates` хранит состояния всех 4 героев компактной строкой формата `Имя:Настроение:Найден(0/1):Обижен(0/1)|...` (без лишней зависимости от JSON-сериализатора).

### Как работает вход в тот же аккаунт по одинаковому логину
1. Игрок вводит логин (ник) в поле регистрации. В `MainMenuController2D` поле пароля чисто декоративное (автоматически печатаются звёздочки `********` по сюжету).
2. `SqliteDatabaseStore.RegisterOrGetByNickname(nickname)`:
   - Обрезает пробелы; если пусто — подставляет `"Игрок"`.
   - Сначала ищет точное совпадение: `SELECT Id, Nickname, CreatedAt FROM Players WHERE Nickname = ?1 LIMIT 1;`.
   - Если не найдено — сканирует `Players` и сравнивает строки в C# с **`StringComparison.OrdinalIgnoreCase`**! Это важно, потому что встроенный `LOWER()` в SQLite не приводит **кириллицу** к нижнему регистру — благодаря проверке в C# логины `"Элиф"`, `"элиф"` и `"ЭЛИФ"` всегда попадают в **один и тот же аккаунт** без дублей.
   - Если аккаунт найден — возвращает `UserAccount(..., isExistingAccount: true)`.
   - Если нет — делает `INSERT OR IGNORE INTO Players (...)`, перечитывает созданный `Id` и ставит **`isExistingAccount = false`**.

### Жизненный цикл сохранения и загрузки прогресса
```text
Игрок вводит ник → StoryController.BeginGameWithLogin(login)
    │
    ▼
GameEngine.TryResumeAccountSession(login)
    ├── Найдено незавершённое сохранение в GameSaves?
    │       ├── ДА → Восстанавливаются сложность, настроение, таймер (_elapsedOffsetSeconds),
    │       │        все 4 Чубика (на подиуме / ушедшие / на карте) и бабочка.
    │       │        HUD показывает: «С возвращением, <ник>! Прогресс загружен из SQL (X/4).»
    │       └── НЕТ → StartNewSession(login, difficulty) + SaveProgressToSql()
    │                 (если аккаунт уже был в Players — приветствует как вернувшегося игрока).
    ▼
Автосохранение SaveProgressToSql() вызывается (upsert в GameSaves):
    • при старте новой сессии
    • при подборе бабочки (ButterflyPickup2D)
    • при завершении квеста (CompleteCharacterQuest)
    • при обиде Чубика (HandleChubikOffended, если не поражение)
    • при паузе [Esc] (PauseGame)
    • при выходе в главное меню (ReturnToMainMenu — до сброса флагов)
    • при закрытии игры (OnApplicationQuit)
    ▼
Победа или поражение → GameEngine.SaveSessionRecord(...)
    • ClearSavedProgress() → DELETE FROM GameSaves WHERE PlayerId = ?1;
    • RecordRepository.SaveRecord(...) → INSERT INTO GameRecords (...) + резерв в records.txt
    • Следующий вход под тем же логином сохраняет тот же UserId, но начинает чистую игру!
```

### Основные SQL-операции и защита от ошибок
- **Upsert сохранения:**
  ```sql
  INSERT INTO GameSaves (PlayerId, Difficulty, ElapsedSeconds, PlayerMood, ButterflyPickedUp, ButterflyDelivered, ChubikStates, SavedAt)
  VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8)
  ON CONFLICT(PlayerId) DO UPDATE SET ...;
  ```
- **Запрос Топ-100 рекордов (`LoadTopRecords`):**
  ```sql
  SELECT p.Nickname, r.TimeSeconds, r.FinalMood, r.Difficulty, r.PlayedAt, p.Id, r.FoundCount, r.EndingTitle
  FROM GameRecords r JOIN Players p ON p.Id = r.PlayerId
  ORDER BY r.FoundCount DESC, r.TimeSeconds ASC, r.FinalMood DESC
  LIMIT ?1;
  ```
- **Защита от SQL-инъекций:** все значения передаются только через параметры `?1..?8` (`sqlite3_bind_text` / `sqlite3_bind_int` / `sqlite3_bind_double`).
- **Защита от утечек памяти:** дескрипторы БД и запросов обёрнуты в `DbHandle` и `StmtHandle` (`IDisposable`), освобождаются автоматически через `using var`.
- **Резервный канал (Fallback):** обёртка `WithDb<T>(work, fallback)` перехватывает любые сбои SQLite (`try/catch`) и переключает сохранение/чтение рекордов на `RecordManager` (`records.txt`).

---

## 2. Архитектура слоёв и зеркалирование

```text
Data/Dialogues/*.json  (сюжет, ветки, подсказки, moodDelta, triggerChallengeId)
          │
          ▼
┌──────────────────────────────────────────────────────────────────────┐
│  CORE — 100% Pure C# (без UnityEngine и System.Console)              │
│  Models/ (13)   ·   Exceptions/ (1)   ·   Systems/ (11)              │
└──────────────────────────────────────────────────────────────────────┘
          │                                     │
          ▼                                     ▼
  ConsoleUI/ (3 файла)                 UnityBridge/ (14 файлов)
  .NET-консоль (VS Code)               Unity 6.7 2D (#if UNITY_5_3_OR_NEWER)
                                                ▲
                                       Editor/ (4 файла)
                                       Автосборка сцены, билды, AutoSave, MCP
```

**Обязательное зеркалирование (исходник → Unity):**
| Папка в `Chubiki/` | Зеркало в `UnityProject/` |
|---|---|
| `Chubiki/Models/` | `UnityProject/Assets/Scripts/Core/Models/` |
| `Chubiki/Systems/` | `UnityProject/Assets/Scripts/Core/Systems/` |
| `Chubiki/Exceptions/` | `UnityProject/Assets/Scripts/Core/Exceptions/` |
| `Chubiki/UnityBridge/` | `UnityProject/Assets/Scripts/Unity/` |
| `Chubiki/Data/Dialogues/` | `UnityProject/Assets/StreamingAssets/Dialogues/` |

---

## 3. Разбор всех 46 уникальных C#-файлов

### 3.1. Модели данных — `Chubiki/Models/` (13 файлов, Pure C#)

1. **`Player.cs`** — состояние игрока: закрытые поля, валидируемые свойства `Name` (непустое), `Mood` (`0..100`), `ElapsedSeconds` (`≥ 0`), `UserId` (`int?` для связи с SQL), `FoundChubiks` (`IReadOnlyList<string>`), методы `HasFound()` и `MarkChubikFound()`.
2. **`CharacterRole.cs`** — абстрактный базовый класс для всех Чубиков (R5, R6): `Name`, `Color`, `Location`, `BaseMoodBonus`, `Mood`, `IsFound`, `IsOffended`, `IsResolved`, `DialogueFile`, `ChallengeId`; методы `virtual Greet()`, `abstract ReactToChoice(int)`, `abstract RunChallenge(DifficultySettings)`.
3. **`SeriousCharacter.cs`** — наследник `CharacterRole` для **Плоба** и **Блима**: добавляет `PatienceThreshold`, переопределяет (`override`) приветствие, сдержанную реакцию на выбор и расчёт испытания с учётом терпения.
4. **`ComicCharacter.cs`** — наследник `CharacterRole` для **Нано** и **Дапа**: добавляет `EnergyLevel`, переопределяет (`override`) приветствие, энергичную реакцию и бонус `+5` к настроению при высокой энергии.
5. **`DialogueScene.cs`** — корневой DTO для JSON-файла диалога: `SceneId`, `StartNodeId`, `Nodes` (`List<DialogueNode>`).
6. **`DialogueNode.cs`** — один узел диалога: `Id`, `Speaker`, `Text`, `Hint`, `MoodDelta`, `NextNodeId`, `TriggerChallengeId`, `Choices`, свойство `HasChoices`.
7. **`DialogueChoice.cs`** — вариант ответа игрока: `Text`, `NextNodeId`, `MoodDelta`, `TriggerChallengeId`, флаги психологии сложностей (`IsNegative`, `CanBeForgivenOnEasy`, `GracefulNextNodeId`, `PersuadeNextNodeId`, `PersuadeMoodDelta`).
8. **`GameRecord.cs`** — запись рекорда (таблица `GameRecords` и строка `records.txt`): `PlayerName`, `TimeSeconds`, `FinalMood`, `Difficulty`, `Date`, `UserId`, `FoundCount`, `EndingTitle`; методы `GetDefaultEndingTitle()`, `ToFileLine()` и обратно совместимый `Parse()` (5 и 7 колонок).
9. **`GameSaveData.cs`** — снимок незавершённой сессии для таблицы `GameSaves`: `PlayerId`, `Nickname`, `Difficulty`, `ElapsedSeconds`, `PlayerMood`, `ButterflyPickedUp`, `ButterflyDelivered`, словарь `Chubiks` (`Mood`, `IsFound`, `IsOffended`), `SavedAt`.
10. **`UserAccount.cs`** — аккаунт игрока из таблицы `Players`: `Id`, `Nickname`, `CreatedAt`, флаг `IsExistingAccount` (отличает нового игрока от повторного входа).
11. **`DifficultyLevel.cs`** — перечисление уровней сложности: `Easy`, `Medium`, `Hard`.
12. **`QuestState.cs`** — перечисление состояния квеста NPC: `NotStarted`, `Active`, `Completed`, `Offended`.
13. **`ChallengeOutcome.cs`** — результат мини-испытания (`IsSuccess`, `MoodDelta`, `Summary`).

### 3.2. Исключения — `Chubiki/Exceptions/` (1 файл, Pure C#)

14. **`ChubikiGameException.cs`** — собственное исключение (требование R7) для ошибок JSON, файлов рекордов, невалидных индексов выбора и состояний игры. Содержит необязательное свойство `Context`.

### 3.3. Системы и бизнес-логика — `Chubiki/Systems/` (11 файлов, Pure C#)

15. **`GameEngine.cs`** — главное ядро игры без зависимостей от UI: хранит `Player`, `List<CharacterRole>` (4 Чубика), `Stopwatch` + `_elapsedOffsetSeconds`, события (`OnMoodChanged`, `OnActiveChubikChanged`, `OnCharacterMoodChanged`, `OnChubikFound`, `OnChubikOffended`, `OnVictory`, `OnDefeat`). Методы: `StartNewSession`, `TryResumeAccountSession`, `SaveProgressToSql`, `ClearSavedProgress`, `ApplyMoodChange` (с раздельным пересчётом среднего), `ForceOffendCharacter`, `ResolveDialogueChoice` (с учётом Easy grace 50% и Hard backfire 50%), `MarkCharacterFound`, `GetEndingSummary` (5 концовок: 4/4, 3/4, 2/4, 1/4 «Любимчик!», 0/4), `FinalizeVictoryRecord`, `FinalizeDefeatRecord`.
16. **`SqliteDatabaseStore.cs`** — полная работа с SQLite (`libsqlite3`): таблицы `Players`, `GameRecords`, `GameSaves`, регистронезависимый поиск аккаунтов (включая кириллицу), upsert/load/delete сохранений, параметризованные запросы, WAL-режим, миграция старых БД и автоматический fallback на `RecordManager`.
17. **`RecordManager.cs`** — резервное файловое хранилище рекордов (`records.txt`, до 100 записей). Сортировка: больше найденных Чубиков → меньше время → выше настроение. Реализует `IRecordRepository`.
18. **`IPlayerRegistry.cs`** — интерфейс регистрации/входа по нику (`RegisterOrGetByNickname`, `GetRegisteredPlayerCount`). Отделяет `GameEngine` от конкретного драйвера БД.
19. **`IRecordRepository.cs`** — интерфейс сохранения и загрузки рекордов (`SaveRecord`, `LoadTopRecords`).
20. **`DialogueManager.cs`** — загружает и кеширует JSON-диалоги (`Newtonsoft.Json` в Unity, `System.Text.Json` в .NET), выполняет переходы `AdvanceToNode` и `SelectChoice`, бросает `ChubikiGameException` при отсутствующем файле/узле/битом JSON.
21. **`MoodSystem.cs`** — зажимает настроение в `0..100`, применяет множитель штрафа сложности (`NegativeMoodMultiplier`), переводит число в метку («Радостное»..«Отчаяние») и определяет видимость подсказок (`HardHintThreshold = 45`).
22. **`ChallengeManager.cs`** — текстовая/чистая логика 4 испытаний для консольной версии (`PlobWall`, `PlobCancelWall`, `BlimGaze`, `NanoEscort`/`NanoRunAway`, `DapHills`) через интерфейс `IChallengePrompt`.
23. **`IChallengePrompt.cs`** — абстракция баннера, сообщений и выбора вариантов в испытаниях (реализуется `ConsoleRenderer` и `StoryController`).
24. **`DifficultySettings.cs`** — параметры 3 сложностей: `Easy` (старт 65, терпение 5, штрафы ×1.0, 50% шанс пощады на резкий ответ, подсказки всегда), `Medium` (старт 55, терпение 4, штрафы ×1.4), `Hard` (старт 45, терпение 3, штрафы ×1.8, 50% шанс сомнения на добрый ответ, подсказки скрываются ниже 45).
25. **`TimeFormatter.cs`** — форматирует секунды в читаемый вид (`с`, `м с`, `ч м с`).

### 3.4. Консольный интерфейс — `Chubiki/ConsoleUI/` (3 файла, только .NET)

26. **`Program.cs`** — точка входа консольной версии (R1, R3): `Main()` содержит только вызовы методов (`ConfigureConsoleEncoding`, `CreateGameEngine`, `RunMainMenuLoop`). Управляет меню, выбором сложности, обходом Чубиков, диалогами, испытаниями и экранами финала с перехватом `ChubikiGameException`.
27. **`ConsoleRenderer.cs`** — цветная отрисовка заставки, меню, карты Чубиков, диалогового HUD (подсказки сверху слева, настроение сверху справа), правил, Топ-рекордов и экранов победы/поражения. Реализует `IChallengePrompt`.
28. **`InputValidator.cs`** — проверка консольного ввода (R2): `int.TryParse`, проверка диапазона `[min..max]`, непустая строка имени, ожидание Enter.

### 3.5. Интеграция с Unity 2D — `Chubiki/UnityBridge/` (14 файлов, `#if UNITY_5_3_OR_NEWER`)

29. **`StoryController.cs`** — главный оркестратор Unity-сцены: связывает `GameEngine` с Fungus, большим розовым окном диалога, печатной машинкой (разная скорость для Плоба и Нано), палитрой спикеров, паузой `[Esc]`, звуком `[M]`, предтуториалом (`TutorialPanel`), маяком финала на подиуме, случайным спавном Чубиков и бабочки (50% на полянке Дапа). Содержит:
    - единый арбитр `[E]` (`CanButterflyHandleInteract` и `CanNpcHandleInteract`), чтобы Плоб не перехватывал кнопку у бабочки и других героев, а во время испытания Дапа/Блима/Нано другие NPC не мешали;
    - динамическую согласованность реплик Плоба с реальной картой (`ResolveDynamicNodeContent`);
    - защиту от спама кнопок (`_lastDialogueActionFrame`, `DisableButtonNavigation`), `try/catch` + `ForceRecoverFromDialogueError` и анти-софтлок сторож в `Update()`;
    - интеграцию SQL-сохранений (`BeginGameWithLogin`, `ApplyLoadedSaveToWorld`, `SaveProgressToSql`, `OnApplicationQuit`).
30. **`MainMenuController2D.cs`** — управляет всеми экранами меню: главное меню, выбор сложности, интро с разлётом 4 Чубиков и авто-печатью пароля `********`, правила, пауза (`HidePauseMenu` не прячет активное окно диалога), победы/поражения и прокручиваемая таблица рекордов до 100 записей. Содержит константные пропорциональные якоря кнопок `MainMenuButtonLayout` и `ApplyFixedMainMenuButtonLayout()`.
31. **`HudController2D.cs`** — верхний HUD (шкала настроения с градиентом по цветам 4 Чубиков, таймер с обновлением раз в секунду без лишних перестроений Canvas, подсказки, прогресс `X/4`), режим фокуса для испытаний и плавные pop/flash-анимации.
32. **`PlayerMovement2D.cs`** — плавное top-down движение (`WASD` / стрелки) через `Rigidbody2D.linearVelocity` в `FixedUpdate` с интерполяцией, **плавным разгоном на `Shift`** (`sprintMultiplier = 1.65`), ограничением по границам карты и процедурной анимацией дыхания/шага.
33. **`CameraFollow2D.cs`** — плавное следование камеры (`SmoothDamp` в `LateUpdate`), синхронизированное с `Rigidbody2D.Interpolate`, с ограничением по границам мира и `SnapToTarget()` при рестарте.
34. **`ChubikNPC2D.cs`** — поведение каждого Чубика в мире: состояния `NotStarted → Active → Completed / Offended`, дистанция взаимодействия `[E]`, следование Плоба (`4.1f` без бабочки, `2.1f` с бабочкой), возврат на подиум (работает даже после `IsReadyForFinale`), уход при обиде, самовосстановление активного испытания, `try/catch`, а также `RestoreAsCompletedOnPodium()` / `RestoreAsOffended()` для загрузки из SQL.
35. **`ChubikChallenge2D.cs`** — 4 пространственных 2D-испытания:
    - **Плоб (`PlobWall`)** — монолиты-копии, отталкивание игрока к центру арены (чтобы не зажимало у края);
    - **Блим (`BlimGaze`)** — ритм-игра в стиле Friday Night Funkin’ (Object Pooling, случайные стрелки по сложности, отдельные реплики на попадание и промах);
    - **Нано (`NanoEscort` / `NanoRunAway`)** — сопровождение или догонялки со стрелкой-трекером;
    - **Дап (`DapHills`)** — холмы `holms.png` (Object Pooling, опускаются на `[E / Пробел]`, пропадают за кадром).
    Поддерживает точечную отмену `CancelChallengeFor(id)` и проверку активного испытания / холмов рядом.
36. **`ButterflyPickup2D.cs`** — бабочка для квеста Плоба: трепетание крыльев, подбор на `[E]` (с высшим приоритетом через `StoryController` и `try/catch`), плавное следование за игроком, передача Плобу (`DeliverTo`), `RestorePickedUp()` для загрузки из SQL и вызов `SaveProgressToSql()` после подбора.
37. **`MinimapController2D.cs`** — квадратная мини-карта в левом верхнем углу: проецирует мировые координаты игрока, подиума, 4 Чубиков и бабочки в точки UI (обновляет позицию только при сдвиге `> 0.25 px`).
38. **`ChubikAnimator2D.cs`** — процедурная 2D-анимация каждого Чубика: переключение грустного (`sad*`) ↔ радостного (`*Main`) спрайта, периодическое моргание, дыхание, наклон при шаге, реакции `TalkBounce`, `HappyPop`, `HurtShiver`.
39. **`ChubikiAudioManager2D.cs`** — процедурный аудиоменеджер без внешних `.wav`/`.mp3`: синтезирует клики, hover, голосовые блипы с разной высотой тона для каждого героя, подбор, попадания/промахи ритм-игры, аккорды победы/обиды и эмбиент-пэд. Переключение звука на `[M]`.
40. **`UiButtonFeel2D.cs`** — тактильный отклик кнопок (плавный hover/press scale + звуки на `unscaledDeltaTime`), «спит» в покое.
41. **`UiPanelTransition2D.cs`** — плавное появление панелей (fade + OutCubic scale на `unscaledDeltaTime`, работает даже на паузе при `timeScale = 0`).
42. **`UiMascotBounce2D.cs`** — покачивание и squash-stretch маскотов на экране победы.

### 3.6. Инструменты редактора — `UnityProject/Assets/Editor/` (4 файла, `#if UNITY_EDITOR`)

43. **`ChubikiSceneSetup.cs`** — программная сборка и стилизация всей Unity-сцены через меню `Tools → Chubiki Setup`: SDF 9-slice диалоговое окно (1620×380), 3 кнопки выбора, округлый шрифт `ChubikiRounded SDF`, градиент настроения, карточки `RulesPanel` и `TutorialPanel`, таблица рекордов на 100 строк, `ButterflyDot` на мини-карте, подгонка хитбоксов, константные кнопки `MainMenu` и скрытие стартовых панелей.
44. **`ChubikiBuildTools.cs`** — сборкаstandalone-билдов (`Tools → Chubiki Build → Build Linux x64 / Windows x64`) и headless точки входа для CLI.
45. **`UnityAutoSave.cs`** — автосохранение открытой сцены и ассетов каждые 5 минут и перед входом в Play Mode (`Tools → Chubiki AutoSave`).
46. **`UnityMcpBridge.cs`** — локальный HTTP-мост (`127.0.0.1:27182`) для связи Unity 6.7 Editor с MCP-инструментами.

---

## 4. Проверка соответствия ТЗ (`ТЗ_по_игре` R1–R10 и `INSTRUCTION.txt`)

### 4.1. Обязательные требования R1–R10

| Код | Требование ТЗ | Статус | Чем подтверждается / замечание |
|---|---|---|---|
| **R1** | Главное меню и игровой цикл до победы, поражения или выхода | **Выполнено** | В `ConsoleUI/Program.cs` (пункты 1–3, 0) и в `MainMenuController2D.cs` (`Play` / `Rules` / `Saves` / `Exit`, пауза `Esc`, экраны 5 концовок и возврат в меню). |
| **R2** | Проверка ввода (буквы, пустая строка, диапазон) | **Выполнено** | `InputValidator.cs` (`int.TryParse`, проверка `[min..max]`, непустое имя); в Unity — проверка пустого логина в `OnConfirmLoginClicked()` и валидация индексов в `SelectChoice()`. |
| **R3** | В `Main()` только цикл и вызовы, ≥5 методов с параметрами и `return` | **Выполнено** | `Program.Main()` содержит 4 вызова методов; в `Program.cs` >10 методов с параметрами и возвращаемыми значениями. |
| **R4** | Массив или `List` игровых объектов | **Выполнено** | `List<CharacterRole>`, `List<DialogueNode>`, `List<DialogueChoice>`, `List<GameRecord>`, `List<string>`. |
| **R5** | ≥3 своих классов с закрытыми полями, валидируемыми свойствами и конструкторами | **Выполнено** | `Player`, `CharacterRole`, `GameRecord`, `SeriousCharacter`, `ComicCharacter`, `UserAccount`, `GameSaveData` и др. |
| **R6** | Наследование и полиморфизм (`base` + 2 наследника + `override` в одном списке) | **Выполнено** | `CharacterRole` → `SeriousCharacter` и `ComicCharacter` с `override Greet()`, `ReactToChoice()`, `RunChallenge()`, хранятся вместе в `GameEngine.Chubiks` (`List<CharacterRole>`). |
| **R7** | `try/catch` в рискованных местах + своё исключение | **Выполнено** | `ChubikiGameException`; `try/catch` в `DialogueManager`, `RecordManager`, `SqliteDatabaseStore`, `Program`, `StoryController` (+ `ForceRecoverFromDialogueError`), `ChubikNPC2D`, `ButterflyPickup2D`, `ChubikChallenge2D`. |
| **R8** | Сохранение в файл, рекорды не пропадают после перезапуска, Топ-5+ | **Выполнено (с расширением)** | Двойное хранилище: **SQLite** (`Players`, `GameRecords`, `GameSaves`) + резервный `records.txt`; отображает до 100 записей с сортировкой. |
| **R9** | ≥2 уровней сложности, заметно меняют параметры | **Выполнено** | 3 уровня (`Easy`, `Medium`, `Hard`) в `DifficultySettings.cs`: разный старт настроения (65/55/45), терпение (5/4/3), множители штрафов (1.0/1.4/1.8), видимость подсказок и психология ответов (Easy grace / Hard backfire). |
| **R10** | Документы: ТЗ, CHANGELOG, таблица тестов (8+), README | **Частично** | См. список доработок ниже (`TESTS_Bulisheva.docx` пустой, остальные нужно актуализировать до v1.0). |

### 4.2. Раздел 8 `INSTRUCTION.txt` (SQL-регистрация + Unity 2D)
- **Выполнено:** интерфейсы `IPlayerRegistry` и `IRecordRepository`, `UserAccount` с `Id`/`Nickname`/`CreatedAt`/`IsExistingAccount`, связь `UserId` в `Player` и `GameRecord`, декоративный авто-пароль `********`, параметризованные SQL-запросы, сохранение и продолжение игры по одинаковому логину (включая кириллицу без учёта регистра), fallback на `records.txt`, 2D-версия в Unity 6.7 с Fungus/TMP, 4 испытаниями, обучением, `Shift`-разгоном и мини-картой.
- **Отклонение от строгого исходного ТЗ (согласовано в `INSTRUCTION.txt`):** вместо *«только консольная игра без графики и сети»* сделан гибрид: рабочее Pure C# консольное приложение **плюс** полноценная Unity 2D визуальная новелла с локальной SQLite БД.

### 4.3. Что осталось доделать перед финальной сдачей
1. **`TESTS_Bulisheva.docx` (критично для R10):** сейчас файл **0 байт** (пустой). Нужно внести таблицу минимум из 8–12 тест-кейсов (можно взять прямо из нашего прогона `VariationRunner`: меню, ввод, 3 сложности, ветки Плоба, бабочка, 5 концовок, SQL-сохранение/повторный вход по нику, спам кнопок, защита от софтлока).
2. **Актуализировать документы (R10):**
   - `TZ_Bulisheva.docx` — заполнить разделы 5.1–5.9 с учётом Unity 2D, 3 сложностей, 5 концовок и SQLite (`GameSaves`).
   - `CHANGELOG.txt` — сейчас записи только до `v0.12` (16.12.2026); добавить все изменения до `v1.0` (спрайты `sad`, рандом спавна, ветки диалогов, фикс багов, `Shift`, туториал, SQL-сохранения).
   - `README.txt` — описать актуальное управление (`WASD`, `Shift`, `[E]`, `↑/↓+Enter`, `[M]`, `[Esc]`), SQL-аккаунты и запуск Linux-билда / консоли.
3. **Совместимость `ChallengeManager.cs` с новыми ветками JSON в консоли:** в `01_plob.json`, `02_blim.json`, `03_nano.json`, `04_dap.json` используются триггеры `PlobFollow`, `PlobLeave`, `ChubikLeave`, а `ChallengeManager.Execute()` пока знает только `PlobWall`, `PlobCancelWall`, `BlimGaze`, `NanoEscort`, `NanoRunAway`, `DapHills`. При выборе этих реплик в консольной версии (`ConsoleUI`) выбросится `ChubikiGameException("Неизвестное испытание...")`. Стоит добавить их обработку в `ChallengeManager.cs` (и при желании подключить `TryResumeAccountSession` в `ConsoleUI/Program.cs`).
4. **Лимит времени на `Hard`:** в `INSTRUCTION.txt` указан `180s`, а в `DifficultySettings.cs` сейчас `timeLimitSeconds: null` (чтобы игрок не проигрывал по таймеру во время чтения диалогов). Нужно либо явно зафиксировать это в `TZ_Bulisheva.docx`, либо включить таймер.
5. **Имя папки при сдаче архива:** в ТЗ указан формат `Chubiki_Bulisheva/` (сейчас рабочая папка `chubikiElifBulisheva/`).

