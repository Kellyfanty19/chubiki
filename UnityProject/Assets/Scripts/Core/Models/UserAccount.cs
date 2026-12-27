using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Registered player account stored in SQLite Players table (no password hash required by design).
    /// </summary>
    [Serializable]
    public class UserAccount
    {
        public int Id { get; set; }
        public string Nickname { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsExistingAccount { get; set; }

        public UserAccount(int id, string nickname, DateTime createdAt, bool isExistingAccount = false) =>
            (Id, Nickname, CreatedAt, IsExistingAccount) =
                (id, string.IsNullOrWhiteSpace(nickname) ? "Игрок" : nickname.Trim(), createdAt, isExistingAccount);
    }
}

