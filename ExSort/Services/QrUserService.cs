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
    /// Сервис для работы с пользователями QR
    /// </summary>
    public static class QrUserService
    {
        private static readonly object _lock = new object();
        private static readonly Mutex _saveMutex = new Mutex(false, @"Global\ExSortQrUserMutex");

        /// <summary>
        /// Получает путь к файлу конфигурации (сетевой путь или локальный)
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

                string networkFilePath = Path.Combine(networkPath, "qrusers.json");
                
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
                                System.Diagnostics.Debug.WriteLine($"[QrUser] Created network directory: {directory}");
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[QrUser] Failed to create network directory: {ex.Message}");
                            }
                        }
                        
                        // ВСЕГДА возвращаем сетевой путь, если он настроен
                        return networkFilePath;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[QrUser] Error with network path: {ex.Message}");
                    return networkFilePath;
                }
            }

            // Если сетевой путь не настроен, используем локальный
            string baseDir = AppContext.BaseDirectory;
            return Path.Combine(baseDir, "qrusers.json");
        }

        /// <summary>
        /// Загружает всех пользователей QR
        /// </summary>
        public static List<QrUser> LoadAll()
        {
            string configPath = GetConfigPath();
            if (!File.Exists(configPath))
            {
                return new List<QrUser>();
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
                        return new List<QrUser>();
                    }

                    var options = new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    };

                    var users = JsonSerializer.Deserialize<List<QrUser>>(json, options);
                    return users ?? new List<QrUser>();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[QrUser] Error loading (attempt {attempt}): {ex.Message}");
                    if (attempt == maxAttempts)
                    {
                        return new List<QrUser>();
                    }
                    Thread.Sleep(100 * attempt);
                }
            }

            return new List<QrUser>();
        }

        /// <summary>
        /// Сохраняет всех пользователей QR
        /// </summary>
        public static void SaveAll(List<QrUser> users)
        {
            const int timeoutMs = 60000;
            
            if (!_saveMutex.WaitOne(timeoutMs))
            {
                throw new TimeoutException("Не удалось получить блокировку для сохранения пользователей QR. Возможно, другой процесс занят.");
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

                string json = JsonSerializer.Serialize(users, options);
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
                                System.Diagnostics.Debug.WriteLine($"[QrUser] Backup copy failed: {ex.Message}");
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

                        return;
                    }
                    catch (IOException ioEx) when (ioEx.Message.Contains("используется другим процессом") || 
                                                    ioEx.Message.Contains("being used by another process") ||
                                                    ioEx.Message.Contains("заблокирован") ||
                                                    ioEx.Message.Contains("locked"))
                    {
                        System.Diagnostics.Debug.WriteLine($"[QrUser] File locked (attempt {attempt}): {ioEx.Message}");
                        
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
                        System.Diagnostics.Debug.WriteLine($"[QrUser] Error saving (attempt {attempt}): {ex.Message}");
                        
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
        /// Добавляет нового пользователя QR
        /// </summary>
        public static void AddUser(QrUser user)
        {
            var users = LoadAll();
            
            // Проверяем, не существует ли уже пользователь с таким штрих-кодом
            if (users.Any(u => string.Equals(u.Barcode, user.Barcode, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"Пользователь с штрих-кодом '{user.Barcode}' уже существует.");
            }

            users.Add(user);
            SaveAll(users);
        }

        /// <summary>
        /// Удаляет пользователя QR по штрих-коду
        /// </summary>
        public static void RemoveUser(string barcode)
        {
            var users = LoadAll();
            var user = users.FirstOrDefault(u => string.Equals(u.Barcode, barcode, StringComparison.OrdinalIgnoreCase));
            if (user != null)
            {
                users.Remove(user);
                SaveAll(users);
            }
        }
    }
}

