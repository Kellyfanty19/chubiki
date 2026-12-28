#nullable enable
using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Результат попытки регистрации или входа игрока по логину и паролю.
    /// </summary>
    public readonly struct AuthResult
    {
        public bool Success { get; }
        public UserAccount? Account { get; }
        public string ErrorMessage { get; }

        private AuthResult(bool success, UserAccount? account, string errorMessage) =>
            (Success, Account, ErrorMessage) = (success, account, errorMessage);

        public static AuthResult Ok(UserAccount account) =>
            new(true, account ?? throw new ArgumentNullException(nameof(account)), string.Empty);

        public static AuthResult Fail(string errorMessage) =>
            new(false, null, string.IsNullOrWhiteSpace(errorMessage) ? "Ошибка авторизации." : errorMessage.Trim());
    }
}

