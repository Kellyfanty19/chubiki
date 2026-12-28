# chubiki-novelliegame

«Чубики» (**Chubiki**) — короткая добрая 2D визуальная новелла с 4 пространственными мини-испытаниями на **C#** и **Unity 6.7**.

Вы — разработчик, с сайта которого разбежались все маскоты, которых вы зовёте «Чубиками». Ваша задача — войти в аккаунт администратора и найти их всех.

Вы ищете:
- **Плоба** (синего)
- **Блима** (розового)
- **Нано** (жёлтого)
- **Дапа** (оранжевого)

В ходе диалогов постарайтесь не расстраивать их, чтобы они не убежали! Всего в игре **5 концовок** (от `4/4` до `0/4`) и уровни сложности **Easy / Medium / Hard**. Верните компанию на подиум регистрации.

**Автор:** Kellyfanty19 (Булишева Элиф, ПО25-К)  
**Версия:** `v1.0`  
**Жанр:** Визуальная новелла с пространственными заданиями  
**Стек:** C# (.NET 10) · Unity 6.7 (`6000.7.0f1`) · Fungus · TextMeshPro · SQLite (`libsqlite3`) · Kenney Fantasy UI Borders

---

## Как запускать

### 1. Консольная версия (.NET)
```bash
dotnet run --project Chubiki/Chubiki.csproj -c Release
```
Или запустить готовый бинарник:
```bash
cd /ваш_путь/chubikiElifBulisheva
./Chubiki/bin/Release/net10.0/Chubiki
```

### 2. Unity 2D (основная и самая свежая версия)
1. Откройте папку `UnityProject/` в **Unity Hub** (`Unity 6000.7.0f1`).
2. Откройте сцену `Assets/Scenes/SampleScene.unity` и нажмите **Play**.

### 3. Готовый билд под Linux
```bash
./Builds/Chubiki_Linux/Chubiki.x86_64
```
> Чтобы пересобрать билд со свежими изменениями, в Unity выберите `Tools → Chubiki Build → Build Linux x64 (Chubiki)`.

---

## Управление

| Клавиша | Действие |
|---|---|
| `WASD` / `Стрелки` | Ходьба по карте и ввод стрелок в ритм-игре Блима |
| `Shift` *(удерживать)* | Плавный разгон (бег `×1.65` скорости) |
| `E` | Поговорить, поймать бабочку, опустить холм Дапа, завершить финал |
| `↑`/`↓` (`←`/`→`) + `Enter` | Выбор ответа в диалоге |
| `Пробел` / `Enter` | Допечатать текст, перейти далее, закрыть обучение или пропустить интро |
| `M` | Включить / выключить звук и музыку |
| `Esc` | Пауза и **настройки звука** (общий, голос «блюм», SFX, музыка) / закрыть обучение / назад |

---

## Уровни сложности

| Уровень | Старт настроения | Терпение | Штрафы | Особенность |
|---|---|---|---|---|
| **Easy** | `65` | `5` | `×1.0` | 50% шанс смягчения на резкий ответ; подсказки всегда видны |
| **Medium** | `55` | `4` | `×1.4` | Сбалансированные последствия выборов |
| **Hard** | `45` | `3` | `×1.8` | 50% шанс сомнения даже на добрый ответ; подсказки скрываются ниже `45` |

---

## База данных (`db.sql`, SQLite)

Игра автоматически создаёт и подключает локальную базу **SQLite** (`chubiki.db`) через встроенную библиотеку `libsqlite3`:
- **Консольная версия:** `Chubiki/bin/Release/net10.0/Data/chubiki.db` (рядом с бинарником, в папке `Data/`)
- **Unity 2D (Linux):** `~/.config/unity3d/DefaultCompany/Chubiki/chubiki.db` (`Application.persistentDataPath/chubiki.db`)

В базе **5 таблиц** и **3 индекса**:
1. **`Players`** — аккаунты игроков (логин без учёта регистра кириллицы/латиницы + **`PasswordHash` SHA-256**). В Unity работают вкладки **«Вход» / «Регистрация»** и глазик пароля; в консоли — **«1. Вход / 2. Регистрация / 3. Гость / 0. Выход»**.
2. **`GameSessions`** — история всех партий (`StartedAt`, `EndedAt`, `Score`, результат **`win` / `lose` / `quit`**) и «Моя статистика».
3. **`GameRecords`** — таблица рекордов (до 100 записей, `JOIN Players` + **`GROUP BY p.Id`** — по 1 лучшему результату на игрока).
4. **`GameSaves`** — 1 слот сохранения незавершённой партии на игрока (upsert и выбор **«Продолжить / Новая игра»** при входе).
5. **`GameContent`** — игровой контент (12 записей: 4 Чубика с колонкой **`RoleType = 'Serious' / 'Comic'`** + 8 подсказок), загружается из БД при старте.

Создать базу, все 5 таблиц, индексы и начальный контент с нуля вручную:
```bash
sqlite3 chubiki.db < db.sql
```

---

## Структура репозитория

```text
chubikiElifBulisheva/
├── Chubiki/
│   ├── Models/               # Pure C# модели (Player, CharacterRole -> SeriousCharacter/ComicCharacter, AuthResult, PlayerStats, GameContentItem, GameSaveData и др.)
│   ├── Systems/              # Pure C# логика (GameEngine, SqliteDatabaseStore, DialogueManager, RecordManager, ChallengeManager и др.)
│   ├── Exceptions/           # ChubikiGameException
│   ├── Data/Dialogues/       # 7 JSON-сценариев (00_intro..05_outro + 01_plob_help)
│   ├── ConsoleUI/            # Консольная версия (Program, ConsoleRenderer, InputValidator)
│   └── UnityBridge/          # 14 MonoBehaviour-скриптов для Unity 2D
├── UnityProject/
│   ├── Assets/
│   │   ├── Art/              # Спрайты, бабочка, стрелки, холмы, округлый шрифт, UI-рамки Kenney
│   │   ├── Resources/        # Озвучка Чубиков (blum1–6.ogg) и спрайты игрока (playerstand/playergo)
│   │   ├── Editor/           # ChubikiSceneSetup, ChubikiBuildTools, ChubikiPlayerSpriteImporter, UnityAutoSave
│   │   ├── Scenes/           # SampleScene.unity
│   │   ├── Scripts/          # Зеркало Core/ и Unity/ для сборки в Unity
│   │   └── StreamingAssets/  # Копии JSON-диалогов
├── db.sql                    # SQL-скрипт создания 5 таблиц, 3 индексов и 12 записей GameContent с нуля
├── CHANGELOG.txt             # Журнал изменений по версиям (v0.1–v1.0)
├── TZ_Bulisheva.docx         # Техническое задание (OOXML Word, разделы 5.1–5.11 + PNG ER-диаграмма)
├── TESTS_Bulisheva.docx      # Таблица тестов (OOXML Word, 15 тест-кейсов)
├── README.md                 # Оформленная документация для GitHub
└── GUIDE_CSHARP_SQL_TZ.md    # Подробный разбор всех C#-файлов и SQLite
```

---
