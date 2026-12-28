using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Абстракция SQL-регистрации и входа игроков (логин + пароль SHA-256).
    /// </summary>
    public interface IPlayerRegistry
    {
        bool TestConnection();
        AuthResult Register(string nickname, string password);
        AuthResult Login(string nickname, string password);
        UserAccount RegisterOrGetByNickname(string nickname);
        int GetRegisteredPlayerCount();
    }
}

