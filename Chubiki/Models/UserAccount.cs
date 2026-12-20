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
        public string Nickname { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        public UserAccount(int id, string nickname, DateTime createdAt)
        {
            Id = id;
            Nickname = string.IsNullOrWhiteSpace(nickname) ? "Игрок" : nickname.Trim();
            CreatedAt = createdAt;
        }
    }
}

