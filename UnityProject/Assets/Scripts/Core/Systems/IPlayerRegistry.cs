using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Abstraction for SQL / backend nickname registration (INSTRUCTION.txt Section 8).
    /// </summary>
    public interface IPlayerRegistry
    {
        UserAccount RegisterOrGetByNickname(string nickname);
        int GetRegisteredPlayerCount();
    }
}

