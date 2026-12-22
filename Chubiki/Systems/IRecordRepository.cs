using System.Collections.Generic;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Abstraction for storing and querying top playthrough records (SQLite or records.txt fallback).
    /// </summary>
    public interface IRecordRepository
    {
        List<GameRecord> SaveRecord(GameRecord newRecord);
        List<GameRecord> LoadTopRecords(int limit = 100);
    }
}

