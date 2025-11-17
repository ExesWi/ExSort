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
    /// Сервис для работы с конфигурацией маршрутов и районов
    /// </summary>
    public static class RouteConfigService
    {
        private static readonly object _lock = new object();
        private static readonly Mutex _saveMutex = new Mutex(false, @"Global\ExSortRouteConfigMutex");
        private static FileSystemWatcher? _fileWatcher;
        private static DateTime _lastWriteTime = DateTime.MinValue;
        private static RouteConfig? _cachedConfig;
        private static readonly object _cacheLock = new object();

        public static event EventHandler<RouteConfig>? ConfigChanged;

        /// <summary>
        /// Получает путь к файлу конфигурации (сетевой путь или локальный)
        /// Всегда приоритет сетевому пути, если он настроен
        /// </summary>
        private static string GetConfigPath()
        {
            // Всегда используем сетевой путь, если он настроен
            var networkSync = ConfigService.Current.NetworkSync;
            if (networkSync.Enabled && !string.IsNullOrWhiteSpace(networkSync.NetworkPath))
            {
                string networkPath = networkSync.NetworkPath.Trim().Replace('/', '\\');
                if (!networkPath.StartsWith("\\\\"))
                {
                    networkPath = "\\\\" + networkPath;
                }

                string networkFilePath = Path.Combine(networkPath, "routeconfig.json");
                
                // Всегда возвращаем сетевой путь, даже если директории нет
                // Директория будет создана при сохранении
                try
                {
                    string? directory = Path.GetDirectoryName(networkFilePath);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        // Пытаемся создать директорию, если её нет
                        if (!Directory.Exists(directory))
                        {
                            try
                            {
                                Directory.CreateDirectory(directory);
                                System.Diagnostics.Debug.WriteLine($"[RouteConfig] Created network directory: {directory}");
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[RouteConfig] Failed to create network directory: {ex.Message}");
                                // Продолжаем использовать сетевой путь, даже если не удалось создать директорию
                            }
                        }
                        
                        // ВСЕГДА возвращаем сетевой путь, если он настроен
                        return networkFilePath;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Error with network path: {ex.Message}");
                    // Продолжаем использовать сетевой путь
                    return networkFilePath;
                }
            }

            // Если сетевой путь не настроен, используем локальный
            string baseDir = AppContext.BaseDirectory;
            return Path.Combine(baseDir, "routeconfig.json");
        }

        /// <summary>
        /// Инициализирует отслеживание изменений файла конфигурации
        /// </summary>
        public static void InitializeWatcher()
        {
            lock (_lock)
            {
                if (_fileWatcher != null)
                {
                    return; // Уже инициализирован
                }

                try
                {
                    string configPath = GetConfigPath();
                    string? directory = Path.GetDirectoryName(configPath);
                    string fileName = Path.GetFileName(configPath);

                    if (string.IsNullOrEmpty(directory))
                    {
                        return;
                    }

                    // Создаем директорию, если её нет
                    if (!Directory.Exists(directory))
                    {
                        try
                        {
                            Directory.CreateDirectory(directory);
                        }
                        catch
                        {
                            // Не удалось создать директорию, выходим
                            return;
                        }
                    }

                    _fileWatcher = new FileSystemWatcher
                    {
                        Path = directory,
                        Filter = fileName,
                        NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
                    };

                    _fileWatcher.Changed += OnConfigFileChanged;
                    _fileWatcher.Created += OnConfigFileChanged;
                    _fileWatcher.EnableRaisingEvents = true;

                    // Загружаем начальное время изменения
                    if (File.Exists(configPath))
                    {
                        _lastWriteTime = File.GetLastWriteTimeUtc(configPath);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Failed to initialize watcher: {ex.Message}");
                }
            }
        }

        private static void OnConfigFileChanged(object sender, FileSystemEventArgs e)
        {
            // Задержка для завершения записи файла
            Thread.Sleep(500);

            try
            {
                string configPath = GetConfigPath();
                if (!File.Exists(configPath))
                {
                    return;
                }

                DateTime currentWriteTime = File.GetLastWriteTimeUtc(configPath);
                if (currentWriteTime <= _lastWriteTime)
                {
                    return; // Файл не изменился или это наше собственное изменение
                }

                _lastWriteTime = currentWriteTime;

                // Очищаем кеш
                lock (_cacheLock)
                {
                    _cachedConfig = null;
                }

                // Загружаем новую конфигурацию
                var newConfig = LoadInternal();
                
                // Вызываем событие об изменении
                ConfigChanged?.Invoke(null, newConfig);

                System.Diagnostics.Debug.WriteLine($"[RouteConfig] Configuration file changed, reloaded");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RouteConfig] Error handling file change: {ex.Message}");
            }
        }

        /// <summary>
        /// Загружает конфигурацию маршрутов и районов
        /// Использует кеш для оптимизации, но всегда проверяет файл при необходимости
        /// </summary>
        public static RouteConfig Load(bool forceReload = false)
        {
            // Если принудительная перезагрузка, очищаем кеш
            if (forceReload)
            {
                lock (_cacheLock)
                {
                    _cachedConfig = null;
                }
            }
            
            // Проверяем кеш
            lock (_cacheLock)
            {
                if (_cachedConfig != null)
                {
                    return _cachedConfig;
                }
            }

            var config = LoadInternal();
            
            // Сохраняем в кеш
            lock (_cacheLock)
            {
                _cachedConfig = config;
            }

            return config;
        }

        /// <summary>
        /// Внутренний метод загрузки конфигурации
        /// Всегда загружает из файла, не использует кеш
        /// </summary>
        private static RouteConfig LoadInternal()
        {
            string configPath = GetConfigPath();
            
            // Если файла нет, создаем конфигурацию по умолчанию на сетевом пути
            if (!File.Exists(configPath))
            {
                System.Diagnostics.Debug.WriteLine($"[RouteConfig] File not found at {configPath}, creating default config");
                var defaultConfig = GetDefaultConfig();
                
                // Сохраняем на сетевой путь, даже если файла нет
                try
                {
                    Save(defaultConfig);
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Default config saved to {configPath}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Failed to save default config: {ex.Message}");
                    // Возвращаем конфигурацию по умолчанию даже если не удалось сохранить
                }
                
                return defaultConfig;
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
                        var defaultConfig = GetDefaultConfig();
                        Save(defaultConfig);
                        return defaultConfig;
                    }

                    var options = new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    };

                    var config = JsonSerializer.Deserialize<RouteConfig>(json, options);
                    if (config == null || config.Routes == null || config.Routes.Count == 0)
                    {
                        var defaultConfig = GetDefaultConfig();
                        Save(defaultConfig);
                        return defaultConfig;
                    }

                    // Обновляем время последнего изменения
                    _lastWriteTime = File.GetLastWriteTimeUtc(configPath);
                    
                    return config;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Error loading (attempt {attempt}): {ex.Message}");
                    if (attempt == maxAttempts)
                    {
                        // Если не удалось загрузить, возвращаем конфигурацию по умолчанию
                        return GetDefaultConfig();
                    }
                    Thread.Sleep(100 * attempt);
                }
            }

            return GetDefaultConfig();
        }

        /// <summary>
        /// Сохраняет конфигурацию маршрутов и районов
        /// </summary>
        public static void Save(RouteConfig config)
        {
            const int timeoutMs = 60000;
            
            if (!_saveMutex.WaitOne(timeoutMs))
            {
                throw new TimeoutException("Не удалось получить блокировку для сохранения конфигурации маршрутов. Возможно, другой процесс занят.");
            }
            
            try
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

                string json = JsonSerializer.Serialize(config, options);
                string tempPath = configPath + ".tmp";
                string backupPath = configPath + ".bak";

                const int maxAttempts = 10;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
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

                        File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);

                        if (File.Exists(configPath))
                        {
                            try
                            {
                                File.Copy(configPath, backupPath, true);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[RouteConfig] Backup copy failed: {ex.Message}");
                            }

                            File.Replace(tempPath, configPath, backupPath, true);
                        }
                        else
                        {
                            File.Move(tempPath, configPath);
                        }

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

                        // Обновляем время последнего изменения и кеш
                        _lastWriteTime = File.GetLastWriteTimeUtc(configPath);
                        lock (_cacheLock)
                        {
                            _cachedConfig = config;
                        }

                        return;
                    }
                    catch (IOException ioEx) when (ioEx.Message.Contains("используется другим процессом") || 
                                                    ioEx.Message.Contains("being used by another process") ||
                                                    ioEx.Message.Contains("заблокирован") ||
                                                    ioEx.Message.Contains("locked"))
                    {
                        System.Diagnostics.Debug.WriteLine($"[RouteConfig] File locked (attempt {attempt}): {ioEx.Message}");
                        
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
                        
                        Thread.Sleep(50 * attempt);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[RouteConfig] Error saving (attempt {attempt}): {ex.Message}");
                        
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
                        
                        Thread.Sleep(50 * attempt);
                    }
                }
            }
            finally
            {
                _saveMutex.ReleaseMutex();
            }
        }

        /// <summary>
        /// Получает конфигурацию по умолчанию с текущими маршрутами и районами
        /// </summary>
        public static RouteConfig GetDefaultConfig()
        {
            var config = new RouteConfig();
            
            // Используем данные из текущего хардкода в ContractorAttributesService
            var routeDistricts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["М:0"] = new List<string> { "Ахматовский", "Байсангуровский", "Шейх-Мансуровский", "Висаитовский" },
                ["М:1"] = new List<string> { "Пригородное", "Гекало", "Чечен Аул", "Новые Атаги", "Старые Атаги", "Чири Юрт", "Дуба Юрт", "Лаха Варанды", "Шатой", "Итум Кали" },
                ["М:2"] = new List<string> { "Алхан Кала", "АлханЮрт", "Кулары", "Хамби Ирзе", "Шаами Юрт", "Закан Юрт", "Катар Юрт", "Валерик", "Гехи", "Шалажи", "Урус Мартан", "Мартан Чу", "Гой Чу", "Гойты", "Алхазурова" },
                ["М:3"] = new List<string> { "Назрань", "Сагопши", "Пседах", "Зязиков Юрт", "Ниж Ачалуки", "Верх Ачалуки", "Новый Редант", "Кантышева", "Горагорск", "Радужная", "Побединское", "Малгобек" },
                ["М:4"] = new List<string> { "Самашки", "Новый Шарой", "Давыденко", "Самашки", "Серноводск", "Ассиноновск", "Ачхой Мартан", "Сунжа", "Троицк", "Карабулак", "Плиево", "Барсуки", "Магас", "Али Юрт", "Экажево", "Сурхахи", "Яндаре", "Нестеровск" },
                ["М:5"] = new List<string> { "Петропавловская", "Ильиновская", "Толстой Юрт", "Виноградная", "Правобережное", "Червленная", "Солкушино", "Левобережная", "Фрунзенская", "Савельвская", "Калиновская", "Мекенская", "Чернокозова", "Наурская", "Алпатова", "Ищерская", "Рубежная", "Моздок" },
                ["М:6"] = new List<string> { "Надтеречный", "Первомайск", "Мекен Юрт", "Верх наур", "Ниж Наур", "Знаменск", "Бено Юрт", "Гвардейск", "Братский" },
                ["М:7"] = new List<string> { "Мескер-Юрт", "Цоци-Юрт", "Гелдаган", "Курчалой", "Майртуп", "Джигурты", "Автуры", "Сержен-Юрт", "Ведено" },
                ["М:8"] = new List<string> { "Беркат-Юрт", "Цетора-Юрт", "Бердакель", "Аргун", "Герменчуг", "Шали", "Белгатой", "Комсомольская", "Хуттуны", "Тевзана", "Махкеты", "Агишты" },
                ["М:9"] = new List<string> { "Джалка", "Нов.Энгеной", "Гудермес", "Шуани", "Браганы", "Дарбанхи", "Илсхан Юрт", "Новый Беной", "Мелчхи", "Комсомольск" },
                ["М:10"] = new List<string> { "Бачи юрт", "Ахмат Юрт", "Алерой", "Ишхой Юрт", "Ножай Юрт", "Зандак", "Симсир", "Замай Юрт", "Галайты", "Мескеты", "Беной" },
                ["М:11"] = new List<string> { "Герзель", "Нижний Грезель", "Кошкальды", "Нижний Нойбер", "Кади Юрт", "Энгель Юрт", "Верхний Нойбер", "Ойсхар" },
                ["М:12"] = new List<string> { "Чермен", "Владикавказ", "Октябрьское", "Ногир", "Михайловское", "Архонская", "Фиагдон", "Алагир", "Дигора", "Эльхотова", "Новый Батако", "Беслан" },
                ["М:13"] = new List<string> { "Кизляр", "Шелковская", "Старогладовская", "Гребенская", "ст.Новошедринск", "Карагалинская", "Краснооктябрьская", "Старощедринская", "Терекли Мектеб", "Новокохановская", "Новогеоргевка" },
                ["М:14"] = new List<string> { "Избербаш", "Первомайское", "Герга", "Дружба", "Делинчобан", "Джимкент", "Геджух", "Мамедкала", "Чинар", "Даг Огни", "Дербент", "Салик", "Маджалис" },
                ["М:15"] = new List<string> { "Махачкала", "Каспийск" },
                ["М:16"] = new List<string> { "Новый Черек", "Учкент", "Тюбе", "Шамхал", "Богатыревка", "Шамхал Термен", "Коркмаскала", "Ленинкент", "пос.Пасендер" },
                ["М:17"] = new List<string> { "Буйнакск", "Нижний Дженгутай", "Какамахи", "Леваши", "Акуша", "Сергокала", "Губден", "Гурбуки", "Карабудахкент", "Манас", "Манаскент", "Буйнакск", "Кумух", "Церхимахи" },
                ["М:18"] = new List<string> { "Эндерей Хас", "Тотурбийкала", "Бавтугай", "Стальское", "Комсомольское", "Кизили Юрт", "Султан Янги Юрт", "Зубутли Миатли", "Кокрек", "Мицалаул", "байрамаул", "Карланюрт", "Петраковское", "Бамматбек Юрт", "Куруш", "Сулевкент", "Сиух", "бамматюрт", "Осман Юрт", "Солнечное", "Цияб Цолода", "Хамавюрт", "Нурадилова", "Ярык Су" },
                ["М:19"] = new List<string> { "Хасавюрт", "Ленинаул" }
            };

            foreach (var kvp in routeDistricts.OrderBy(x => x.Key))
            {
                config.Routes.Add(new RouteInfo
                {
                    Name = kvp.Key,
                    Districts = new List<string>(kvp.Value)
                });
            }

            return config;
        }

        /// <summary>
        /// Очищает кеш конфигурации, чтобы при следующей загрузке получить свежие данные
        /// </summary>
        public static void ClearCache()
        {
            lock (_cacheLock)
            {
                _cachedConfig = null;
            }
        }

        /// <summary>
        /// Получает список всех маршрутов
        /// Всегда загружает актуальные данные из файла
        /// </summary>
        public static List<string> GetAllRoutes()
        {
            // Очищаем кеш перед загрузкой, чтобы получить свежие данные
            ClearCache();
            var config = Load();
            return config.Routes.Select(r => r.Name).OrderBy(r => r).ToList();
        }

        /// <summary>
        /// Получает список районов для указанного маршрута
        /// Всегда загружает актуальные данные из файла
        /// </summary>
        public static List<string> GetDistrictsByRoute(string route)
        {
            if (string.IsNullOrWhiteSpace(route))
            {
                return new List<string>();
            }

            // Очищаем кеш перед загрузкой, чтобы получить свежие данные
            ClearCache();
            var config = Load();
            var routeInfo = config.Routes.FirstOrDefault(r => 
                string.Equals(r.Name, route, StringComparison.OrdinalIgnoreCase));
            
            if (routeInfo != null)
            {
                return new List<string>(routeInfo.Districts);
            }

            return new List<string>();
        }
    }
}

