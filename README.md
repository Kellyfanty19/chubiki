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
**Жанр:** Визуальная новелла с пространственными заданиями  
**Стек:** C# (.NET) · Unity 6.7 (`6000.7.0f1`) · Fungus · TextMeshPro · SQLite (`libsqlite3`) · Kenney Fantasy UI Borders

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
| `M` | Включить / выключить процедурный звук и музыку |
| `Esc` | Пауза / закрыть обучение / выйти назад |

---

## Уровни сложности

| Уровень | Старт настроения | Терпение | Штрафы | Особенность |
|---|---|---|---|---|
| **Easy** | `65` | `5` | `×1.0` | 50% шанс смягчения на резкий ответ; подсказки всегда видны |
| **Medium** | `55` | `4` | `×1.4` | Сбалансированные последствия выборов |
| **Hard** | `45` | `3` | `×1.8` | 50% шанс сомнения даже на добрый ответ; подсказки скрываются ниже `45` |

---

## База данных (`db.sql`)

Игра автоматически создаёт и подключает локальную базу **SQLite** (`chubiki.db`) через встроенную библиотеку `libsqlite3` (`~/.config/chubiki/chubiki.db` в консоли и `Application.persistentDataPath/chubiki.db` в Unity). Повторный ввод существующего логина возвращает в тот же аккаунт с сохранённым прогрессом (`GameSaves`) и рекордами (`GameRecords`).

Создать базу и все 3 таблицы (`Players`, `GameSaves`, `GameRecords`) с нуля вручную:
```bash
sqlite3 chubiki.db < db.sql
```

---

## Структура репозитория

```text
chubikiElifBulisheva/
├── Chubiki/
│   ├── Models/               # Pure C# модели, CharacterRole -> SeriousCharacter / ComicCharacter, GameSaveData
│   ├── Systems/              # Pure C# логика (GameEngine, SqliteDatabaseStore, DialogueManager, RecordManager и др.)
│   ├── Exceptions/           # ChubikiGameException
│   ├── Data/Dialogues/       # 7 JSON-сценариев (00_intro..05_outro + 01_plob_help)
│   ├── ConsoleUI/            # Консольная версия (Program, ConsoleRenderer, InputValidator)
│   └── UnityBridge/          # 14 MonoBehaviour-скриптов для Unity 2D
├── UnityProject/
│   ├── Assets/
│   │   ├── Art/              # Спрайты, бабочка, стрелки, холмы, округлый шрифт, UI-рамки Kenney
│   │   ├── Editor/           # ChubikiSceneSetup, ChubikiBuildTools, UnityAutoSave, UnityMcpBridge
│   │   ├── Scenes/           # SampleScene.unity
│   │   ├── Scripts/          # Зеркало Core/ и Unity/ для сборки в Unity
│   │   └── StreamingAssets/  # Копии JSON-диалогов
├── db.sql                    # SQL-скрипт создания базы и таблиц с нуля
├── CHANGELOG.txt             # Журнал изменений по версиям (до v0.8)
├── TZ_Bulisheva.docx         # Техническое задание (разделы 5.1–5.9)
├── TESTS_Bulisheva.docx      # Таблица тестов (12 кейсов)
├── README.txt                # Текстовая версия инструкции (по формату ТЗ)
├── README.md                 # Оформленная документация для GitHub
└── GUIDE_CSHARP_SQL_TZ.md    # Полный разбор всех 46 C#-файлов и SQLite
```

---