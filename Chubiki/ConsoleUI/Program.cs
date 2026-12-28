using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chubiki.Exceptions;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.ConsoleUI
{
    /// <summary>
    /// Console entry point (R1, R3): Main() contains ONLY method calls; core logic lives in GameEngine.
    /// </summary>
    public class Program
    {
        public static void Main()
        {
            ConfigureConsoleEncoding();
            GameEngine engine = CreateGameEngine();
            ConsoleRenderer renderer = new();
            RunMainMenuLoop(engine, renderer);
        }

        private static void ConfigureConsoleEncoding()
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;
        }

        private static GameEngine CreateGameEngine()
        {
            string baseDir = AppContext.BaseDirectory;
            string dialoguesDir = Path.Combine(baseDir, "Data", "Dialogues");
            string recordsPath = Path.Combine(baseDir, "Data", "records.txt");
            return new GameEngine(dialoguesDir, recordsPath);
        }

        private static bool RunMainMenuLoop(GameEngine engine, ConsoleRenderer renderer)
        {
            bool dbOnline = engine.TestDatabaseConnection();
            if (!dbOnline)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("База данных SQLite недоступна — игра продолжится в режиме гостя без сохранения.");
                Console.ResetColor();
            }

            UserAccount? account = dbOnline ? RunAuthMenu(engine, renderer) : new UserAccount(0, "Гость", DateTime.Now);
            if (account is null)
            {
                Console.WriteLine("\nДо встречи в белом пространстве Чубиков!");
                return false;
            }

            bool keepRunning = true;
            while (keepRunning)
            {
                renderer.ShowSplashScreen();
                Console.WriteLine($"  Текущий игрок: {account.Nickname}{(account.Id > 0 ? " (SQLite)" : " (Гость — без сохранения)")}");
                renderer.ShowMainMenu();

                int menuChoice = InputValidator.ReadIntInRange("Выберите пункт меню", 0, 4);
                keepRunning = HandleMenuSelection(menuChoice, engine, renderer, account);
            }

            return true;
        }

        /// <summary>Стартовый экран авторизации по ТЗ: Вход / Регистрация / Гость / Выход.</summary>
        private static UserAccount? RunAuthMenu(GameEngine engine, ConsoleRenderer renderer)
        {
            while (true)
            {
                renderer.ShowSplashScreen();
                Console.WriteLine("  1. Вход");
                Console.WriteLine("  2. Регистрация");
                Console.WriteLine("  3. Войти как гость (без сохранения)");
                Console.WriteLine("  0. Выход\n");

                int choice = InputValidator.ReadIntInRange("Авторизация", 0, 3);
                switch (choice)
                {
                    case 0:
                        return null;
                    case 3:
                        return new UserAccount(0, "Гость", DateTime.Now);
                    case 1:
                    {
                        string login = InputValidator.ReadNonEmptyString("\nЛогин");
                        string pass = InputValidator.ReadPasswordMasked("Пароль");
                        AuthResult res = engine.LoginAccount(login, pass);
                        if (res.Success && res.Account is not null)
                        {
                            Console.WriteLine($"\nДобро пожаловать обратно, {res.Account.Nickname}!");
                            return res.Account;
                        }
                        renderer.ShowError(res.ErrorMessage);
                        break;
                    }
                    case 2:
                    {
                        string login = InputValidator.ReadNonEmptyString("\nНовый логин (3–20 символов, без пробелов)");
                        string pass = InputValidator.ReadPasswordMasked("Пароль (мин. 4 символа)");
                        string confirm = InputValidator.ReadPasswordMasked("Повторите пароль");
                        if (!string.Equals(pass, confirm, StringComparison.Ordinal))
                        {
                            renderer.ShowError("Пароли не совпадают.");
                            break;
                        }
                        AuthResult res = engine.RegisterAccount(login, pass);
                        if (res.Success && res.Account is not null)
                        {
                            Console.WriteLine($"\nАккаунт «{res.Account.Nickname}» успешно зарегистрирован!");
                            return res.Account;
                        }
                        renderer.ShowError(res.ErrorMessage);
                        break;
                    }
                }
            }
        }

        private static bool HandleMenuSelection(int menuChoice, GameEngine engine, ConsoleRenderer renderer, UserAccount account)
        {
            switch (menuChoice)
            {
                case 1:
                    RunGameSession(engine, renderer, account);
                    return true;
                case 2:
                    renderer.ShowRules();
                    return true;
                case 3:
                    ShowRecordsSafe(engine, renderer);
                    return true;
                case 4:
                    renderer.ShowPlayerStats(
                        account.Id > 0 ? engine.GetPlayerStats(account.Id) : null,
                        account.Id <= 0,
                        engine.GetRandomDatabaseTip());
                    return true;
                default:
                    Console.WriteLine("\nДо встречи в белом пространстве Чубиков!");
                    return false;
            }
        }

        private static DifficultyLevel SelectDifficulty()
        {
            Console.WriteLine("\nВыберите уровень сложности:");
            Console.WriteLine("  1. Лёгкий (Easy) — мягкие уговоры 50/50 на резкие ответы, настроение 65");
            Console.WriteLine("  2. Средний (Medium) — отрицательные ответы всегда дают отпор, настроение 55");
            Console.WriteLine("  3. Сложный (Hard) — сложная психология (50% уговоры и на добрые ответы), штрафы х1.8, настроение 45");
            return InputValidator.ReadIntInRange("Сложность", 1, 3) switch
            {
                2 => DifficultyLevel.Medium,
                3 => DifficultyLevel.Hard,
                _ => DifficultyLevel.Easy
            };
        }

        private static bool RunGameSession(GameEngine engine, ConsoleRenderer renderer, UserAccount account)
        {
            try
            {
                GameSaveData? existingSave = account.Id > 0 ? engine.PeekSavedGame(account.Id) : null;
                bool startResumed = false;
                if (existingSave is not null)
                {
                    int found = 0;
                    foreach (var st in existingSave.Chubiks.Values) if (st.IsFound) found++;
                    Console.WriteLine($"\nНайдено сохранение от {existingSave.SavedAt:dd.MM.yyyy HH:mm} ({found}/4 Чубиков).");
                    Console.WriteLine("  1. Продолжить сохранение");
                    Console.WriteLine("  2. Начать новую партию");
                    startResumed = InputValidator.ReadIntInRange("Выбор", 1, 2) == 1;
                }

                if (startResumed && engine.TryResumeAccount(account) is not null)
                {
                    Console.WriteLine($"\nС возвращением, {engine.Player.Name}! Прогресс загружен из SQLite ({engine.FoundCount}/4).");
                    InputValidator.WaitForContinue();
                }
                else
                {
                    DifficultyLevel difficulty = SelectDifficulty();
                    engine.StartNewSessionForAccount(account, difficulty);
                    engine.SaveProgressToSql();
                    PlayDialogueScene(engine, renderer, "00_intro.json", activeCharacter: null);
                }

                while (!engine.IsVictory && !engine.IsDefeat)
                {
                    CharacterRole? chosen = SelectNextChubik(engine, renderer);
                    if (chosen is null)
                    {
                        engine.QuitSession();
                        return false;
                    }

                    HandleCharacterEncounter(engine, renderer, chosen);
                }

                return FinishSession(engine, renderer);
            }
            catch (ChubikiGameException ex)
            {
                engine.StopSession();
                renderer.ShowError(ex.Message);
                return false;
            }
        }

        private static CharacterRole? SelectNextChubik(GameEngine engine, ConsoleRenderer renderer)
        {
            while (true)
            {
                renderer.RenderCharacterMap(engine);
                int choice = InputValidator.ReadIntInRange("Кого искать", 0, engine.Chubiks.Count);

                if (choice == 0)
                {
                    return null;
                }

                CharacterRole selected = engine.Chubiks[choice - 1];
                if (!selected.IsResolved)
                {
                    return selected;
                }

                if (selected.IsOffended)
                {
                    Console.WriteLine($"\n{selected.Name} обиделся и ушёл навсегда! Выберите другого Чубика.");
                }
                else
                {
                    Console.WriteLine($"\n{selected.Name} уже вернулся на своё место! Выберите другого Чубика.");
                }

                InputValidator.WaitForContinue();
            }
        }

        private static bool HandleCharacterEncounter(
            GameEngine engine,
            ConsoleRenderer renderer,
            CharacterRole character)
        {
            bool completed = PlayDialogueScene(engine, renderer, character.DialogueFile, character);

            if (character.IsOffended)
            {
                if (!engine.IsDefeat) engine.SaveProgressToSql();
                Console.WriteLine($"\n  {character.Name} обиделся и ушёл...");
                InputValidator.WaitForContinue();
                return false;
            }

            if (completed && !engine.IsDefeat)
            {
                engine.MarkCharacterFound(character);
                engine.SaveProgressToSql();
                return true;
            }

            return false;
        }

        private static bool PlayDialogueScene(
            GameEngine engine,
            ConsoleRenderer renderer,
            string sceneFileName,
            CharacterRole? activeCharacter)
        {
            engine.SetActiveChubik(activeCharacter);
            DialogueNode? node = engine.DialogueManager.LoadScene(sceneFileName);

            while (node is not null && !engine.IsDefeat)
            {
                if (node.MoodDelta != 0)
                {
                    engine.ApplyMoodChange(node.MoodDelta);
                }

                renderer.RenderDialogueNode(engine, node);

                if (node.HasChoices)
                {
                    int choiceIndex = InputValidator.ReadIntInRange("Ваш ответ", 1, node.Choices.Count) - 1;
                    var (nextNode, choice, actualDelta, triggerChallenge, psychologyNote) =
                        engine.ResolveDialogueChoice(choiceIndex);

                    if (!string.IsNullOrWhiteSpace(psychologyNote))
                    {
                        Console.WriteLine($"  [{psychologyNote}]");
                    }

                    if (actualDelta != 0)
                    {
                        renderer.ShowMoodDelta(actualDelta);
                    }

                    if (activeCharacter is not null)
                    {
                        Console.WriteLine($"  {activeCharacter.ReactToChoice(choiceIndex)}");
                    }

                    if (engine.IsDefeat)
                    {
                        engine.SetActiveChubik(null);
                        return false;
                    }

                    if (triggerChallenge && !string.IsNullOrWhiteSpace(choice.TriggerChallengeId) && activeCharacter is not null)
                    {
                        bool passed = RunCharacterChallenge(engine, renderer, choice.TriggerChallengeId, activeCharacter);
                        if (!passed)
                        {
                            engine.SetActiveChubik(null);
                            return false;
                        }
                    }

                    node = nextNode;
                }
                else
                {
                    InputValidator.WaitForContinue();
                    node = engine.DialogueManager.AdvanceToNode(node.NextNodeId);
                }
            }

            bool result = !engine.IsDefeat;
            engine.SetActiveChubik(null);
            return result;
        }

        private static bool RunCharacterChallenge(
            GameEngine engine,
            ConsoleRenderer renderer,
            string challengeId,
            CharacterRole character)
        {
            if (challengeId is "PlobLeave" or "ChubikLeave")
            {
                engine.ForceOffendCharacter(character);
                return false;
            }

            ChallengeOutcome outcome = engine.ChallengeManager.Execute(
                challengeId,
                character,
                engine.Difficulty,
                renderer);

            int actualDelta = engine.ApplyMoodChange(outcome.MoodDelta);
            Console.WriteLine($"\n  {outcome.Summary}");
            renderer.ShowMoodDelta(actualDelta);
            InputValidator.WaitForContinue();

            return outcome.IsSuccess && !engine.IsDefeat;
        }

        private static bool FinishSession(GameEngine engine, ConsoleRenderer renderer)
        {
            if (engine.IsVictory)
            {
                if (engine.FoundCount >= 4)
                {
                    PlayDialogueScene(engine, renderer, "05_outro.json", activeCharacter: null);
                }

                var (endingTitle, endingDesc) = engine.GetEndingSummary();
                Console.WriteLine($"\n=== {endingTitle} ===\n{endingDesc}");
                GameRecord saved = engine.FinalizeVictoryRecord();
                List<GameRecord> topRecords = engine.LoadTopRecords();
                renderer.ShowVictoryScreen(saved, topRecords);
                return true;
            }

            try { engine.FinalizeDefeatRecord(); }
            catch (ChubikiGameException) { engine.StopSession(); }
            string reason = engine.GetDefeatReason() ?? "Неизвестная причина завершения.";
            renderer.ShowDefeatScreen(reason, engine);
            return false;
        }

        private static bool ShowRecordsSafe(GameEngine engine, ConsoleRenderer renderer)
        {
            try
            {
                List<GameRecord> records = engine.LoadTopRecords();
                renderer.ShowRecords(records);
                return true;
            }
            catch (ChubikiGameException ex)
            {
                renderer.ShowError(ex.Message);
                return false;
            }
        }
    }
}

