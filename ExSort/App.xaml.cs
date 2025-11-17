using System.Windows;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private IReadOnlyList<DataItem> _preloadedItems = new List<DataItem>();
        private DateTime? _preloadedDateFrom;
        private DateTime? _preloadedDateTo;
        private NetworkSyncService? _networkSyncService;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Регистрируем провайдер кодировок для поддержки CP866 и других кодировок
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            // ВРЕМЕННО ОТКЛЮЧЕНО: Проверка лицензии ПЕРЕД запуском приложения
            // TODO: Включить обратно после тестирования
            /*
            if (!LicenseService.ValidateLicense())
            {
                string errorMessage = LicenseService.GetLicenseErrorMessage();
                
                MessageBox.Show(
                    errorMessage,
                    "Ошибка лицензии",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );

                Shutdown();
                return;
            }
            */

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // Показываем мануал
            var manual = new ManualWindow();
            bool? manualResult = manual.ShowDialog();

            if (manualResult != true)
            {
                Shutdown();
                return;
            }

            // Запускаем фоновую загрузку данных (сегодня и вчера = последние 2 дня
            DateTime dateTo = DateTime.Now.Date;
            DateTime dateFrom = dateTo.AddDays(-1);
            
            // Запускаем загрузку в фоне, пока показываем окно входа
            var loadingTask = PreloadDataAsync(dateFrom, dateTo);

            // Показываем окно входа (пока данные загружаются)
            var login = new LoginWindow();
            bool? loginResult = login.ShowDialog();

            if (loginResult == true)
            {
                // Ждем завершения загрузки данных
                await loadingTask;

                // Инициализируем синхронизацию с сетевым путем
                InitializeNetworkSync();

                var main = new MainWindow();
                // Передаем предзагруженные данные (даже если список пустой, даты будут установлены)
                main.SetPreloadedData(_preloadedItems, _preloadedDateFrom, _preloadedDateTo);
                // Передаем логин пользователя
                if (!string.IsNullOrEmpty(login.Username))
                {
                    main.SetCurrentUsername(login.Username);
                }
                MainWindow = main;
                main.Show();
                ShutdownMode = ShutdownMode.OnLastWindowClose;
            }
            else
            {
                Shutdown();
            }
        }

        private async Task PreloadDataAsync(DateTime dateFrom, DateTime dateTo)
        {
            try
            {
                var service = new DbfImportService();
                _preloadedItems = await service.LoadFromNetworkPathsAsync(dateFrom, dateTo);
                _preloadedDateFrom = dateFrom;
                _preloadedDateTo = dateTo;
            }
            catch (Exception ex)
            {
                // В случае ошибки просто оставляем пустой список
                System.Diagnostics.Debug.WriteLine($"[Preload] Error loading data: {ex.Message}");
                _preloadedItems = new List<DataItem>();
            }
        }

        /// <summary>
        /// Инициализирует синхронизацию файлов с сетевым путем
        /// </summary>
        private void InitializeNetworkSync()
        {
            try
            {
                var networkSyncConfig = ConfigService.Current.NetworkSync;
                
                // Проверяем, включена ли синхронизация
                if (!networkSyncConfig.Enabled || string.IsNullOrWhiteSpace(networkSyncConfig.NetworkPath))
                {
                    System.Diagnostics.Debug.WriteLine("[NetworkSync] Network synchronization is disabled or path is empty");
                    return;
                }

                System.Diagnostics.Debug.WriteLine($"[NetworkSync] Initializing network sync to: {networkSyncConfig.NetworkPath}");

                // Создаем сервис синхронизации
                _networkSyncService = new NetworkSyncService(networkSyncConfig.NetworkPath);
                
                // Инициализируем синхронизацию всех файлов
                _ = Task.Run(async () =>
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine("[NetworkSync] Starting initial sync...");
                        await _networkSyncService.InitializeSyncAsync();
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✓ Initial sync completed to {networkSyncConfig.NetworkPath}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Error during initial sync: {ex.Message}\nStackTrace: {ex.StackTrace}");
                    }
                });

                // Инициализируем отслеживание изменений конфигурации маршрутов
                RouteConfigService.InitializeWatcher();
                System.Diagnostics.Debug.WriteLine("[RouteConfig] Watcher initialized");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkSync] ✗ Error initializing network sync: {ex.Message}\nStackTrace: {ex.StackTrace}");
                
                // Показываем ошибку пользователю
                MessageBox.Show(
                    $"Не удалось инициализировать синхронизацию с сетевым путем:\n\n{ex.Message}\n\nПроверьте настройки в config.json (секция NetworkSync).",
                    "Ошибка инициализации синхронизации",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Освобождаем ресурсы синхронизации
            _networkSyncService?.Dispose();
            base.OnExit(e);
        }
    }

}
