#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chubiki.Exceptions;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Резервное файловое хранилище таблицы рекордов (records.txt, до 100 записей).
    /// Используется как backup и fallback, если SQLite недоступна.
    /// Сортировка: больше собранных Чубиков → быстрее время → выше итоговое настроение.
    /// </summary>
    public class RecordManager : IRecordRepository
    {
        private const int DefaultMaxRecords = 100;
        private readonly string _recordsFilePath;

        public RecordManager(string recordsFilePath) => _recordsFilePath = recordsFilePath;

        /// <summary>Загружает до <paramref name="limit"/> лучших записей из файла.</summary>
        public List<GameRecord> LoadTopRecords(int limit = DefaultMaxRecords)
        {
            int take = limit <= 0 ? DefaultMaxRecords : limit;
            if (!File.Exists(_recordsFilePath)) return new List<GameRecord>();

            try
            {
                var records = File.ReadAllLines(_recordsFilePath)
                    .Where(line => !string.IsNullOrWhiteSpace(line))
                    .Select(GameRecord.Parse);
                return SortAndTake(records, take);
            }
            catch (ChubikiGameException) { throw; }
            catch (IOException ex)
            {
                throw new ChubikiGameException("Не удалось прочитать файл рекордов.", _recordsFilePath, ex);
            }
        }

        /// <summary>Добавляет запись, оставляет топ-100 лучших и перезаписывает records.txt.</summary>
        public List<GameRecord> SaveRecord(GameRecord newRecord)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_recordsFilePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

                List<GameRecord> records = SafeLoadExisting();
                records.Add(newRecord);
                List<GameRecord> top = SortAndTake(records, DefaultMaxRecords);

                File.WriteAllLines(_recordsFilePath, top.Select(r => r.ToFileLine()));
                return top;
            }
            catch (IOException ex)
            {
                throw new ChubikiGameException("Не удалось сохранить рекорд в файл.", _recordsFilePath, ex);
            }
        }

        private static List<GameRecord> SortAndTake(IEnumerable<GameRecord> source, int take) => source
            .OrderByDescending(r => r.FoundCount)
            .ThenBy(r => r.TimeSeconds)
            .ThenByDescending(r => r.FinalMood)
            .Take(take)
            .ToList();

        private List<GameRecord> SafeLoadExisting()
        {
            try { return LoadTopRecords(DefaultMaxRecords); }
            catch (ChubikiGameException) { return new List<GameRecord>(); }
        }
    }
}
