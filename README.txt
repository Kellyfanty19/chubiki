# Chubiki (Чубики) — Visual Novel (C# Core -> Unity 2D)

Автор: Булишева Элиф (ПО25-К)  
Стек: C# (.NET) -> Unity 2D + Fungus + Ink (Inky)

## Структура проекта (`Chubiki/`)
- `Models/` — 100% Pure C# модели данных и иерархия персонажей (`CharacterRole` -> `SeriousCharacter`, `ComicCharacter`, `Player`, `DialogueNode`, `DialogueChoice`, `DialogueScene`, `GameRecord`).
- `Systems/` — 100% Pure C# логика игры, переносимая в Unity без изменений (`GameEngine` с C#-событиями, `DialogueManager`, `MoodSystem`, `ChallengeManager`, `DifficultySettings`, `RecordManager`, `IChallengePrompt`).
- `Exceptions/` — `ChubikiGameException` для обработки ошибок чтения JSON и рекордов.
- `Data/Dialogues/` — 6 JSON-сценариев по сюжету `plot.txt` (`00_intro.json` .. `05_outro.json`).
- `UnityBridge/` — готовые `MonoBehaviour`-скрипты для 2D-сцены Unity (`StoryController`, `HudController2D`, `PlayerMovement2D`, `ChubikNPC2D`).
- `ConsoleUI/` — консольный прототип (`Program`, `ConsoleRenderer`, `InputValidator`) для проверки требований ТЗ R1–R9 в VS Code (.NET).

## Перенос в Unity Hub (2D)
1. Создайте 2D-проект в Unity Hub и импортируйте **Fungus** (и при желании **Ink**).
2. Скопируйте `Chubiki/Models/`, `Chubiki/Systems/`, `Chubiki/Exceptions/` в `Assets/Scripts/Core/`.
3. Скопируйте `Chubiki/UnityBridge/` в `Assets/Scripts/Unity/` (папку `ConsoleUI/` копировать **не нужно**).
4. Скопируйте `Chubiki/Data/Dialogues/` в `Assets/StreamingAssets/Dialogues/`.
5. Повесьте на объекты сцены:
   - `StoryController` и `HudController2D` — на менеджер сцены / Canvas (привяжите Mood Slider справа сверху, Hint Text слева сверху, Timer Text и Fungus `Flowchart`).
   - `PlayerMovement2D` — на 2D-персонажа игрока (с `Rigidbody2D`, `Gravity Scale = 0`, тег `"Player"`).
   - `ChubikNPC2D` — на 4 префаба Чубиков (`Plob`, `Blim`, `Nano`, `Dap`) с `Collider2D (Is Trigger = true)` и ссылкой на `registrationSpot`.
