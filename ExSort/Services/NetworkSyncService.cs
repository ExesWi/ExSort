using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ExSort.Services
{
    /// <summary>
    /// Сервис для автоматической синхронизации файлов на сетевой путь
    /// </summary>
    public sealed class NetworkSyncService : IDisposable
    {
        private readonly FileSystemWatcher _configWatcher;
        private readonly FileSystemWatcher _sortStatusWatcher;
        private readonly FileSystemWatcher _driverInvoiceWatcher;
        private readonly string _networkPath;
        private readonly Timer _retryTimer;
        private bool _isDisposed = false;
        private readonly object _syncLock = new object();

        public NetworkSyncService(string networkPath)
        {
            if (string.IsNullOrWhiteSpace(networkPath))
            {
                throw new ArgumentException("Network path cannot be empty", nameof(networkPath));
            }

            // Нормализуем сетевой путь
            // Если путь начинается с "//" или "\\", оставляем как есть
            // Иначе добавляем "\\" в начало
            string normalized = networkPath.Trim().Replace('/', '\\');
            if (normalized.StartsWith("\\\\"))
            {
                _networkPath = normalized;
            }
            else if (normalized.StartsWith("\\"))
            {
                _networkPath = "\\" + normalized;
            }
            else
            {
                _networkPath = "\\\\" + normalized;
            }

            // Создаем FileSystemWatcher для config.json
            string configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (File.Exists(configPath))
            {
                _configWatcher = new FileSystemWatcher
                {
                    Path = AppContext.BaseDirectory,
                    Filter = "config.json",
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _configWatcher.Changed += OnConfigChanged;
                _configWatcher.EnableRaisingEvents = true;
            }

            // Создаем FileSystemWatcher для sortstatus.config
            string sortStatusPath = ConfigService.GetSortStatusConfigPath();
            string sortStatusDirectory = Path.GetDirectoryName(sortStatusPath) ?? AppContext.BaseDirectory;
            string sortStatusFileName = Path.GetFileName(sortStatusPath);
            
            if (Directory.Exists(sortStatusDirectory))
            {
                _sortStatusWatcher = new FileSystemWatcher
                {
                    Path = sortStatusDirectory,
                    Filter = sortStatusFileName,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _sortStatusWatcher.Changed += OnSortStatusChanged;
                _sortStatusWatcher.EnableRaisingEvents = true;
            }

            // Создаем FileSystemWatcher для driverinvoice.config
            string driverInvoicePath = DriverInvoiceConfigService.GetConfigPath();
            string driverInvoiceDirectory = Path.GetDirectoryName(driverInvoicePath) ?? AppContext.BaseDirectory;
            string driverInvoiceFileName = Path.GetFileName(driverInvoicePath);
            
            if (Directory.Exists(driverInvoiceDirectory))
            {
                _driverInvoiceWatcher = new FileSystemWatcher
                {
                    Path = driverInvoiceDirectory,
                    Filter = driverInvoiceFileName,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _driverInvoiceWatcher.Changed += OnDriverInvoiceChanged;
                _driverInvoiceWatcher.EnableRaisingEvents = true;
            }

            // Таймер для повторных попыток синхронизации
            _retryTimer = new Timer(RetrySync, null, Timeout.Infinite, Timeout.Infinite);
        }

        /// <summary>
        /// Инициализирует синхронизацию всех файлов сразу
        /// </summary>
        public async Task InitializeSyncAsync()
        {
            System.Diagnostics.Debug.WriteLine($"[NetworkSync] Initializing sync to network path: {_networkPath}");
            
            // Проверяем доступность сетевого пути перед началом синхронизации
            if (!IsNetworkPathAccessible())
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Network path {_networkPath} is not accessible during initialization");
                ShowNetworkErrorOnce($"Не удалось подключиться к сетевому пути: {_networkPath}\n\nПроверьте:\n1. Доступность компьютера WIN-HBJHJHQ75FB в сети\n2. Правильность пути в config.json (секция NetworkSync.NetworkPath)\n3. Права доступа к папке");
                return;
            }

            System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✓ Network path {_networkPath} is accessible");
            await SyncAllFilesAsync();
        }

        /// <summary>
        /// Синхронизирует все конфигурационные файлы
        /// </summary>
        private async Task SyncAllFilesAsync()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Starting sync of all files to {_networkPath}");
                
                string configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Syncing config.json from {configPath}");
                await SyncFileAsync(configPath, "config.json");
                
                string sortStatusPath = ConfigService.GetSortStatusConfigPath();
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Syncing sortstatus.config from {sortStatusPath}");
                await SyncFileAsync(sortStatusPath, "sortstatus.config");
                
                string driverInvoicePath = DriverInvoiceConfigService.GetConfigPath();
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Syncing driverinvoice.config from {driverInvoicePath}");
                await SyncFileAsync(driverInvoicePath, "driverinvoice.config");
                
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Completed sync of all files");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Error syncing all files: {ex.Message}\nStackTrace: {ex.StackTrace}");
                ShowNetworkErrorOnce($"Ошибка при синхронизации файлов:\n\n{ex.Message}");
            }
        }

        /// <summary>
        /// Проверяет доступность сетевого пути
        /// </summary>
        private bool IsNetworkPathAccessible()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Checking network path accessibility: {_networkPath}");
                
                // Для сетевых путей сначала пытаемся проверить существование директории
                if (Directory.Exists(_networkPath))
                {
                    // Если директория существует, пытаемся получить к ней доступ (прочитать список файлов)
                    try
                    {
                        var testFiles = Directory.GetFiles(_networkPath);
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✓ Network path exists and is accessible. Found {testFiles.Length} files.");
                        return true;
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Network path exists but access denied: {ex.Message}");
                        return false;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Cannot access network path: {ex.Message}");
                        return false;
                    }
                }
                
                // Если директория не существует, пытаемся создать её
                try
                {
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] Network path does not exist, attempting to create: {_networkPath}");
                    Directory.CreateDirectory(_networkPath);
                    
                    // Проверяем, что директория действительно создалась
                    if (Directory.Exists(_networkPath))
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✓ Successfully created network directory: {_networkPath}");
                        return true;
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Directory was not created: {_networkPath}");
                        return false;
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Cannot create network directory - access denied: {ex.Message}");
                    return false;
                }
                catch (DirectoryNotFoundException ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Cannot create network directory - parent directory not found: {ex.Message}");
                    return false;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Cannot create network directory: {ex.Message}");
                    return false;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Network path {_networkPath} is not accessible: {ex.Message}\nStackTrace: {ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Синхронизирует один файл на сетевой путь
        /// </summary>
        private async Task SyncFileAsync(string sourcePath, string targetFileName)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Source file does not exist: {sourcePath}");
                return;
            }

            try
            {
                // Проверяем доступность сетевого пути
                if (!IsNetworkPathAccessible())
                {
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] Network path {_networkPath} is not accessible. Cannot sync {targetFileName}");
                    // Показываем ошибку пользователю только при первой попытке
                    ShowNetworkErrorOnce($"Не удалось получить доступ к сетевому пути: {_networkPath}\n\nПроверьте:\n1. Доступность компьютера WIN-HBJHJHQ75FB в сети\n2. Права доступа к папке\n3. Правильность пути в config.json");
                    return;
                }

                // Создаем сетевую директорию, если её нет
                if (!Directory.Exists(_networkPath))
                {
                    try
                    {
                        Directory.CreateDirectory(_networkPath);
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] Created network directory: {_networkPath}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] Cannot create network directory {_networkPath}: {ex.Message}");
                        ShowNetworkErrorOnce($"Не удалось создать директорию на сетевом пути: {_networkPath}\n\nОшибка: {ex.Message}");
                        return;
                    }
                }

                string targetPath = Path.Combine(_networkPath, targetFileName);
                
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Attempting to sync {targetFileName} from {sourcePath} to {targetPath}");
                
                // Копируем файл с повторными попытками (на случай, если файл заблокирован)
                int attempts = 0;
                const int maxAttempts = 5;
                bool success = false;

                while (attempts < maxAttempts && !success)
                {
                    try
                    {
                        // Небольшая задержка перед копированием, чтобы файл был полностью записан
                        await Task.Delay(100 * (attempts + 1));

                        File.Copy(sourcePath, targetPath, true);
                        success = true;
                        
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✓ Successfully synced {targetFileName} to {targetPath}");
                        
                        // Показываем успешное сообщение только один раз
                        ShowSuccessMessageOnce($"Файл {targetFileName} успешно синхронизирован на {_networkPath}");
                    }
                    catch (IOException ex) when (ex.Message.Contains("being used by another process") || 
                                                  ex.Message.Contains("used by another process") ||
                                                  ex.Message.Contains("занят другим процессом"))
                    {
                        attempts++;
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] File {targetFileName} is locked, attempt {attempts}/{maxAttempts}");
                        if (attempts >= maxAttempts)
                        {
                            System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Failed to sync {targetFileName} after {maxAttempts} attempts: {ex.Message}");
                            ShowNetworkErrorOnce($"Не удалось синхронизировать {targetFileName}: файл заблокирован другим процессом");
                        }
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Access denied when syncing {targetFileName}: {ex.Message}");
                        ShowNetworkErrorOnce($"Отказано в доступе при синхронизации {targetFileName}:\n\n{ex.Message}\n\nПроверьте права доступа к папке {_networkPath}");
                        return;
                    }
                    catch (DirectoryNotFoundException ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Directory not found: {ex.Message}");
                        ShowNetworkErrorOnce($"Директория не найдена: {_networkPath}\n\nПроверьте правильность пути в config.json");
                        return;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Error syncing {targetFileName}: {ex.Message}\nStackTrace: {ex.StackTrace}");
                        ShowNetworkErrorOnce($"Ошибка при синхронизации {targetFileName}:\n\n{ex.Message}");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Unexpected error syncing {targetFileName}: {ex.Message}\nStackTrace: {ex.StackTrace}");
                ShowNetworkErrorOnce($"Неожиданная ошибка при синхронизации {targetFileName}:\n\n{ex.Message}");
            }
        }

        private static bool _hasShownError = false;
        private static bool _hasShownSuccess = false;
        private static readonly object _messageLock = new object();

        private void ShowNetworkErrorOnce(string message)
        {
            lock (_messageLock)
            {
                if (!_hasShownError)
                {
                    _hasShownError = true;
                    // Используем Dispatcher для показа MessageBox из фонового потока
                    System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
                    {
                        System.Windows.MessageBox.Show(
                            message,
                            "Ошибка синхронизации с сетевым путем",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Warning
                        );
                    });
                }
            }
        }

        private void ShowSuccessMessageOnce(string message)
        {
            lock (_messageLock)
            {
                if (!_hasShownSuccess)
                {
                    _hasShownSuccess = true;
                    System.Diagnostics.Debug.WriteLine($"[NetworkSync] {message}");
                }
            }
        }

        private void OnConfigChanged(object sender, FileSystemEventArgs e)
        {
            // Используем таймер для задержки, чтобы файл был полностью записан
            lock (_syncLock)
            {
                _retryTimer.Change(1000, Timeout.Infinite);
            }
            _ = Task.Run(async () =>
            {
                await Task.Delay(500); // Дополнительная задержка
                await SyncFileAsync(e.FullPath, "config.json");
            });
        }

        private void OnSortStatusChanged(object sender, FileSystemEventArgs e)
        {
            lock (_syncLock)
            {
                _retryTimer.Change(1000, Timeout.Infinite);
            }
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                await SyncFileAsync(e.FullPath, "sortstatus.config");
            });
        }

        private void OnDriverInvoiceChanged(object sender, FileSystemEventArgs e)
        {
            lock (_syncLock)
            {
                _retryTimer.Change(1000, Timeout.Infinite);
            }
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                await SyncFileAsync(e.FullPath, "driverinvoice.config");
            });
        }

        private void RetrySync(object? state)
        {
            _ = Task.Run(async () => await SyncAllFilesAsync());
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _configWatcher?.Dispose();
            _sortStatusWatcher?.Dispose();
            _driverInvoiceWatcher?.Dispose();
            _retryTimer?.Dispose();
            _isDisposed = true;
        }
    }
}

