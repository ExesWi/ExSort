using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using ExSort.Models;

namespace ExSort.Services
{
    /// <summary>
    /// Сервис для работы с дополнительными атрибутами контрагентов
    /// </summary>
    public static class ContractorAttributesService
    {
        private static readonly object _lock = new object();
        private static readonly Mutex _saveMutex = new Mutex(false, @"Global\ExSortContractorAttributesMutex");

        private static string GetConfigPath()
        {
            return ConfigService.GetContractorAttributesConfigPath();
        }

        /// <summary>
        /// Загружает все атрибуты контрагентов
        /// </summary>
        public static List<ContractorAttributes> LoadAll()
        {
            string configPath = GetConfigPath();
            if (!File.Exists(configPath))
            {
                return new List<ContractorAttributes>();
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
                        return new List<ContractorAttributes>();
                    }

                    var options = new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    };

                    var data = JsonSerializer.Deserialize<List<ContractorAttributes>>(json, options);
                    return data ?? new List<ContractorAttributes>();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] Error loading (attempt {attempt}): {ex.Message}");
                    if (attempt == maxAttempts)
                    {
                        return new List<ContractorAttributes>();
                    }
                    Thread.Sleep(100 * attempt);
                }
            }

            return new List<ContractorAttributes>();
        }

        /// <summary>
        /// Сохраняет атрибуты контрагента
        /// </summary>
        public static void SaveAttributes(ContractorAttributes attributes)
        {
            const int timeoutMs = 60000; // 60 секунд таймаут для Mutex (увеличено для работы с 15+ ПК)
            
            if (!_saveMutex.WaitOne(timeoutMs))
            {
                throw new TimeoutException("Не удалось получить блокировку для сохранения атрибутов контрагента. Возможно, другой процесс занят.");
            }
            
            try
            {
                const int maxRetries = 20; // Увеличено для надежности при работе с 15+ ПК
                
                for (int retryCount = 0; retryCount < maxRetries; retryCount++)
                {
                    try
                    {
                        // КРИТИЧНО: Загружаем данные ПЕРЕД каждой попыткой сохранения,
                        // чтобы получить самую актуальную версию, особенно при работе с 15+ ПК
                        // Это гарантирует, что мы всегда работаем с последними данными от всех ПК
                        var allAttributes = LoadAll();
                        
                        var existing = allAttributes.FirstOrDefault(a => 
                            string.Equals(a.ContractorCode, attributes.ContractorCode, StringComparison.OrdinalIgnoreCase));

                        if (existing != null)
                        {
                            // Обновляем существующую запись
                            existing.ObjectName = attributes.ObjectName;
                            existing.Route = attributes.Route;
                            existing.Region = attributes.Region;
                        }
                        else
                        {
                            // Добавляем новую запись
                            allAttributes.Add(attributes);
                        }

                        // Сохраняем данные
                        SaveAll(allAttributes);
                        
                        // Успешно сохранили - выходим
                        return;
                    }
                    catch (IOException ioEx) when (retryCount < maxRetries - 1 && 
                                                    (ioEx.Message.Contains("используется другим процессом") || 
                                                     ioEx.Message.Contains("being used by another process") ||
                                                     ioEx.Message.Contains("заблокирован") ||
                                                     ioEx.Message.Contains("locked")))
                    {
                        // Файл все еще используется другим ПК - повторяем попытку
                        System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] Retry {retryCount + 1}/{maxRetries}: {ioEx.Message}");
                        
                        // Экспоненциальная задержка с небольшим случайным компонентом: 50-100ms, 100-200ms, ...
                        int delay = 50 * (retryCount + 1) + new Random().Next(0, 50 * (retryCount + 1));
                        Thread.Sleep(delay);
                        
                        // В следующей итерации цикла данные будут перезагружены заново
                        continue;
                    }
                    catch (Exception ex)
                    {
                        // Для других ошибок тоже делаем повторные попытки
                        if (retryCount < maxRetries - 1)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] Retry {retryCount + 1}/{maxRetries}: {ex.Message}");
                            int delay = 50 * (retryCount + 1) + new Random().Next(0, 50 * (retryCount + 1));
                            Thread.Sleep(delay);
                            continue;
                        }
                        
                        // Если это последняя попытка - пробрасываем исключение
                        throw;
                    }
                }
                
                // Если мы здесь - значит не удалось сохранить после всех попыток
                throw new IOException($"Не удалось сохранить атрибуты контрагента после {maxRetries} попыток. Возможно, файл заблокирован другими процессами.");
            }
            finally
            {
                _saveMutex.ReleaseMutex();
            }
        }

        /// <summary>
        /// Получает атрибуты контрагента по коду
        /// </summary>
        public static ContractorAttributes? GetAttributes(string contractorCode)
        {
            var allAttributes = LoadAll();
            return allAttributes.FirstOrDefault(a => 
                string.Equals(a.ContractorCode, contractorCode, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Сохраняет все атрибуты
        /// </summary>
        private static void SaveAll(List<ContractorAttributes> attributes)
        {
            string configPath = GetConfigPath();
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

            string json = JsonSerializer.Serialize(attributes, options);
            string tempPath = configPath + ".tmp";
            string backupPath = configPath + ".bak";

            const int maxAttempts = 10; // Увеличено для надежности при работе с множеством ПК
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    // Удаляем временный файл, если он остался от предыдущей попытки
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch
                        {
                            // Игнорируем ошибки удаления
                        }
                    }

                    // Записываем данные во временный файл
                    File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);

                    if (File.Exists(configPath))
                    {
                        // Создаем резервную копию перед заменой
                        try
                        {
                            File.Copy(configPath, backupPath, true);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] Backup copy failed: {ex.Message}");
                            // Продолжаем даже если резервная копия не создалась
                        }

                        // Атомарная замена файла
                        File.Replace(tempPath, configPath, backupPath, true);
                    }
                    else
                    {
                        // Если файла еще нет - просто перемещаем временный файл
                        File.Move(tempPath, configPath);
                    }

                    // Убеждаемся, что временный файл удален
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch
                        {
                            // Игнорируем ошибки удаления
                        }
                    }

                    // Успешно сохранили
                    return;
                }
                catch (IOException ioEx) when (ioEx.Message.Contains("используется другим процессом") || 
                                                ioEx.Message.Contains("being used by another process") ||
                                                ioEx.Message.Contains("заблокирован") ||
                                                ioEx.Message.Contains("locked"))
                {
                    System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] File locked (attempt {attempt}): {ioEx.Message}");
                    
                    // Очищаем временный файл
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch
                        {
                            // Игнорируем
                        }
                    }
                    
                    if (attempt == maxAttempts)
                    {
                        throw new IOException($"Не удалось сохранить файл после {maxAttempts} попыток. Файл заблокирован другим процессом.", ioEx);
                    }
                    
                    // Экспоненциальная задержка: 50ms, 100ms, 150ms, ...
                    Thread.Sleep(50 * attempt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ContractorAttributes] Error saving (attempt {attempt}): {ex.Message}");
                    
                    // Очищаем временный файл
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch
                        {
                            // Игнорируем
                        }
                    }
                    
                    if (attempt == maxAttempts)
                    {
                        throw;
                    }
                    
                    // Экспоненциальная задержка
                    Thread.Sleep(50 * attempt);
                }
            }
        }

        /// <summary>
        /// Инициализирует предопределенные списки маршрутов и регионов
        /// </summary>
        public static ContractorAttributesConfig GetDefaultConfig()
        {
            var config = new ContractorAttributesConfig();

            // Получаем маршруты из файла конфигурации
            config.Routes.AddRange(RouteConfigService.GetAllRoutes());

            // Регионы (районы) - будут заполняться динамически в зависимости от выбранного маршрута
            // Здесь оставляем пустым, так как районы зависят от маршрута
            config.Regions = new List<string>();

            return config;
        }

        /// <summary>
        /// Получает список районов для указанного маршрута
        /// </summary>
        public static List<string> GetDistrictsByRoute(string route)
        {
            return RouteConfigService.GetDistrictsByRoute(route);
        }
    }
}

