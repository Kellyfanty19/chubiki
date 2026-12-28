using System;
using System.Collections.Generic;
using System.IO;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.ConsoleUI
{
    /// <summary>
    /// Console UI renderer (HUD, colored speakers, records, challenges).
    /// Excluded when exporting to Unity 2D (replaced by UnityBridge/).
    /// </summary>
    public class ConsoleRenderer : IChallengePrompt
    {
        private const int HudWidth = 78;

        public void ShowSplashScreen()
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("==============================================================================");
            Console.WriteLine("                         Ч У Б И К И  (CHUBIKI)                               ");
            Console.WriteLine("               Визуальная новелла в белом пространстве                        ");
            Console.WriteLine("==============================================================================");
            Console.ResetColor();
            Console.WriteLine("  Автор: Булишева Элиф (ПО25-К) | Версия: v1.0 | C# Core + Unity 2D");
            Console.WriteLine("  Собери всех 4 Чубиков (Плоб, Блим, Нано, Дап) обратно к регистрации!");
            Console.WriteLine();
        }

        public void ShowMainMenu()
        {
            Console.WriteLine("--- ГЛАВНОЕ МЕНЮ ---");
            Console.WriteLine("  1. Новая игра");
            Console.WriteLine("  2. Правила игры");
            Console.WriteLine("  3. Таблица рекордов (SQLite GROUP BY / records.txt)");
            Console.WriteLine("  4. Моя статистика (SQLite)");
            Console.WriteLine("  0. Выход");
            Console.WriteLine();
        }

        public void ShowRules()
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("=== ПРАВИЛА ИГРЫ «ЧУБИКИ» ===");
            Console.ResetColor();
            Console.WriteLine("1. Из-за сбоя при регистрации 4 Чубика разбежались по белому пространству.");
            Console.WriteLine("2. Твоя цель — найти Плоба (синий), Блима (розовый), Нано (жёлтый) и Дапа (оранжевый).");
            Console.WriteLine("3. Следи за Настроением (0..100, справа сверху): при 0 Чубик обижается и уходит.");
            Console.WriteLine("4. Есть 3 сложности: Easy (65, пощада 50%), Medium (55, x1.4) и Hard (45, x1.8, 50% сомнения).");
            Console.WriteLine("5. Концовка зависит от состава (4/4, 3/4, 2/4, 1/4 «Любимчик!» или 0/4 поражение).");
            Console.WriteLine("6. Прогресс автоматически сохраняется в SQLite по нику — введи 0 для выхода с сохранением.");
            InputValidator.WaitForContinue();
        }

        public void ShowPlayerStats(PlayerStats? stats, bool isGuest, string? dbTip)
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("=== МОЯ СТАТИСТИКА (SQLite GameSessions) ===");
            Console.ResetColor();

            if (isGuest)
            {
                Console.WriteLine("В режиме гостя личная статистика не сохраняется.");
                Console.WriteLine("Выйдите и войдите в аккаунт (или зарегистрируйтесь), чтобы отслеживать партии!");
            }
            else if (stats is null)
            {
                Console.WriteLine("Не удалось загрузить статистику из базы данных.");
            }
            else
            {
                Console.WriteLine($"  Игрок:           {stats.Nickname}");
                Console.WriteLine($"  Всего партий:    {stats.TotalSessions}");
                Console.WriteLine($"  Побед (win):     {stats.Wins}");
                Console.WriteLine($"  Поражений (lose):{stats.Losses}");
                Console.WriteLine($"  Выходов (quit):  {stats.Quits}");
                Console.WriteLine($"  Лучший результат:{stats.BestFoundCount}/4 Чубиков | настроение до {stats.BestMood}");
                Console.WriteLine($"  Лучшее время:    {(stats.BestWinTimeSeconds.HasValue ? TimeFormatter.FormatDuration(stats.BestWinTimeSeconds.Value) : "—")}");
                Console.WriteLine($"  Последняя игра:  {(stats.LastPlayedAt.HasValue ? stats.LastPlayedAt.Value.ToString("dd.MM.yyyy HH:mm") : "—")}");
            }

            if (!string.IsNullOrWhiteSpace(dbTip))
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"\n  [Совет из БД GameContent]: {dbTip}");
                Console.ResetColor();
            }

            InputValidator.WaitForContinue();
        }

        public void ShowRecords(IReadOnlyList<GameRecord> records)
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("=== ТАБЛИЦА РЕКОРДОВ (ДО 15 ЛУЧШИХ ИЗ SQLite) ===");
            Console.ResetColor();

            if (records.Count == 0)
            {
                Console.WriteLine("Пока нет сохранённых прохождений. Стань первым!");
            }
            else
            {
                int showCount = Math.Min(records.Count, 15);
                Console.WriteLine($"{"#",-3} {"Игрок",-14} {"Собр.",-6} {"Время",-9} {"Настр.",-7} {"Сложность",-9} {"Концовка"}");
                Console.WriteLine(new string('-', 78));

                for (int i = 0; i < showCount; i++)
                {
                    GameRecord r = records[i];
                    Console.WriteLine(
                        $"{i + 1,-3} {r.PlayerName,-14} {r.FoundCount}/4   {TimeFormatter.FormatDuration(r.TimeSeconds),-9} {r.FinalMood,-7} {r.Difficulty,-9} {r.EndingTitle}");
                }
            }

            InputValidator.WaitForContinue();
        }

        public void RenderHud(GameEngine engine, string? hint)
        {
            string leftText = engine.ShouldShowHint() && !string.IsNullOrWhiteSpace(hint)
                ? $"Подсказка: {hint}"
                : "Подсказка: [скрыта]";

            string timerPart = engine.Difficulty.TimeLimitSeconds.HasValue
                ? $"{engine.ElapsedSeconds:F0}/{engine.Difficulty.TimeLimitSeconds}с"
                : $"{engine.ElapsedSeconds:F0}с";

            string rightText = $"Настроение: {engine.Player.Mood}/100 ({engine.GetCurrentMoodLabel()}) | {timerPart}";

            Console.WriteLine(new string('=', HudWidth));
            if (leftText.Length + rightText.Length + 2 <= HudWidth)
            {
                int padding = HudWidth - leftText.Length - rightText.Length;
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.Write(leftText);
                Console.Write(new string(' ', padding));
                Console.ForegroundColor = GetMoodColor(engine.Player.Mood);
                Console.WriteLine(rightText);
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.WriteLine(leftText);
                Console.ForegroundColor = GetMoodColor(engine.Player.Mood);
                Console.WriteLine(rightText.PadLeft(HudWidth));
            }

            Console.ResetColor();
            Console.WriteLine($"Найдено Чубиков: {engine.Player.FoundCount}/{engine.Chubiks.Count} | Игрок: {engine.Player.Name} | Режим: {engine.Difficulty.DisplayName}");
            Console.WriteLine(new string('-', HudWidth));
        }

        public void RenderDialogueNode(GameEngine engine, DialogueNode node)
        {
            TryClear();
            RenderHud(engine, node.Hint);
            Console.WriteLine();

            Console.ForegroundColor = GetSpeakerColor(node.Speaker);
            Console.WriteLine($"[{GetSpeakerDisplayName(node.Speaker)}]:");
            Console.ResetColor();
            Console.WriteLine($"  {node.Text}");
            Console.WriteLine();

            if (node.HasChoices)
            {
                for (int i = 0; i < node.Choices.Count; i++)
                {
                    Console.WriteLine($"  {i + 1}. {node.Choices[i].Text}");
                }

                Console.WriteLine();
            }
        }

        public void RenderCharacterMap(GameEngine engine)
        {
            TryClear();
            RenderHud(engine, "Выбери, какого Чубика искать следующим.");
            Console.WriteLine();
            Console.WriteLine("Белое пространство — кого пойдём искать?");
            Console.WriteLine();

            for (int i = 0; i < engine.Chubiks.Count; i++)
            {
                CharacterRole chubik = engine.Chubiks[i];
                Console.ForegroundColor = chubik.IsResolved ? ConsoleColor.DarkGray : GetSpeakerColor(chubik.Name);
                string status = chubik.IsFound ? "[НАЙДЕН]" : chubik.IsOffended ? "[УШЁЛ]" : "[ИЩЕМ]";
                Console.WriteLine($"  {i + 1}. {status} {chubik.Greet()}");
            }

            Console.ResetColor();
            Console.WriteLine("  0. Выйти в главное меню");
            Console.WriteLine();
        }

        public void ShowMoodDelta(int actualDelta)
        {
            if (actualDelta == 0)
            {
                return;
            }

            Console.ForegroundColor = actualDelta > 0 ? ConsoleColor.Green : ConsoleColor.Red;
            string sign = actualDelta > 0 ? "+" : string.Empty;
            Console.WriteLine($"  [Настроение: {sign}{actualDelta}]");
            Console.ResetColor();
        }

        public void ShowVictoryScreen(GameRecord record, IReadOnlyList<GameRecord> topRecords)
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("==============================================================================");
            Console.WriteLine("                       П О Б Е Д А !  В С Е  В  С Б О Р Е !                   ");
            Console.WriteLine("==============================================================================");
            Console.ResetColor();
            Console.WriteLine($"Игрок: {record.PlayerName}");
            Console.WriteLine($"Время прохождения: {record.TimeSeconds:F1} сек.");
            Console.WriteLine($"Итоговое настроение: {record.FinalMood}/100");
            Console.WriteLine($"Сложность: {record.Difficulty}");
            Console.WriteLine();
            Console.WriteLine("--- ЛУЧШИЕ РЕКОРДЫ ---");

            int showCount = Math.Min(topRecords.Count, 10);
            for (int i = 0; i < showCount; i++)
            {
                GameRecord r = topRecords[i];
                Console.WriteLine($"  {i + 1}. {r.PlayerName} ({r.FoundCount}/4) — {TimeFormatter.FormatDuration(r.TimeSeconds)} | {r.EndingTitle} | {r.Difficulty}");
            }

            InputValidator.WaitForContinue();
        }

        public void ShowDefeatScreen(string reason, GameEngine engine)
        {
            TryClear();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("==============================================================================");
            Console.WriteLine("                            И Г Р А  О К О Н Ч Е Н А                          ");
            Console.WriteLine("==============================================================================");
            Console.ResetColor();
            Console.WriteLine($"Причина: {reason}");
            Console.WriteLine($"Найдено Чубиков: {engine.Player.FoundCount}/{engine.Chubiks.Count}");
            Console.WriteLine($"Прошедшее время: {engine.ElapsedSeconds:F1} сек.");
            InputValidator.WaitForContinue();
        }

        public void ShowError(string message)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n[ОШИБКА]: {message}");
            Console.ResetColor();
            InputValidator.WaitForContinue();
        }

        public void ShowChallengeBanner(string title, string description)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine($"*** {title} ***");
            Console.ResetColor();
            Console.WriteLine(description);
            Console.WriteLine();
        }

        public void ShowChallengeMessage(string message, string? hint = null)
        {
            Console.WriteLine($"  > {message}");
            if (!string.IsNullOrWhiteSpace(hint))
            {
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.WriteLine($"    [Подсказка]: {hint}");
                Console.ResetColor();
            }
        }

        public int AskChallengeOption(string prompt, IReadOnlyList<string> options)
        {
            Console.WriteLine();
            for (int i = 0; i < options.Count; i++)
            {
                Console.WriteLine($"  {i + 1}. {options[i]}");
            }

            return InputValidator.ReadIntInRange(prompt, 1, options.Count) - 1;
        }

        private static ConsoleColor GetSpeakerColor(string speaker) =>
            speaker.ToLowerInvariant() switch
            {
                "plob" => ConsoleColor.Blue,
                "blim" => ConsoleColor.Magenta,
                "nano" => ConsoleColor.Yellow,
                "dap" => ConsoleColor.DarkYellow,
                "player" => ConsoleColor.Cyan,
                _ => ConsoleColor.Gray
            };

        private static string GetSpeakerDisplayName(string speaker) =>
            speaker.ToLowerInvariant() switch
            {
                "plob" => "Плоб",
                "blim" => "Блим",
                "nano" => "Нано",
                "dap" => "Дап",
                "player" => "Ты",
                "narrator" => "Рассказчик",
                _ => speaker
            };

        private static ConsoleColor GetMoodColor(int mood) =>
            mood switch
            {
                >= 60 => ConsoleColor.Green,
                >= 30 => ConsoleColor.Yellow,
                _ => ConsoleColor.Red
            };

        private static void TryClear()
        {
            try
            {
                if (!Console.IsOutputRedirected)
                {
                    Console.Clear();
                }
            }
            catch (IOException)
            {
                // Ignore clear failures in non-interactive terminals.
            }
        }
    }
}

