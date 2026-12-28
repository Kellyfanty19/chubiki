using System;

namespace Chubiki.ConsoleUI
{
    /// <summary>
    /// Validates console input using int.TryParse, range checks, and non-empty string checks (R2).
    /// </summary>
    public static class InputValidator
    {
        public static int ReadIntInRange(string prompt, int min, int max)
        {
            while (true)
            {
                Console.Write($"{prompt} ({min}..{max}): ");
                string? raw = Console.ReadLine();

                if (int.TryParse(raw?.Trim(), out int value) && value >= min && value <= max)
                {
                    return value;
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"Ошибка ввода: введите целое число от {min} до {max}.");
                Console.ResetColor();
            }
        }

        public static string ReadNonEmptyString(string prompt)
        {
            while (true)
            {
                Console.Write($"{prompt}: ");
                string? raw = Console.ReadLine();

                if (!string.IsNullOrWhiteSpace(raw))
                {
                    return raw.Trim();
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Ошибка ввода: значение не может быть пустым.");
                Console.ResetColor();
            }
        }

        /// <summary>Читает пароль со звёздочками (*) в интерактивной консоли или обычной строкой при перенаправлении ввода.</summary>
        public static string ReadPasswordMasked(string prompt)
        {
            Console.Write($"{prompt}: ");
            if (Console.IsInputRedirected)
            {
                return Console.ReadLine() ?? string.Empty;
            }

            var sb = new System.Text.StringBuilder();
            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return sb.ToString();
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    if (sb.Length > 0)
                    {
                        sb.Length--;
                        Console.Write("\b \b");
                    }
                    continue;
                }

                if (!char.IsControl(key.KeyChar))
                {
                    sb.Append(key.KeyChar);
                    Console.Write('*');
                }
            }
        }

        public static void WaitForContinue(string message = "Нажмите Enter, чтобы продолжить...")
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"\n{message}");
            Console.ResetColor();
            Console.ReadLine();
        }
    }
}

