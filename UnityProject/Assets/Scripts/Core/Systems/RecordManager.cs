using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chubiki.Exceptions;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Persists and loads top-5 completion records in records.txt (R7, R8).
    /// Works identically with AppContext.BaseDirectory (.NET) and Application.persistentDataPath (Unity).
    /// </summary>
    public class RecordManager : IRecordRepository
    {
        private const int DefaultMaxRecords = 5;
        private readonly string _recordsFilePath;

        public RecordManager(string recordsFilePath) =>
            _recordsFilePath = recordsFilePath;

        public List<GameRecord> LoadTopRecords(int limit = DefaultMaxRecords)
        {
            int takeCount = limit <= 0 ? DefaultMaxRecords : limit;
            if (!File.Exists(_recordsFilePath))
            {
                return new List<GameRecord>();
            }

            try
            {
                var records = new List<GameRecord>();
                foreach (string rawLine in File.ReadAllLines(_recordsFilePath))
                {
                    if (!string.IsNullOrWhiteSpace(rawLine))
                    {
                        records.Add(GameRecord.Parse(rawLine));
                    }
                }

                return records
                    .OrderBy(r => r.TimeSeconds)
                    .ThenByDescending(r => r.FinalMood)
                    .Take(takeCount)
                    .ToList();
            }
            catch (ChubikiGameException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new ChubikiGameException("Не удалось прочитать файл рекордов.", _recordsFilePath, ex);
            }
        }

        public List<GameRecord> SaveRecord(GameRecord newRecord)
        {
            try
            {
                string? directory = Path.GetDirectoryName(_recordsFilePath);
                if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                List<GameRecord> records = SafeLoadExisting();
                records.Add(newRecord);

                List<GameRecord> topFive = records
                    .OrderBy(r => r.TimeSeconds)
                    .ThenByDescending(r => r.FinalMood)
                    .Take(DefaultMaxRecords)
                    .ToList();

                File.WriteAllLines(_recordsFilePath, topFive.Select(r => r.ToFileLine()));
                return topFive;
            }
            catch (IOException ex)
            {
                throw new ChubikiGameException("Не удалось сохранить рекорд в файл.", _recordsFilePath, ex);
            }
        }

        private List<GameRecord> SafeLoadExisting()
        {
            try
            {
                return LoadTopRecords();
            }
            catch (ChubikiGameException)
            {
                return new List<GameRecord>();
            }
        }
    }
}

