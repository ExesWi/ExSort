using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Text;
using System.Text.Json;
using ExSort.Models;

namespace ExSort.Services
{
    public sealed class DbfImportService
    {
        // Имена полей (колонок), которые нужно искать в DBF файлах
        private static readonly string[] RequiredFields = { "CLIENT", "NAMECL", "ADDR_CL", "POLUCH", "ADDRID", "ADDRID2", "CL_KOD", "CUST_ID", "NOMNAKL" };

        private static readonly string[] NetworkPaths = new[]
        {
            @"\\Win-iu5p0ni8hvq\накладные\Катрен\old",
            @"\\Win-iu5p0ni8hvq\накладные\Медчеста\old",
            @"\\Win-iu5p0ni8hvq\накладные\Пульс\old",
            @"\\Win-iu5p0ni8hvq\накладные\Фармкомплект\old",
            @"\\Win-iu5p0ni8hvq\накладные\Юг\old",
            @"\\Win-iu5p0ni8hvq\накладные\Агроресурсы\old"
        };

        /// <summary>
        /// Маппинг путей к полям адреса и кода клиента
        /// </summary>
        private static readonly Dictionary<string, (string SourceName, string AddressField, string CodeField)> PathFieldMapping = new()
        {
            { @"\\Win-iu5p0ni8hvq\накладные\Катрен\old", ("Катрен", "CLIENT", "ADDRID") },
            { @"\\Win-iu5p0ni8hvq\накладные\Медчеста\old", ("Медчеста", "POLUCH", "ADDRID") },
            { @"\\Win-iu5p0ni8hvq\накладные\Пульс\old", ("Пульс", "ADDR_CL", "CL_KOD") },
            { @"\\Win-iu5p0ni8hvq\накладные\Фармкомплект\old", ("Фармкомплект", "NAMEKL", "CUST_ID") },
            { @"\\Win-iu5p0ni8hvq\накладные\Юг\old", ("Юг", "CLIENT", "ADDRID") },
            { @"\\Win-iu5p0ni8hvq\накладные\Агроресурсы\old", ("Агроресурс", "CLIENT", "ADDRID2") }
        };

        private static int _maxDegreeOfParallelism = Environment.ProcessorCount * 4;

        private sealed class DbfCacheEntry
        {
            public DateTime LastWriteTimeUtc { get; set; }
            public long Length { get; set; }
            public string? SourceName { get; set; }
            public List<DataItem>? Items { get; set; }
        }

        private static readonly string CacheDirectory = Path.Combine(AppContext.BaseDirectory, "cache");
        private static readonly string CachePath = Path.Combine(CacheDirectory, "dbf_cache.json");
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, DbfCacheEntry> Cache;
        private static bool _cacheDirty;

        /// <summary>
        /// Признак, позволяющий принудительно игнорировать кэш и перечитать все DBF.
        /// </summary>
        public static bool ForceRescan { get; set; }
        
        /// <summary>
        /// Очищает весь кеш DBF файлов
        /// </summary>
        public static void ClearCache()
        {
            lock (CacheLock)
            {
                Cache.Clear();
                _cacheDirty = true;
                SaveCacheIfDirty();
            }
        }

        static DbfImportService()
        {
            Cache = LoadCache();
        }

        private static Dictionary<string, DbfCacheEntry> LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath))
                {
                    return new Dictionary<string, DbfCacheEntry>(StringComparer.OrdinalIgnoreCase);
                }

                string json = File.ReadAllText(CachePath, Encoding.UTF8);
                var data = JsonSerializer.Deserialize<Dictionary<string, DbfCacheEntry>>(json);
                return data ?? new Dictionary<string, DbfCacheEntry>(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DBF Cache] Failed to load cache: {ex.Message}");
                return new Dictionary<string, DbfCacheEntry>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static void SaveCacheIfDirty()
        {
            lock (CacheLock)
            {
                if (!_cacheDirty)
                {
                    return;
                }

                try
                {
                    if (!Directory.Exists(CacheDirectory))
                    {
                        Directory.CreateDirectory(CacheDirectory);
                    }

                    var options = new JsonSerializerOptions
                    {
                        WriteIndented = false,
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    };

                    string json = JsonSerializer.Serialize(Cache, options);
                    File.WriteAllText(CachePath, json, Encoding.UTF8);
                    _cacheDirty = false;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DBF Cache] Failed to save cache: {ex.Message}");
                }
            }
        }

        private static string GetCacheKey(string filePath)
        {
            return Path.GetFullPath(filePath);
        }

        private static bool TryGetCachedItem(string filePath, string? sourceName, DateTime? dateFrom, DateTime? dateTo, out List<DataItem> items)
        {
            items = new List<DataItem>();
            var key = GetCacheKey(filePath);
            FileInfo info = new FileInfo(filePath);

            lock (CacheLock)
            {
                if (!Cache.TryGetValue(key, out var entry))
                {
                    return false;
                }

                if (entry.LastWriteTimeUtc != info.LastWriteTimeUtc || entry.Length != info.Length)
                {
                    return false;
                }

                if (entry.Items == null || entry.Items.Count == 0)
                {
                    return true;
                }

                foreach (var cached in entry.Items)
                {
                    if (!IsWithinDateRange(cached, dateFrom, dateTo))
                    {
                        continue;
                    }

                    var clone = CloneDataItem(cached);
                    if (!string.IsNullOrEmpty(sourceName))
                    {
                        clone.SourceName = sourceName;
                    }
                    items.Add(clone);
                }
            }

            return true;
        }

        private static void SetCacheEntry(string filePath, string? sourceName, List<DataItem> items)
        {
            var key = GetCacheKey(filePath);
            FileInfo info = new FileInfo(filePath);

            var entry = new DbfCacheEntry
            {
                LastWriteTimeUtc = info.LastWriteTimeUtc,
                Length = info.Length,
                SourceName = sourceName,
                Items = items.Select(CloneDataItem).ToList()
            };

            lock (CacheLock)
            {
                Cache[key] = entry;
                _cacheDirty = true;
            }
        }

        private static bool IsWithinDateRange(DataItem item, DateTime? dateFrom, DateTime? dateTo)
        {
            // Если даты не указаны, возвращаем все записи
            if (!dateFrom.HasValue && !dateTo.HasValue)
            {
                return true;
            }

            // Если у записи нет даты, она не попадает в результат при фильтрации по датам
            if (!item.RecordDate.HasValue)
            {
                return false;
            }

            DateTime date = item.RecordDate.Value.Date;

            // Проверяем, попадает ли дата в указанный диапазон
            if (dateFrom.HasValue && date < dateFrom.Value.Date)
            {
                return false;
            }

            if (dateTo.HasValue && date > dateTo.Value.Date)
            {
                return false;
            }

            return true;
        }

        private static DataItem CloneDataItem(DataItem item)
        {
            return new DataItem
            {
                ClientCode = item.ClientCode,
                ClientName = item.ClientName,
                ClientAddress = item.ClientAddress,
                Recipient = item.Recipient,
                AddressId = item.AddressId,
                ClientKod = item.ClientKod,
                CustomerId = item.CustomerId,
                SourcePath = item.SourcePath,
                SourceFile = item.SourceFile,
                SourceName = item.SourceName,
                RecordDate = item.RecordDate,
                TotalClients = item.TotalClients,
                Status = item.Status,
                InvoiceNumber = item.InvoiceNumber,
                PulseINum = item.PulseINum
            };
        }

        private static IReadOnlyList<DataItem> CreateFilteredList(IEnumerable<DataItem> items, DateTime? dateFrom, DateTime? dateTo)
        {
            if (!dateFrom.HasValue && !dateTo.HasValue)
            {
                return items.Select(CloneDataItem).ToList();
            }

            var result = new List<DataItem>();
            foreach (var item in items)
            {
                if (IsWithinDateRange(item, dateFrom, dateTo))
                {
                    result.Add(CloneDataItem(item));
                }
            }
            return result;
        }

        /// <summary>
        /// Максимальное количество потоков для параллельной обработки файлов
        /// По умолчанию: количество процессоров * 4
        /// </summary>
        public static int MaxDegreeOfParallelism
        {
            get => _maxDegreeOfParallelism;
            set => _maxDegreeOfParallelism = value > 0 ? value : Environment.ProcessorCount;
        }

        /// <summary>
        /// Загружает данные из всех сетевых путей
        /// </summary>
        public async Task<IReadOnlyList<DataItem>> LoadFromNetworkPathsAsync(DateTime? dateFrom = null, DateTime? dateTo = null, bool forceRescan = false)
        {
            var allItems = new List<DataItem>();
            var errors = new List<string>();

            ForceRescan = forceRescan;

            var tasks = NetworkPaths.Select(async networkPath =>
            {
                try
                {
                    if (!Directory.Exists(networkPath))
                    {
                        lock (errors)
                        {
                            errors.Add($"Путь недоступен: {networkPath}");
                        }
                        return new List<DataItem>();
                    }

                    string? srcName = null;
                    if (PathFieldMapping.TryGetValue(networkPath, out var mapping))
                    {
                        srcName = mapping.SourceName;
                    }

                    return await LoadFromDirectoryAsync(networkPath, dateFrom, dateTo, srcName).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lock (errors)
                    {
                        errors.Add($"Ошибка при доступе к {networkPath}: {ex.Message}");
                    }
                    return new List<DataItem>();
                }
            });

            try
            {
                var results = await Task.WhenAll(tasks).ConfigureAwait(false);

                foreach (var result in results)
                {
                    allItems.AddRange(result);
                }

                if (allItems.Count == 0 && errors.Count > 0)
                {
                    throw new Exception($"Не удалось загрузить данные.\n\n{string.Join("\n", errors)}");
                }

                return allItems;
            }
            finally
            {
                SaveCacheIfDirty();
            }
        }

        /// <summary>
        /// Загружает данные из всех сетевых путей (синхронная версия для обратной совместимости)
        /// </summary>
        public IReadOnlyList<DataItem> LoadFromNetworkPaths(DateTime? dateFrom = null, DateTime? dateTo = null, bool forceRescan = false)
        {
            return LoadFromNetworkPathsAsync(dateFrom, dateTo, forceRescan).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Загружает данные из указанной директории асинхронно
        /// </summary>
        public async Task<IReadOnlyList<DataItem>> LoadFromDirectoryAsync(string directoryPath, DateTime? dateFrom = null, DateTime? dateTo = null, string? sourceName = null)
        {
            if (!Directory.Exists(directoryPath))
            {
                return new List<DataItem>();
            }

            var dbfFiles = Directory.GetFiles(directoryPath, "*.dbf", SearchOption.TopDirectoryOnly);

            if (dbfFiles.Length == 0)
            {
                return new List<DataItem>();
            }

            var fileErrors = new System.Collections.Concurrent.ConcurrentBag<string>();
            var allItems = new System.Collections.Concurrent.ConcurrentBag<DataItem>();
            var processedFiles = new System.Collections.Concurrent.ConcurrentBag<string>();
            var successfulFiles = 0;

            int effectiveParallelism;
            if (dbfFiles.Length > 500)
            {
                effectiveParallelism = MaxDegreeOfParallelism * 3;
            }
            else if (dbfFiles.Length > 100)
            {
                effectiveParallelism = MaxDegreeOfParallelism * 2;
            }
            else
            {
                effectiveParallelism = MaxDegreeOfParallelism;
            }

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = effectiveParallelism,
                TaskScheduler = TaskScheduler.Default
            };

            await Task.Run(() =>
            {
                Parallel.ForEach(dbfFiles, parallelOptions, dbfFile =>
                {
                    try
                    {
                        if (!ForceRescan && TryGetCachedItem(dbfFile, sourceName, dateFrom, dateTo, out var cachedItems))
                        {
                            foreach (var cached in cachedItems)
                            {
                                allItems.Add(cached);
                            }

                            Interlocked.Increment(ref successfulFiles);
                            processedFiles.Add($"{Path.GetFileName(dbfFile)} (cache)");
                            return;
                        }

                        var fileItems = LoadFromDbfFile(dbfFile, directoryPath, null, null, sourceName);
                        var filtered = CreateFilteredList(fileItems, dateFrom, dateTo);

                        foreach (var item in filtered)
                        {
                            allItems.Add(item);
                        }

                        if (!ForceRescan)
                        {
                            SetCacheEntry(dbfFile, sourceName, fileItems.ToList());
                        }

                        Interlocked.Increment(ref successfulFiles);
                        processedFiles.Add($"{Path.GetFileName(dbfFile)}: {filtered.Count} записей");
                    }
                    catch (Exception ex)
                    {
                        string errorMsg = $"{Path.GetFileName(dbfFile)}: {ex.GetType().Name} - {ex.Message}";
                        if (ex.InnerException != null)
                        {
                            errorMsg += $" (Внутренняя: {ex.InnerException.Message})";
                        }
                        fileErrors.Add(errorMsg);
                        System.Diagnostics.Debug.WriteLine($"[DBF ERROR] {errorMsg}\n{ex.StackTrace}");

                        try
                        {
                            var fileDate = File.GetLastWriteTime(dbfFile);
                            bool shouldInclude = true;

                            if (dateFrom.HasValue || dateTo.HasValue)
                            {
                                if (dateFrom.HasValue && fileDate.Date < dateFrom.Value.Date)
                                {
                                    shouldInclude = false;
                                }
                                if (dateTo.HasValue && fileDate.Date > dateTo.Value.Date)
                                {
                                    shouldInclude = false;
                                }
                            }

                            if (shouldInclude)
                            {
                                var errorItem = new DataItem
                                {
                                    SourcePath = Path.GetDirectoryName(dbfFile) ?? string.Empty,
                                    SourceFile = Path.GetFileName(dbfFile),
                                    SourceName = sourceName ?? string.Empty,
                                    RecordDate = fileDate
                                };
                                allItems.Add(errorItem);
                                Interlocked.Increment(ref successfulFiles);
                            }
                        }
                        catch
                        {
                        }
                    }
                });
            });

            var items = allItems.ToList();

            if (items.Count == 0 && dbfFiles.Length > 0 && fileErrors.Count == dbfFiles.Length)
            {
                string info = $"Найдено DBF файлов: {dbfFiles.Length}\n";
                info += $"Все файлы вызвали ошибки при чтении\n";
                if (fileErrors.Count > 0)
                {
                    info += $"\nПримеры ошибок (показано {Math.Min(fileErrors.Count, 5)} из {fileErrors.Count}):\n";
                    foreach (var error in fileErrors.Take(5))
                    {
                        info += $"  - {error}\n";
                    }
                }
                info += $"\nВозможные причины:\n";
                info += $"- Все файлы повреждены или имеют неподдерживаемый формат\n";
                info += $"- Проблемы с доступом к файлам\n";

                throw new Exception($"Не удалось загрузить данные из {directoryPath}.\n\n{info}");
            }

            return items;
        }

        /// <summary>
        /// Загружает данные из конкретного DBF файла (создает одну запись на файл)
        /// </summary>
        private IReadOnlyList<DataItem> LoadFromDbfFile(string filePath, string directoryPath, DateTime? dateFrom = null, DateTime? dateTo = null, string? sourceName = null)
        {
            var items = new List<DataItem>();

            try
            {
                var fileDate = File.GetLastWriteTime(filePath);

                using var dbfReader = new DbfReader(filePath);
                
                string addressField = string.Empty;
                string codeField = string.Empty;
                if (PathFieldMapping.TryGetValue(directoryPath, out var mapping))
                {
                    addressField = mapping.AddressField;
                    codeField = mapping.CodeField;
                    if (string.IsNullOrEmpty(sourceName))
                    {
                        sourceName = mapping.SourceName;
                    }
                }
                
                var item = new DataItem
                {
                    SourcePath = Path.GetDirectoryName(filePath) ?? string.Empty,
                    SourceFile = Path.GetFileName(filePath),
                    SourceName = sourceName ?? string.Empty,
                    RecordDate = fileDate
                };

                var allValues = new Dictionary<string, HashSet<string>>(); // Поле -> множество уникальных значений
                DateTime? foundDate = null;

                foreach (var record in dbfReader.ReadRecords())
                {
                    bool recordHasData = false;
                    
                    foreach (var kvp in record)
                    {
                        string fieldName = kvp.Key.ToUpperInvariant();
                        object? value = kvp.Value;
                        
                        if (value != null)
                        {
                            string strValue = value.ToString()?.Trim() ?? string.Empty;
                            
                            if (!string.IsNullOrWhiteSpace(strValue))
                            {
                                recordHasData = true;
                                
                                if ((fieldName.Contains("DATE", StringComparison.OrdinalIgnoreCase) || 
                                     fieldName.Contains("DAT", StringComparison.OrdinalIgnoreCase)) &&
                                    DateTime.TryParse(strValue, out DateTime parsedDate))
                                {
                                    if (!foundDate.HasValue || parsedDate > foundDate.Value)
                                    {
                                        foundDate = parsedDate;
                                    }
                                }
                                
                                if (!allValues.ContainsKey(fieldName))
                                {
                                    allValues[fieldName] = new HashSet<string>();
                                }
                                if (strValue.Length < 500) // Ограничиваем длину для производительности
                                {
                                    allValues[fieldName].Add(strValue);
                                }
                            }
                        }
                    }
                    
                    if (recordHasData)
                    {
                        DateTime? recordDate = ExtractDateFromRecord(record, null);
                        if (recordDate.HasValue)
                        {
                            if (!foundDate.HasValue || recordDate.Value > foundDate.Value)
                            {
                                foundDate = recordDate.Value;
                            }
                        }
                    }
                }

                if (foundDate.HasValue)
                {
                    item.RecordDate = foundDate.Value;
                }
                else
                {
                    item.RecordDate = fileDate;
                }

                if (dateFrom.HasValue || dateTo.HasValue)
                {
                    DateTime dateForFilter = item.RecordDate ?? fileDate;
                    
                    if (dateFrom.HasValue && dateForFilter.Date < dateFrom.Value.Date)
                    {
                        return items;
                    }
                    if (dateTo.HasValue && dateForFilter.Date > dateTo.Value.Date)
                    {
                        return items;
                    }
                }

                if (allValues.Count > 0 && items.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[DBF MAP] {Path.GetFileName(filePath)}: найдено полей {allValues.Count}");
                    System.Diagnostics.Debug.WriteLine($"[DBF MAP] Маппинг: адрес={addressField}, код={codeField}");
                    System.Diagnostics.Debug.WriteLine($"[DBF MAP] Доступные поля: {string.Join(", ", allValues.Keys.Take(10))}");
                    if (!string.IsNullOrEmpty(addressField))
                    {
                        bool hasAddressField = allValues.ContainsKey(addressField.ToUpperInvariant()) || 
                                             allValues.Keys.Any(k => k.Contains(addressField, StringComparison.OrdinalIgnoreCase));
                        System.Diagnostics.Debug.WriteLine($"[DBF MAP] Поле адреса '{addressField}' найдено: {hasAddressField}");
                        if (hasAddressField)
                        {
                            var addrKey = allValues.Keys.FirstOrDefault(k => k.Equals(addressField, StringComparison.OrdinalIgnoreCase) || 
                                                                           k.Contains(addressField, StringComparison.OrdinalIgnoreCase));
                            if (addrKey != null && allValues.TryGetValue(addrKey, out var addrValues))
                            {
                                System.Diagnostics.Debug.WriteLine($"[DBF MAP] Значения адреса ({addrKey}): {string.Join("; ", addrValues.Take(3))}");
                            }
                        }
                    }
                }

                FillItemFromAllRecords(item, allValues, addressField, codeField, sourceName ?? string.Empty);

                items.Add(item);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Ошибка при чтении DBF файла {filePath}: {ex.Message}\n{ex.StackTrace}");
                throw; 
            }

            return items;
        }

        /// <summary>
        /// Извлекает дату из записи DBF
        /// </summary>
        private DateTime? ExtractDateFromRecord(Dictionary<string, object?> record, DateTime? defaultDate)
        {
            var dateFields = record.Keys.Where(k => 
                k.Contains("DATE", StringComparison.OrdinalIgnoreCase) || 
                k.Contains("DAT", StringComparison.OrdinalIgnoreCase)).ToList();
            
            foreach (var fieldName in dateFields)
            {
                if (record.TryGetValue(fieldName, out object? value) && value != null)
                {
                    if (value is DateTime dt)
                    {
                        return dt;
                    }
                    string? strValue = value.ToString();
                    if (!string.IsNullOrWhiteSpace(strValue))
                    {
                        if (strValue.Length >= 8 && DateTime.TryParseExact(strValue.Substring(0, 8), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out DateTime parsedDate))
                        {
                            return parsedDate;
                        }
                        if (DateTime.TryParse(strValue, out parsedDate))
                        {
                            return parsedDate;
                        }
                    }
                }
            }

            return defaultDate;
        }

        /// <summary>
        /// Заполняет DataItem из всех записей файла (объединяет данные)
        /// </summary>
        private void FillItemFromAllRecords(DataItem item, Dictionary<string, HashSet<string>> allValues, string addressField = "", string codeField = "", string sourceName = "")
        {
            // Извлекаем номер накладной в зависимости от источника
            item.InvoiceNumber = ExtractInvoiceNumber(allValues, sourceName);
            
            if (!string.IsNullOrEmpty(addressField) && !string.IsNullOrEmpty(codeField))
            {
                // Для Агроресурса адрес клиента оставляем пустым
                if (!string.IsNullOrEmpty(sourceName) && sourceName.Contains("Агроресурс", StringComparison.OrdinalIgnoreCase))
                {
                    item.ClientAddress = string.Empty;
                }
                else
                {
                    // маппинг для конкретного источника
                    var addressAlternatives = GetAddressFieldAlternatives(addressField);
                    item.ClientAddress = GetFirstValue(allValues, addressAlternatives);
                }
                
                // Для Агроресурса не заполняем адрес клиента
                if (string.IsNullOrEmpty(item.ClientAddress) && 
                    (string.IsNullOrEmpty(sourceName) || !sourceName.Contains("Агроресурс", StringComparison.OrdinalIgnoreCase)))
                {
                    string upperAddressField = addressField.ToUpperInvariant();
                    
                    var matchingField = allValues.Keys.FirstOrDefault(k => 
                        k.Equals(upperAddressField, StringComparison.OrdinalIgnoreCase) ||
                        k.StartsWith(upperAddressField, StringComparison.OrdinalIgnoreCase) ||
                        upperAddressField.StartsWith(k, StringComparison.OrdinalIgnoreCase));
                    
                    if (matchingField == null)
                    {
                        matchingField = allValues.Keys.FirstOrDefault(k => 
                            k.Contains(upperAddressField, StringComparison.OrdinalIgnoreCase) ||
                            upperAddressField.Contains(k, StringComparison.OrdinalIgnoreCase));
                    }
                    
                    if (matchingField == null && upperAddressField.Length >= 2)
                    {
                        string prefix = upperAddressField.Substring(0, 2);
                        matchingField = allValues.Keys.FirstOrDefault(k => 
                            k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                    }
                    
                    if (matchingField != null && allValues.TryGetValue(matchingField, out var addrValues))
                    {
                        var nonEmptyValues = addrValues.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                        if (nonEmptyValues.Count > 0)
                        {
                            item.ClientAddress = string.Join("; ", nonEmptyValues.Take(5));
                        }
                    }
                }
                
                if (string.IsNullOrEmpty(item.ClientAddress) && 
                    !string.IsNullOrEmpty(sourceName) && 
                    sourceName.Equals("Катрен", StringComparison.OrdinalIgnoreCase))
                {
                    var field1Key = allValues.Keys.FirstOrDefault(k => 
                        k.Equals("FIELD_1", StringComparison.OrdinalIgnoreCase) ||
                        k.StartsWith("FIELD", StringComparison.OrdinalIgnoreCase));
                    
                    if (field1Key != null && allValues.TryGetValue(field1Key, out var field1Values))
                    {
                        var addressLikeValues = field1Values.Where(v => 
                            !string.IsNullOrWhiteSpace(v) && 
                            v.Length > 10 && 
                            (v.Any(char.IsLetter) || v.Contains(',') || v.Contains('.'))).ToList();
                        
                        if (addressLikeValues.Count > 0)
                        {
                            item.ClientAddress = string.Join("; ", addressLikeValues.Distinct().Take(5));
                        }
                    }
                    
                    if (string.IsNullOrEmpty(item.ClientAddress))
                    {
                        foreach (var kvp in allValues)
                        {
                            var textValues = kvp.Value.Where(v => 
                                !string.IsNullOrWhiteSpace(v) && 
                                v.Length > 15 && // Достаточно длинный текст
                                v.Any(char.IsLetter)).ToList(); // Содержит буквы
                            
                            if (textValues.Count > 0)
                            {
                                var firstLongValue = textValues.OrderByDescending(v => v.Length).FirstOrDefault();
                                if (firstLongValue != null && firstLongValue.Length > 15)
                                {
                                    item.ClientAddress = firstLongValue.Substring(0, Math.Min(200, firstLongValue.Length));
                                    break;
                                }
                            }
                        }
                    }
                }
                
                var codeAlternatives = GetCodeFieldAlternatives(codeField);
                item.AddressId = GetFirstValue(allValues, codeAlternatives);
                item.ClientKod = GetFirstValue(allValues, codeAlternatives);
                item.CustomerId = GetFirstValue(allValues, codeAlternatives);
                

                if (!string.IsNullOrEmpty(sourceName) && 
                    sourceName.Equals("Катрен", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrEmpty(item.AddressId))
                {
                    var field1Key = allValues.Keys.FirstOrDefault(k => 
                        k.Equals("FIELD_1", StringComparison.OrdinalIgnoreCase));
                    
                    if (field1Key != null && allValues.TryGetValue(field1Key, out var field1Values))
                    {
                        foreach (var field1Value in field1Values.Where(v => !string.IsNullOrWhiteSpace(v)))
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(
                                field1Value, 
                                @"^\s*(\d{3,7})\s+");
                            
                            if (match.Success)
                            {
                                string code = match.Groups[1].Value;
                                if (!string.IsNullOrWhiteSpace(code))
                                {
                                    item.AddressId = code;
                                    System.Diagnostics.Debug.WriteLine($"[KATREN CODE] Извлечен код доставки из начала FIELD_1: {code}");
                                    break;
                                }
                            }
                        }
                    }
                    
                    if (string.IsNullOrEmpty(item.AddressId))
                    {
                        var adKey = allValues.Keys.FirstOrDefault(k => 
                            k.Equals("AD", StringComparison.OrdinalIgnoreCase));
                        
                        if (adKey != null && allValues.TryGetValue(adKey, out var adValues))
                        {
                            foreach (var adValue in adValues)
                            {
                                if (adValue == null) continue;
                                
                                string adStr = adValue.TrimEnd('\0', '\r', '\n');
                                string trimmedForParse = adStr.Trim();
                                
                                if (!string.IsNullOrEmpty(trimmedForParse) && int.TryParse(trimmedForParse, out int codeNum))
                                {
                                    item.AddressId = codeNum.ToString();
                                    System.Diagnostics.Debug.WriteLine($"[KATREN CODE] Найден код доставки в поле AD: {codeNum}");
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            else
            {
                // Если маппинг не указан - используем общий поиск по всем вариантам
                item.ClientCode = GetFirstValue(allValues, new[] { "CLIENT", "CLNT_ID", "CLIENT_ID", "CLIENTID", "CLIENT_CODE" });
                
                item.ClientName = GetFirstValue(allValues, new[] { "NAMECL", "NAMEKL", "NAME_CL", "CLIENT_NAME", "CLNAME", "CLIENTNAME" });
                
                // Для Агроресурса адрес клиента оставляем пустым
                if (!string.IsNullOrEmpty(sourceName) && sourceName.Contains("Агроресурс", StringComparison.OrdinalIgnoreCase))
                {
                    item.ClientAddress = string.Empty;
                }
                else
                {
                    item.ClientAddress = GetFirstValue(allValues, new[] { "ADDR_CL", "CADDR", "ADDRESS", "ADDR", "ADDRESS_CL", "ADDR_CLIENT", "ADDRESS_CLIENT", "CLIENT", "POLUCH", "NAMEKL" });
                }
                
                item.Recipient = GetFirstValue(allValues, new[] { "POLUCH", "RCPT", "RECIPIENT", "POLUCHATEL", "RECIP" });

                // Код доставки - ищем различные варианты
                item.AddressId = GetFirstValue(allValues, new[] { "ADDRID", "ADDR_ID", "AddressId", "ADDRESSID", "ADDRIDD", "ADDRESS_ID" });
                
                item.ClientKod = GetFirstValue(allValues, new[] { "CL_KOD", "CLKOD", "CLIENT_KOD", "CLIENTKOD", "CLKODE", "CL_CODE" });
                
                item.CustomerId = GetFirstValue(allValues, new[] { "CUST_ID", "CUSTID", "CUSTOMER_ID", "CUSTOMERID" });
            }

            // Финальная проверка: для Агроресурса адрес клиента всегда должен быть пустым
            if (!string.IsNullOrEmpty(sourceName) && sourceName.Contains("Агроресурс", StringComparison.OrdinalIgnoreCase))
            {
                item.ClientAddress = string.Empty;
            }

            // Дополнительная обработка для поставщика "Пульс" — номер из поля I_NUM
            if (!string.IsNullOrEmpty(sourceName) && sourceName.Contains("Пульс", StringComparison.OrdinalIgnoreCase))
            {
                item.PulseINum = GetFirstValue(allValues, new[] { "I_NUM", "INUM", "I-NUM" });
            }
        }
        
        /// <summary>
        /// Получает альтернативные названия для поля адреса
        /// </summary>
        private string[] GetAddressFieldAlternatives(string primaryField)
        {
            return primaryField.ToUpperInvariant() switch
            {
                "CLIENT" => new[] { "CLIENT", "CL", "CLI", "CLIE", "CLIEN", "CLNT_ID", "CLIENT_ID", "CLIENTID", "CLIENT_CODE", "CLIENT_NAME", "CLNAME", "CLIENTNAME", "ADDR_CL", "CADDR", "ADDRESS", "ADDR" },
                "POLUCH" => new[] { "POLUCH", "PO", "POL", "POLU", "RCPT", "RECIPIENT", "POLUCHATEL", "RECIP", "CLIENT", "ADDR_CL", "CADDR", "ADDRESS" },
                "ADDR_CL" => new[] { "ADDR_CL", "AD", "ADD", "ADDR", "CADDR", "ADDRESS", "ADDR", "ADDRESS_CL", "ADDR_CLIENT", "ADDRESS_CLIENT", "CLIENT", "POLUCH" },
                "NAMEKL" => new[] { "NAMEKL", "NAME", "NAM", "NAMECL", "NAME_CL", "CLIENT_NAME", "CLNAME", "CLIENTNAME", "CLIENT", "ADDR_CL" },
                _ => new[] { primaryField, "ADDR_CL", "CLIENT", "POLUCH", "NAMEKL", "CADDR", "ADDRESS" }
            };
        }
        
        /// <summary>
        /// Получает альтернативные названия для поля кода
        /// </summary>
        private string[] GetCodeFieldAlternatives(string primaryField)
        {
            return primaryField.ToUpperInvariant() switch
            {
                "ADDRID" => new[] { "ADDRID", "ADDR_ID", "AddressId", "ADDRESSID", "ADDRIDD", "ADDRESS_ID" },
                "ADDRID2" => new[] { "ADDRID2", "ADDR_ID2", "ADDR_ID_2", "ADDRESSID2", "ADDRESS_ID2", "ADDRIDD2" },
                "CL_KOD" => new[] { "CL_KOD", "CLKOD", "CLIENT_KOD", "CLIENTKOD", "CLKODE", "CL_CODE" },
                "CUST_ID" => new[] { "CUST_ID", "CUSTID", "CUSTOMER_ID", "CUSTOMERID" },
                _ => new[] { primaryField, "ADDRID", "CL_KOD", "CUST_ID" }
            };
        }
        
        /// <summary>
        /// Извлекает номер накладной в зависимости от источника
        /// </summary>
        private string ExtractInvoiceNumber(Dictionary<string, HashSet<string>> allValues, string sourceName)
        {
            if (string.IsNullOrWhiteSpace(sourceName))
            {
                return string.Empty;
            }

            string sourceUpper = sourceName.ToUpperInvariant();
            string invoiceNumber = string.Empty;
            
            // Катрен - поле NomNakl
            if (sourceUpper.Contains("КАТРЕН"))
            {
                invoiceNumber = GetFirstValue(allValues, new[] { "NOMNAKL", "NOM_NAKL", "NOMNAK", "NOMNAKLN", "NOMNAKL_N", "NOMNAKLL" });
            }
            // Юг - поле NOMNAKL
            else if (sourceUpper.Contains("ЮГ"))
            {
                invoiceNumber = GetFirstValue(allValues, new[] { "NOMNAKL", "NOM_NAKL", "NOMNAK", "NOMNAKLN", "NOMNAKL_N", "NOMNAKLL" });
            }
            // Фармкомплект - поле DCODE
            else if (sourceUpper.Contains("ФАРМКОМПЛЕКТ"))
            {
                invoiceNumber = GetFirstValue(allValues, new[] { "DCODE", "D_CODE", "DCOD", "DCODEE", "DCODEC" });
            }
            // Медчеста - поле NOMNAKL
            else if (sourceUpper.Contains("МЕДЧЕСТА"))
            {
                invoiceNumber = GetFirstValue(allValues, new[] { "NOMNAKL", "NOM_NAKL", "NOMNAK", "NOMNAKLN", "NOMNAKL_N", "NOMNAKLL" });
            }
            // Агроресурс - поле NOMNAKL
            else if (sourceUpper.Contains("АГРОРЕСУРС"))
            {
                invoiceNumber = GetFirstValue(allValues, new[] { "NOMNAKL", "NOM_NAKL", "NOMNAK", "NOMNAKLN", "NOMNAKL_N", "NOMNAKLL" });
            }
            // Пульс - оставляем как есть (возвращаем пустую строку, чтобы использовался код клиента)
            // Для Пульса номер накладной не извлекается, используется ClientCode
            else
            {
                return string.Empty;
            }
            
            return invoiceNumber ?? string.Empty;
        }
        
        /// <summary>
        /// Получает первое найденное значение из словаря по списку возможных ключей
        /// </summary>
        private string GetFirstValue(Dictionary<string, HashSet<string>> allValues, string[] possibleKeys)
        {
            foreach (var key in possibleKeys)
            {
                string upperKey = key.ToUpperInvariant();
                
                if (allValues.TryGetValue(upperKey, out var values) && values.Count > 0)
                {
                    var firstValue = values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                    if (!string.IsNullOrWhiteSpace(firstValue))
                    {
                        // Если значений несколько, объединяем до 5 уникальных
                        var uniqueValues = values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Take(5);
                        return string.Join("; ", uniqueValues);
                    }
                }
                
                var matchingKey = allValues.Keys.FirstOrDefault(k => 
                    k.Equals(upperKey, StringComparison.OrdinalIgnoreCase) ||
                    k.StartsWith(upperKey, StringComparison.OrdinalIgnoreCase) ||
                    upperKey.StartsWith(k, StringComparison.OrdinalIgnoreCase) ||
                    k.Contains(upperKey, StringComparison.OrdinalIgnoreCase) ||
                    upperKey.Contains(k, StringComparison.OrdinalIgnoreCase));
                
                if (matchingKey != null && allValues.TryGetValue(matchingKey, out values) && values.Count > 0)
                {
                    var firstValue = values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                    if (!string.IsNullOrWhiteSpace(firstValue))
                    {
                        var uniqueValues = values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Take(5);
                        return string.Join("; ", uniqueValues);
                    }
                }
            }
            
            return string.Empty;
        }

        /// <summary>
        /// Проверяет наличие поля с данными (ищет различные варианты названий)
        /// </summary>
        private bool HasFieldWithData(Dictionary<string, object?> record, string fieldName)
        {
            string upperName = fieldName.ToUpperInvariant();
            
            if (record.TryGetValue(upperName, out object? value) && value != null && !string.IsNullOrWhiteSpace(value.ToString()))
            {
                return true;
            }

            var alternativeNames = GetAlternativeFieldNames(upperName);
            foreach (var altName in alternativeNames)
            {
                if (record.TryGetValue(altName, out value) && value != null && !string.IsNullOrWhiteSpace(value.ToString()))
                {
                    return true;
                }
            }

            var matchingKey = record.Keys.FirstOrDefault(k => 
                k.Contains(upperName, StringComparison.OrdinalIgnoreCase) || 
                upperName.Contains(k, StringComparison.OrdinalIgnoreCase));
            
            if (matchingKey != null && record.TryGetValue(matchingKey, out value) && value != null && !string.IsNullOrWhiteSpace(value.ToString()))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Возвращает альтернативные названия полей
        /// </summary>
        private string[] GetAlternativeFieldNames(string fieldName)
        {
            return fieldName switch
            {
                "CLIENT" => new[] { "CLNT_ID", "CLIENT_ID", "CLIENTID", "CLIENT_CODE" },
                "NAMECL" => new[] { "NAMEKL", "NAME_CL", "CLIENT_NAME", "CLNAME", "CLIENTNAME" },
                "ADDR_CL" => new[] { "CADDR", "ADDRESS", "ADDR", "ADDRESS_CL", "ADDR_CLIENT", "ADDRESS_CLIENT" },
                "POLUCH" => new[] { "RCPT", "RECIPIENT", "POLUCHATEL", "RECIP" },
                "ADDRID" => new[] { "ADDR_ID", "AddressId", "ADDRESSID", "ADDRIDD", "ADDRESS_ID" },
                "CL_KOD" => new[] { "CLKOD", "CLIENT_KOD", "CLIENTKOD", "CLKODE", "CL_CODE" },
                "CUST_ID" => new[] { "CUSTID", "CUSTOMER_ID", "CUSTOMERID", "CUSTOMER_ID" },
                _ => Array.Empty<string>()
            };
        }

        /// <summary>
        /// Получает строковое значение из строки (с поиском альтернативных названий)
        /// </summary>
        private string? GetStringValue(Dictionary<string, object?> row, string columnName)
        {
            string upperName = columnName.ToUpperInvariant();
            
            if (row.TryGetValue(upperName, out object? value))
            {
                return value?.ToString()?.Trim();
            }

            var alternativeNames = GetAlternativeFieldNames(upperName);
            foreach (var altName in alternativeNames)
            {
                if (row.TryGetValue(altName, out value))
                {
                    return value?.ToString()?.Trim();
                }
            }

            var key = row.Keys.FirstOrDefault(k => 
                k.Equals(upperName, StringComparison.OrdinalIgnoreCase) ||
                k.Contains(upperName, StringComparison.OrdinalIgnoreCase) ||
                upperName.Contains(k, StringComparison.OrdinalIgnoreCase));
            
            if (key != null && row.TryGetValue(key, out value))
            {
                return value?.ToString()?.Trim();
            }

            return null;
        }

        private void CalculateTotalClients(IList<DataItem> items)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            foreach (var item in items)
            {
                item.TotalClients = string.Empty;
            }

            string GetClientCode(DataItem item) =>
                !string.IsNullOrEmpty(item.AddressId) ? item.AddressId :
                !string.IsNullOrEmpty(item.ClientKod) ? item.ClientKod :
                !string.IsNullOrEmpty(item.CustomerId) ? item.CustomerId : string.Empty;

            var grouped = items
                .Select(item => new
                {
                    Item = item,
                    Code = GetClientCode(item),
                    PriceCode = GetPriceCodeForItem(item),
                    RecordDate = item.RecordDate ?? DateTime.MinValue,
                    FileDate = TryGetFileDate(item)
                })
                .Where(x => !string.IsNullOrEmpty(x.Code))
                .GroupBy(x => new
                {
                    Code = x.Code.ToUpperInvariant(),
                    PriceCode = x.PriceCode.ToUpperInvariant()
                })
                .ToList();

            foreach (var group in grouped)
            {
                var ordered = group
                    .OrderByDescending(x => x.RecordDate)
                    .ThenByDescending(x => x.FileDate)
                    .ThenBy(x => x.Item.SourceFile, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                int total = ordered.Count;
                for (int index = 0; index < total; index++)
                {
                    ordered[index].Item.TotalClients = $"{index + 1} из {total}";
                }
            }
        }

        private DateTime TryGetFileDate(DataItem item)
        {
            if (!string.IsNullOrEmpty(item.SourcePath) && !string.IsNullOrEmpty(item.SourceFile))
            {
                try
                {
                    string fullPath = Path.Combine(item.SourcePath, item.SourceFile);
                    if (File.Exists(fullPath))
                    {
                        return File.GetLastWriteTime(fullPath);
                    }
                }
                catch
                {
                }
            }

            return DateTime.MinValue;
        }

        private static string GetPriceCodeForItem(DataItem item)
        {
            var supplier = (item.SourceName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(supplier))
            {
                return string.Empty;
            }

            var lower = supplier.ToLowerInvariant();

            if (supplier.Equals("Медчест", StringComparison.OrdinalIgnoreCase) || lower.Contains("медчест"))
            {
                return "Афарма2М";
            }
            if (supplier.Equals("Пульс", StringComparison.OrdinalIgnoreCase) || lower.Contains("пульс"))
            {
                return "Афарма2П";
            }
            if (supplier.Equals("Катрен", StringComparison.OrdinalIgnoreCase) || lower.Contains("катрен"))
            {
                return "Афарма2К";
            }
            if (lower.Contains("юг-фарм") || lower.Contains("юг фарм") || lower.Contains("юг") )
            {
                return "Афарма2Ю";
           }
            if (supplier.Equals("Фармкомплект", StringComparison.OrdinalIgnoreCase) || lower.Contains("фармкомплект"))
            {
                return "Афарма2Ф";
            }

            return supplier.ToUpperInvariant();
        }
    }
}
