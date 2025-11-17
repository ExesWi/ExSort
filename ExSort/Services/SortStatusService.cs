using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using ExSort.Models;

namespace ExSort.Services
{
    /// <summary>
    /// Сервис для работы со статусами накладных в sortstatus.config
    /// </summary>
    public static class SortStatusService
    {
        private static readonly object ArchiveLock = new object();
        private static readonly Mutex SaveMutex = new Mutex(false, @"Global\ExSortSortStatusMutex");

        private static string GetConfigPath()
        {
            return ConfigService.GetSortStatusConfigPath();
        }

        /// <summary>
        /// Загружает все записи статусов из файла
        /// </summary>
        public static List<SortStatusRecord> LoadAll()
        {
            string configPath = GetConfigPath();
            if (!File.Exists(configPath))
            {
                return new List<SortStatusRecord>();
            }

            const int maxAttempts = 5;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    using var fs = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(fs);
                    string json = reader.ReadToEnd();
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return new List<SortStatusRecord>();
                    }

                    var records = JsonSerializer.Deserialize<List<SortStatusRecord>>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return records ?? new List<SortStatusRecord>();
                }
                catch (IOException ioEx) when (IsSharingViolation(ioEx) && attempt < maxAttempts)
                {
                    System.Diagnostics.Debug.WriteLine($"[LoadAll] Sharing violation (attempt {attempt}/{maxAttempts}): {ioEx.Message}, HResult=0x{ioEx.HResult:X8}");
                    Thread.Sleep(100 * attempt);
                    continue;
                }
                catch (IOException ioEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[LoadAll] IOException (attempt {attempt}/{maxAttempts}): {ioEx.Message}, HResult=0x{ioEx.HResult:X8}");
                    if (attempt == maxAttempts)
                    {
                        System.Diagnostics.Debug.WriteLine($"[LoadAll] КРИТИЧЕСКАЯ ОШИБКА: Не удалось загрузить после {maxAttempts} попыток");
                        return new List<SortStatusRecord>();
                    }
                    Thread.Sleep(100 * attempt);
                    continue;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LoadAll] Error loading (attempt {attempt}/{maxAttempts}): {ex.GetType().Name}: {ex.Message}");
                    if (attempt == maxAttempts)
                    {
                        System.Diagnostics.Debug.WriteLine($"[LoadAll] КРИТИЧЕСКАЯ ОШИБКА: Не удалось загрузить после {maxAttempts} попыток");
                        return new List<SortStatusRecord>();
                    }
                    Thread.Sleep(100 * attempt);
                }
            }

            return new List<SortStatusRecord>();
        }

        /// <summary>
        /// Сохраняет все записи статусов в файл
        /// </summary>
        private static void SaveAll(List<SortStatusRecord> records)
        {
            string configPath = GetConfigPath();
            
            // Создаем директорию, если её нет
            string? directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
 
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
 
            string json = JsonSerializer.Serialize(records, options);
            string tempPath = configPath + ".tmp";
            string backupPath = configPath + ".bak";

            // Логируем, что именно сохраняем (первые несколько записей для отладки)
            if (records.Count > 0)
            {
                var firstFew = records.Take(3).ToList();
                foreach (var r in firstFew)
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] Сохраняем запись: ClientCode={r.ClientCode}, TotalLabels={r.TotalLabels}, ColdLabels={r.ColdLabels}");
                }
                if (records.Count > 3)
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] ... и еще {records.Count - 3} записей");
                }
            }

            const int maxAttempts = 5;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] Попытка {attempt}/{maxAttempts}: Запись во временный файл {tempPath}");
                    File.WriteAllText(tempPath, json, Encoding.UTF8);
 
                    if (File.Exists(configPath))
                    {
                        try
                        {
                            System.Diagnostics.Debug.WriteLine($"[SaveAll] Создание резервной копии: {backupPath}");
                            File.Copy(configPath, backupPath, true);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[SaveAll] Backup copy failed: {ex.Message}");
                        }

                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Замена файла: {configPath} (размер JSON: {json.Length} байт)");
                        File.Replace(tempPath, configPath, backupPath, true);
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Файл успешно заменен");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Файл не существует, создаем новый: {configPath}");
                        File.Move(tempPath, configPath);
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Новый файл создан");
                    }

                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }

                    // Принудительно обновляем файловый кеш для сетевых файлов
                    try
                    {
                        // Принудительно сбрасываем буферы файловой системы
                        using (var fs = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            // Читаем первый байт, чтобы принудительно обновить кеш
                            fs.ReadByte();
                            // Принудительно сбрасываем буферы
                            fs.Flush(true);
                        }
                        
                        // Дополнительная проверка: читаем файл полностью, чтобы убедиться, что он обновлен
                        System.Threading.Thread.Sleep(50);
                        var verifyContent = File.ReadAllText(configPath, Encoding.UTF8);
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Файл обновлен, размер: {verifyContent.Length} байт");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] Ошибка при обновлении кеша: {ex.Message}");
                    }

                    return;
                }
                catch (IOException ioEx) when (IsSharingViolation(ioEx) && attempt < maxAttempts)
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] Sharing violation (attempt {attempt}/{maxAttempts}): {ioEx.Message}, HResult=0x{ioEx.HResult:X8}");
                    Thread.Sleep(100 * attempt);
                }
                catch (IOException ioEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] IOException (attempt {attempt}/{maxAttempts}): {ioEx.Message}, HResult=0x{ioEx.HResult:X8}");
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch (Exception delEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[SaveAll] Error deleting temp file: {delEx.Message}");
                        }
                    }
                    if (attempt == maxAttempts)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] КРИТИЧЕСКАЯ ОШИБКА: Не удалось сохранить после {maxAttempts} попыток");
                        throw;
                    }
                    Thread.Sleep(100 * attempt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SaveAll] Error saving (attempt {attempt}/{maxAttempts}): {ex.GetType().Name}: {ex.Message}");
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch (Exception delEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[SaveAll] Error deleting temp file: {delEx.Message}");
                        }
                    }
                    if (attempt == maxAttempts)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveAll] КРИТИЧЕСКАЯ ОШИБКА: Не удалось сохранить после {maxAttempts} попыток");
                        throw;
                    }
                    Thread.Sleep(100 * attempt);
                }
            }
        }

        private static string BuildLookupKeyInternal(string? clientCode, string? sourcePath, string? sourceFile)
        {
            static string Normalize(string? value) =>
                string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpperInvariant();

            return $"{Normalize(clientCode)}|{Normalize(sourcePath)}|{Normalize(sourceFile)}";
        }

        internal static string BuildLookupKey(string? clientCode, string? sourcePath, string? sourceFile) =>
            BuildLookupKeyInternal(clientCode, sourcePath, sourceFile);

        /// <summary>
        /// Возвращает словарь всех записей, проиндексированных по ключу (код клиента + путь + файл)
        /// </summary>
        public static IReadOnlyDictionary<string, SortStatusRecord> GetStatusLookup()
        {
            var records = LoadAll();
            var lookup = new Dictionary<string, SortStatusRecord>(records.Count);

            foreach (var record in records)
            {
                var key = BuildLookupKeyInternal(record.ClientCode, record.SourcePath, record.SourceFile);
                lookup[key] = record;
            }

            return lookup;
        }

        /// <summary>
        /// Получает статус накладной по её уникальному идентификатору
        /// </summary>
        /// <param name="clientCode">Код клиента</param>
        /// <param name="sourcePath">Путь к файлу</param>
        /// <param name="sourceFile">Имя файла</param>
        /// <returns>0 = "Склад", 1 = "Сортировка", 2 = "Отгружен", или null если не найдено</returns>
        public static int? GetStatus(string clientCode, string sourcePath, string sourceFile)
        {
            var lookup = GetStatusLookup();
            var key = BuildLookupKeyInternal(clientCode, sourcePath, sourceFile);
            return lookup.TryGetValue(key, out var record) ? record.Status : (int?)null;
        }

        /// <summary>
        /// Возвращает запись статуса по ключевым полям, если она существует
        /// Метод принудительно загружает свежие данные из файла, а не использует кеш
        /// </summary>
        public static SortStatusRecord? GetRecord(string clientCode, string sourcePath, string sourceFile)
        {
            // Принудительно загружаем свежие данные из файла, а не используем кеш
            var records = LoadAll();
            var key = BuildLookupKeyInternal(clientCode, sourcePath, sourceFile);
            var record = records.FirstOrDefault(r => 
                BuildLookupKeyInternal(r.ClientCode, r.SourcePath, r.SourceFile) == key);
            
            if (record != null)
            {
                System.Diagnostics.Debug.WriteLine($"[GetRecord] Найдена запись: ClientCode={clientCode}, TotalLabels={record.TotalLabels}, ColdLabels={record.ColdLabels}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[GetRecord] Запись не найдена: ClientCode={clientCode}");
            }
            
            return record;
        }

        /// <summary>
        /// Возвращает суммарное количество распечатанных мест (TotalLabels) по клиенту
        /// вне зависимости от поставщика/файла. Учитываются записи со статусом "Сортировка" (1).
        /// </summary>
        public static int GetTotalPrintedForClient(string? clientCode)
        {
            if (string.IsNullOrWhiteSpace(clientCode))
            {
                return 0;
            }

            var records = LoadAll();
            int sum = records
                .Where(r => r != null
                            && r.Status == 1
                            && string.Equals(r.ClientCode?.Trim(), clientCode.Trim(), StringComparison.OrdinalIgnoreCase))
                .Sum(r => Math.Max(0, r.TotalLabels));
            return sum;
        }

        /// <summary>
        /// Возвращает суммарное количество распечатанных мест (TotalLabels) по клиенту
        /// в пределах указанного диапазона дат (по полю RecordDate). Если даты не заданы — без ограничения.
        /// </summary>
        public static int GetTotalPrintedForClient(string? clientCode, DateTime? dateFrom, DateTime? dateTo)
        {
            if (string.IsNullOrWhiteSpace(clientCode))
            {
                return 0;
            }

            var from = dateFrom?.Date;
            var toExclusive = dateTo?.Date.AddDays(1);

            var records = LoadAll();
            int sum = records
                .Where(r => r != null
                            && r.Status == 1
                            && string.Equals(r.ClientCode?.Trim(), clientCode.Trim(), StringComparison.OrdinalIgnoreCase)
                            && TryParseRecordDate(r.RecordDate, out var rd)
                            && (!from.HasValue || rd >= from.Value)
                            && (!toExclusive.HasValue || rd < toExclusive.Value))
                .Sum(r => Math.Max(0, r.TotalLabels));
            return sum;
        }

        /// <summary>
        /// Возвращает суммарное количество "холодных" мест (ColdLabels) по клиенту
        /// вне зависимости от поставщика/файла. Учитываются записи со статусом "Сортировка" (1).
        /// </summary>
        public static int GetTotalColdForClient(string? clientCode)
        {
            if (string.IsNullOrWhiteSpace(clientCode))
            {
                return 0;
            }

            var records = LoadAll();
            int sum = records
                .Where(r => r != null
                            && r.Status == 1
                            && string.Equals(r.ClientCode?.Trim(), clientCode.Trim(), StringComparison.OrdinalIgnoreCase))
                .Sum(r => Math.Max(0, r.ColdLabels));
            return sum;
        }

        /// <summary>
        /// Возвращает суммарное количество "холодных" мест (ColdLabels) по клиенту
        /// в пределах указанного диапазона дат (по полю RecordDate). Если даты не заданы — без ограничения.
        /// </summary>
        public static int GetTotalColdForClient(string? clientCode, DateTime? dateFrom, DateTime? dateTo)
        {
            if (string.IsNullOrWhiteSpace(clientCode))
            {
                return 0;
            }

            var from = dateFrom?.Date;
            var toExclusive = dateTo?.Date.AddDays(1);

            var records = LoadAll();
            int sum = records
                .Where(r => r != null
                            && r.Status == 1
                            && string.Equals(r.ClientCode?.Trim(), clientCode.Trim(), StringComparison.OrdinalIgnoreCase)
                            && TryParseRecordDate(r.RecordDate, out var rd)
                            && (!from.HasValue || rd >= from.Value)
                            && (!toExclusive.HasValue || rd < toExclusive.Value))
                .Sum(r => Math.Max(0, r.ColdLabels));
            return sum;
        }

        private static bool TryParseRecordDate(string? value, out DateTime date)
        {
            date = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            // Пытаемся распарсить как дату/дату-время в локали по умолчанию
            if (DateTime.TryParse(value, out var parsed))
            {
                date = parsed.Date;
                return true;
            }

            // Попытка набором частых форматов
            string[] formats = new[]
            {
                "dd.MM.yyyy HH:mm:ss",
                "dd.MM.yyyy HH:mm",
                "dd.MM.yyyy",
                "yyyy-MM-ddTHH:mm:ss",
                "yyyy-MM-dd"
            };
            if (DateTime.TryParseExact(value, formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeLocal, out parsed))
            {
                date = parsed.Date;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Сохраняет или обновляет статус накладной
        /// </summary>
        /// <param name="record">Запись для сохранения</param>
        /// <param name="overwriteLabels">Если true, перезаписывает TotalLabels и ColdLabels вместо добавления</param>
        public static SortStatusRecord SaveStatus(SortStatusRecord record, bool overwriteLabels = false)
        {
            SaveMutex.WaitOne();
            try
            {
                var records = LoadAll();
                var nowUtc = DateTime.UtcNow;

                // Ищем существующую запись
                var existing = records.FirstOrDefault(r =>
                    r.ClientCode == record.ClientCode &&
                    r.SourcePath == record.SourcePath &&
                    r.SourceFile == record.SourceFile);

                if (existing != null)
                {
                    // Обновляем существующую запись
                    int previousStatus = existing.Status;
                    existing.Status = record.Status;

                    // Логика обновления TotalLabels и ColdLabels
                    // Если overwriteLabels = true - перезаписываем значения (ручное редактирование)
                    if (overwriteLabels)
                    {
                        // Ручное редактирование - ВСЕГДА перезаписываем значения
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] Перезапись (overwriteLabels=true): ClientCode={record.ClientCode}, OldTotal={existing.TotalLabels}, NewTotal={record.TotalLabels}, OldCold={existing.ColdLabels}, NewCold={record.ColdLabels}");
                        
                        // Прямое присваивание - перезаписываем значения
                        // Проверяем, что значения корректны перед присваиванием
                        int safeTotal = record.TotalLabels < 1 ? 1 : record.TotalLabels;
                        int safeCold = record.ColdLabels < 0 ? 0 : record.ColdLabels;
                        
                        // Присваиваем значения напрямую в existing, который находится в списке records
                        existing.TotalLabels = safeTotal;
                        existing.ColdLabels = safeCold;
                        
                        // Обновляем record для возврата корректных значений
                        record.TotalLabels = safeTotal;
                        record.ColdLabels = safeCold;
                    }
                    else if (previousStatus != 1 || record.Status != 1)
                    {
                        // Статус изменился - перезаписываем значения
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] Перезапись (статус изменился): OldTotal={existing.TotalLabels}, NewTotal={record.TotalLabels}");
                        existing.TotalLabels = record.TotalLabels;
                        existing.ColdLabels = record.ColdLabels;
                    }
                    else
                    {
                        // Добавление при печати - добавляем значения
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] Добавление (печать): OldTotal={existing.TotalLabels}, AddTotal={record.TotalLabels}, Result={existing.TotalLabels + record.TotalLabels}");
                        existing.TotalLabels += record.TotalLabels;
                        existing.ColdLabels += record.ColdLabels;
                    }

                    existing.Receiver = record.Receiver;
                    existing.WhichOf = record.WhichOf;
                    existing.Supplier = record.Supplier;
                    existing.RecordDate = record.RecordDate;
                    existing.Username = record.Username; // Обновляем логин пользователя
                    existing.RemoteFilePath = record.RemoteFilePath ?? existing.RemoteFilePath;
                    existing.PrintedAt = record.PrintedAt ?? existing.PrintedAt;
                    existing.Region = record.Region;
                    existing.Route = record.Route;
                    existing.InvoiceNumber = !string.IsNullOrWhiteSpace(record.InvoiceNumber) 
                        ? record.InvoiceNumber 
                        : existing.InvoiceNumber;

                    bool statusChanged = previousStatus != record.Status;
                    if (statusChanged || record.Status == 1)
                    {
                        existing.StatusUpdatedUtc = nowUtc;
                    }

                    if (record.Status == 1)
                    {
                        existing.SortingUploadedUtc = null;
                    }

                    // Дополнительная проверка - убеждаемся, что значения корректны перед сохранением
                    if (existing.TotalLabels < 1)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] КРИТИЧЕСКАЯ ОШИБКА: existing.TotalLabels < 1 после обновления! Исправляем на 1");
                        existing.TotalLabels = 1;
                    }
                    if (existing.ColdLabels < 0)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] КРИТИЧЕСКАЯ ОШИБКА: existing.ColdLabels < 0 после обновления! Исправляем на 0");
                        existing.ColdLabels = 0;
                    }
                    
                    // Обновляем record для возврата актуальных значений из existing
                    record = existing;
                    
                    // Перед сохранением логируем, что именно будет сохранено
                    System.Diagnostics.Debug.WriteLine($"[SaveStatus] ПЕРЕД SaveAll: existing.TotalLabels={existing.TotalLabels}, existing.ColdLabels={existing.ColdLabels}");
                }
                else
                {
                    // Добавляем новую запись
                    // Проверяем значения перед добавлением
                    if (record.TotalLabels < 1)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] ВНИМАНИЕ: Новая запись с TotalLabels < 1, исправляем на 1");
                        record.TotalLabels = 1;
                    }
                    if (record.ColdLabels < 0)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveStatus] ВНИМАНИЕ: Новая запись с ColdLabels < 0, исправляем на 0");
                        record.ColdLabels = 0;
                    }
                    
                    record.StatusUpdatedUtc = nowUtc;
                    if (record.Status == 1)
                    {
                        record.SortingUploadedUtc = null;
                    }
                    if (string.IsNullOrWhiteSpace(record.InvoiceNumber))
                    {
                        record.InvoiceNumber = record.ClientCode;
                    }
                    if (!record.PrintedAt.HasValue && record.Status == 1)
                    {
                        record.PrintedAt = DateTime.Now;
                    }

                    System.Diagnostics.Debug.WriteLine($"[SaveStatus] ПЕРЕД SaveAll (новая запись): record.TotalLabels={record.TotalLabels}, record.ColdLabels={record.ColdLabels}");
                    records.Add(record);
                }

                // Сохраняем все записи, включая обновленную existing (которая уже в списке records)
                SaveAll(records);
                    
                // Принудительно ждем завершения записи файла (важно для сетевых файлов)
                System.Threading.Thread.Sleep(500);
                    
                AppendToArchive(record);
                return record;
            }
            finally
            {
                SaveMutex.ReleaseMutex();
            }
        }

        /// <summary>
        /// Помечает накладные со статусом "Сортировка" как выгруженные на FTP
        /// </summary>
        public static void MarkSortingUploaded(IEnumerable<SortStatusRecord> uploadedRecords)
        {
            if (uploadedRecords == null)
            {
                return;
            }

            var uploadedKeys = new HashSet<string>(uploadedRecords
                .Where(r => r != null)
                .Select(r => BuildLookupKeyInternal(r.ClientCode, r.SourcePath, r.SourceFile)));

            if (uploadedKeys.Count == 0)
            {
                return;
            }

            var records = LoadAll();
            bool changed = false;
            var nowUtc = DateTime.UtcNow;

            foreach (var record in records)
            {
                var key = BuildLookupKeyInternal(record.ClientCode, record.SourcePath, record.SourceFile);
                if (uploadedKeys.Contains(key) && record.Status == 1)
                {
                    record.SortingUploadedUtc = nowUtc;
                    changed = true;
                }
            }

            if (changed)
            {
                SaveAll(records);
            }
        }

        private static bool IsSharingViolation(IOException ex)
        {
            const int ERROR_SHARING_VIOLATION = 32;
            const int ERROR_LOCK_VIOLATION = 33;
            int hresult = ex.HResult & 0xFFFF;
            return hresult == ERROR_SHARING_VIOLATION || hresult == ERROR_LOCK_VIOLATION;
        }

        private static void AppendToArchive(SortStatusRecord record)
        {
            string? archivePath = ConfigService.GetSortStatusArchivePath();
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return;
            }

            try
            {
                lock (ArchiveLock)
                {
                    string? directory = Path.GetDirectoryName(archivePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    var entry = new
                    {
                        TimestampUtc = DateTime.UtcNow,
                        Record = record
                    };

                    string json = JsonSerializer.Serialize(entry, new JsonSerializerOptions
                    {
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });

                    File.AppendAllText(archivePath, json + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SortStatus] Error appending to archive: {ex.Message}");
            }
        }

        /// <summary>
        /// Проверяет, можно ли печатать накладную (статус должен быть "Склад" или отсутствовать)
        /// Накладные со статусом "Сортировка" (1) или "Отгружен" (2) нельзя печатать повторно
        /// </summary>
        public static bool CanPrint(string clientCode, string sourcePath, string sourceFile)
        {
            var status = GetStatus(clientCode, sourcePath, sourceFile);
            // Можно печатать, если статус отсутствует (null) или равен 0 ("Склад")
            // Нельзя печатать, если статус "Сортировка" (1) или "Отгружен" (2)
            return !status.HasValue || status.Value != 2;
        }
    }
}

