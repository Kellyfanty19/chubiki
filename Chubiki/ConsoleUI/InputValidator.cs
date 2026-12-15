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

        public static void WaitForContinue(string message = "Нажмите Enter, чтобы продолжить...")
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"\n{message}");
            Console.ResetColor();
            Console.ReadLine();
        }
    }
}

