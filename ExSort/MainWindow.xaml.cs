using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.ComponentModel;
using System;
using System.Linq;
using System.Threading.Tasks;
using ExSort.Models;
using ExSort.Services;
using System.IO;

namespace ExSort
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<DataItem> _items = new ObservableCollection<DataItem>();
        private readonly ICollectionView _view;
        private DateTime? _loadedDateFrom;
        private DateTime? _loadedDateTo;
        private string _selectedFilterField = "Все поля";
        private string _currentView = "Main";
        
        // Контрагенты
        private readonly ObservableCollection<ContractorRecord> _contractors = new ObservableCollection<ContractorRecord>();
        private readonly ICollectionView _contractorsView;
        
        // История
        private readonly ObservableCollection<HistoryRecordViewModel> _historyRecords = new ObservableCollection<HistoryRecordViewModel>();
        private readonly ICollectionView _historyView;
        
        // Водитель (накладные со статусом "Сортировка")
        private readonly ObservableCollection<HistoryRecordViewModel> _driverRecords = new ObservableCollection<HistoryRecordViewModel>();
        private readonly ICollectionView _driverView;
        
        // Общее (накладные со статусом "Сортировка")
        private readonly ObservableCollection<HistoryRecordViewModel> _commonRecords = new ObservableCollection<HistoryRecordViewModel>();
        private readonly ICollectionView _commonView;
        private bool _isCommonInitialized;
        private HashSet<string> _selectedRegions = new HashSet<string>();
        private HashSet<string> _selectedRoutes = new HashSet<string>();
        
        // Fagot 1 (накладные со статусом "Отгружен" из FTP папки "fagot1")
        private readonly ObservableCollection<HistoryRecordViewModel> _fagot1Records = new ObservableCollection<HistoryRecordViewModel>();
        private readonly ICollectionView _fagot1View;
        private System.Windows.Threading.DispatcherTimer? _fagot1RefreshTimer;
        private DateTime _fagot1LastUpdate = DateTime.MinValue;
        private bool _isFagot1Loading = false;
        private bool _fagot1Blocked = false;
        private bool _fagot1ErrorNotified = false;
        
        // Fagot 2 (накладные со статусом "Отгружен" из FTP папки "fagot2")
        private readonly ObservableCollection<HistoryRecordViewModel> _fagot2Records = new ObservableCollection<HistoryRecordViewModel>();
        private readonly ICollectionView _fagot2View;
        private System.Windows.Threading.DispatcherTimer? _fagot2RefreshTimer;
        private DateTime _fagot2LastUpdate = DateTime.MinValue;
        private bool _isFagot2Loading = false;
        private bool _fagot2Blocked = false;
        private bool _fagot2ErrorNotified = false;
        
        // Логин пользователя
        private string _currentUsername = string.Empty;

        // QR-User (пользователи, добавленные через QR-код)
        private readonly ObservableCollection<QrUser> _qrUsers = new ObservableCollection<QrUser>();
        private readonly ICollectionView _qrUsersView;

        private DateTime? _lastSuccessfulLoad;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = _items;
            _view = CollectionViewSource.GetDefaultView(_items);
            _view.Filter = FilterPredicate;
            
            // Инициализация фильтрации контрагентов
            _contractorsView = CollectionViewSource.GetDefaultView(_contractors);
            _contractorsView.Filter = ContractorsFilterPredicate;
            
            // Инициализация фильтрации истории
            _historyView = CollectionViewSource.GetDefaultView(_historyRecords);
            _historyView.Filter = HistoryFilterPredicate;
            
            // Инициализация фильтрации водителя
            _driverView = CollectionViewSource.GetDefaultView(_driverRecords);
            _driverView.Filter = DriverFilterPredicate;
            
            // Инициализация коллекции "Общее"
            _commonView = CollectionViewSource.GetDefaultView(_commonRecords);
            _commonView.Filter = CommonFilterPredicate;
            
            // Инициализация фильтрации Fagot 1
            _fagot1View = CollectionViewSource.GetDefaultView(_fagot1Records);
            _fagot1View.Filter = Fagot1FilterPredicate;
            
            // Инициализация фильтрации Fagot 2
            _fagot2View = CollectionViewSource.GetDefaultView(_fagot2Records);
            _fagot2View.Filter = Fagot2FilterPredicate;
            
            // Инициализация коллекции QR-User
            _qrUsersView = CollectionViewSource.GetDefaultView(_qrUsers);
            
            // Устанавливаем значения по умолчанию для дат: вчера и сегодня
            DateTime today = DateTime.Today;
            DateTime yesterday = today.AddDays(-1);
            if (DateFromPicker != null) DateFromPicker.SelectedDate = yesterday;
            if (DateToPicker != null) DateToPicker.SelectedDate = today;
            
            // Устанавливаем главную как активную по умолчанию
            SetActiveNavigation("Main");
            
            // Обновляем видимость элементов навигации (раздел QR-User виден только для Админ)
            UpdateNavigationVisibility();
            
            // Инициализируем таймеры для автообновления Fagot 1 и Fagot 2
            InitializeFagot1AutoRefresh();
            InitializeFagot2AutoRefresh();
            
            // Подписываемся на изменения конфигурации маршрутов
            RouteConfigService.ConfigChanged += RouteConfigService_ConfigChanged;
            
            // Обработчик для секретной функции предпросмотра наклейки (Shift+F6)
            KeyDown += MainWindow_KeyDown;
        }

        private void RouteConfigService_ConfigChanged(object? sender, Models.RouteConfig config)
        {
            // Обновляем данные в UI при изменении конфигурации
            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    // Обновляем фильтры в разделе "Общее", если они открыты
                    if (_currentView == "Common")
                    {
                        // Обновляем фильтры, если они были открыты
                        // Данные будут автоматически обновлены при следующем использовании
                        System.Diagnostics.Debug.WriteLine("[RouteConfig] Configuration changed, UI will update on next use");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RouteConfig] Error updating UI after config change: {ex.Message}");
                }
            });
        }
        
        /// <summary>
        /// Инициализирует таймер для автоматического обновления данных Fagot 1 из FTP
        /// </summary>
        private void InitializeFagot1AutoRefresh()
        {
            _fagot1RefreshTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(30) // Обновление каждые 30 секунд
            };
            _fagot1RefreshTimer.Tick += async (s, e) =>
            {
                // Обновляем только если раздел Fagot 1 видим
                if (_currentView == "Fagot1" && Fagot1Border?.Visibility == Visibility.Visible && !_fagot1Blocked)
                {
                    await LoadFagot1RecordsAsync();
                }
            };
            _fagot1RefreshTimer.Start();
        }
        
        /// <summary>
        /// Инициализирует таймер для автоматического обновления данных Fagot 2 из FTP
        /// </summary>
        private void InitializeFagot2AutoRefresh()
        {
            _fagot2RefreshTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(30) // Обновление каждые 30 секунд
            };
            _fagot2RefreshTimer.Tick += async (s, e) =>
            {
                // Обновляем только если раздел Fagot 2 видим
                if (_currentView == "Fagot2" && Fagot2Border?.Visibility == Visibility.Visible && !_fagot2Blocked)
                {
                    await LoadFagot2RecordsAsync();
                }
            };
            _fagot2RefreshTimer.Start();
        }
        
        /// <summary>
        /// Устанавливает логин текущего пользователя
        /// </summary>
        public void SetCurrentUsername(string username)
        {
            _currentUsername = username;
            if (UsernameTextBlock != null)
            {
                UsernameTextBlock.Text = username;
            }
            // Обновляем видимость элементов навигации (раздел QR-User виден только для Админ)
            UpdateNavigationVisibility();
        }

        /// <summary>
        /// Устанавливает предзагруженные данные из App.xaml.cs
        /// </summary>
        public void SetPreloadedData(System.Collections.Generic.IReadOnlyList<DataItem> items, DateTime? dateFrom, DateTime? dateTo)
        {
            // Всегда устанавливаем даты в DatePicker'ы, даже если данных нет
            _loadedDateFrom = dateFrom;
            _loadedDateTo = dateTo;
            
            if (dateFrom.HasValue)
                DateFromPicker.SelectedDate = dateFrom.Value;
            if (dateTo.HasValue)
                DateToPicker.SelectedDate = dateTo.Value;

            // Загружаем данные только если они есть
            if (items != null && items.Count > 0)
            {
                // Загружаем данные
                _items.Clear();
                
                // Сортируем данные
                var sortedList = items.OrderBy(i => i.SourceName)
                                      .ThenByDescending(i => i.RecordDate ?? DateTime.MinValue)
                                      .ThenBy(i => i.SourceFile)
                                      .ToList();
                
                // Вычисляем "Всего клиентов"
                CalculateTotalClients(sortedList);
                
                // Загружаем статусы для всех элементов
                LoadStatuses(sortedList);
                
                foreach (var item in sortedList)
                {
                    _items.Add(item);
                }
                
                if (_view != null)
                {
                    _view.Refresh();
                }
            }
            
            // Обновляем подсказку о диапазоне загруженных данных (всегда, даже если данных нет)
            UpdateDateRangeHint();
        }

        /// <summary>
        /// Загружает статусы для элементов из sortstatus.config
        /// </summary>
        private void LoadStatuses(IList<DataItem> items)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            var statusLookup = SortStatusService.GetStatusLookup();

            Parallel.ForEach(items, item =>
            {
                string clientCode = !string.IsNullOrEmpty(item.AddressId) ? item.AddressId :
                                    !string.IsNullOrEmpty(item.ClientKod) ? item.ClientKod :
                                    item.CustomerId;

                if (string.IsNullOrEmpty(clientCode))
                {
                    item.Status = "Склад";
                    return;
                }

                string lookupKey = SortStatusService.BuildLookupKey(clientCode, item.SourcePath, item.SourceFile);
                if (statusLookup.TryGetValue(lookupKey, out var record))
                {
                    item.Status = record.Status switch
                    {
                        1 => "Сортировка",
                        2 => "Отгружен",
                        _ => "Склад"
                    };
                }
                else
                {
                    item.Status = "Склад";
                }
            });
        }

        private bool FilterPredicate(object obj)
        {
            if (obj is not DataItem item)
            {
                return false;
            }

            if (SearchTextBox == null)
            {
                return true;
            }

            string search = SearchTextBox.Text?.Trim() ?? string.Empty;
            string selectedField = _selectedFilterField;
            if (!string.IsNullOrEmpty(search))
            {
                bool matches = MatchesSearch(item, selectedField, search);
                if (!matches)
                {
                    return false;
                }
            }

            return true;
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_view != null)
            {
                _view.Refresh();
            }
        }

        private void SearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (SearchBorder != null)
            {
                SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                SearchBorder.BorderThickness = new Thickness(2);
            }
            if (SearchIcon != null)
            {
                SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }

        private void SearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (SearchBorder != null)
            {
                SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                SearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (SearchIcon != null)
            {
                SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }

        private void FilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_view != null)
                {
                _view.Refresh();
                }
        }

        private async void LoadButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadFromDbfAsync();
        }

        private void SortingRefreshButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CalculateTotalClients(_items);
                LoadStatuses(_items);
                _view?.Refresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    $"Не удалось обновить данные: {ex.Message}",
                    "Ошибка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async void ShowContractorsButton_Click(object sender, RoutedEventArgs e)
        {
            var win = new ContractorsWindow { Owner = this };
            win.Show();
            await win.LoadAsync();
        }

        private void RouteConfigButton_Click(object sender, RoutedEventArgs e)
        {
            var win = new RouteConfigWindow { Owner = this };
            if (win.ShowDialog() == true)
            {
                // Конфигурация была сохранена, можно обновить данные если нужно
                MessageBox.Show(this, 
                    "Конфигурация маршрутов и районов обновлена. Изменения вступят в силу при следующем использовании.", 
                    "Информация", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
            }
        }

        private async System.Threading.Tasks.Task LoadFromDbfAsync()
        {
            try
            {
                LoadButton.IsEnabled = false;
                LoadButton.Content = "Загрузка...";

                // Используем даты из DatePicker (выбранные пользователем)
                // Если даты не выбраны, используем значения по умолчанию (вчера и сегодня)
                DateTime today = DateTime.Today;
                DateTime yesterday = today.AddDays(-1);
                
                DateTime? dateFrom = DateFromPicker?.SelectedDate;
                DateTime? dateTo = DateToPicker?.SelectedDate;

                // Если даты не выбраны, используем значения по умолчанию (вчера и сегодня)
                if (!dateFrom.HasValue)
                {
                    dateFrom = yesterday;
                    // Устанавливаем значение по умолчанию только если дата не была выбрана
                    if (DateFromPicker != null)
                    {
                        DateFromPicker.SelectedDate = dateFrom;
                    }
                }
                if (!dateTo.HasValue)
                {
                    dateTo = today;
                    // Устанавливаем значение по умолчанию только если дата не была выбрана
                    if (DateToPicker != null)
                    {
                        DateToPicker.SelectedDate = dateTo;
                    }
                }

                // Проверяем, изменился ли период загрузки - если да, принудительно перезагружаем данные
                bool periodChanged = false;
                if (_loadedDateFrom.HasValue && _loadedDateTo.HasValue)
                {
                    if (_loadedDateFrom.Value.Date != dateFrom.Value.Date || _loadedDateTo.Value.Date != dateTo.Value.Date)
                    {
                        periodChanged = true;
                    }
                }

                bool forceRescan = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift) || periodChanged;
                if (!forceRescan && _lastSuccessfulLoad.HasValue)
                {
                    var elapsed = DateTime.Now - _lastSuccessfulLoad.Value;
                    if (elapsed.TotalSeconds < 5)
                    {
                        forceRescan = true;
                    }
                }
                
                // Принудительно очищаем кеш при изменении логики обработки данных (например, для новых поставщиков)
                // Это гарантирует, что изменения в коде сразу применятся
                if (forceRescan)
                {
                    DbfImportService.ClearCache();
                }

                var importer = new DbfImportService();
                var loaded = await importer.LoadFromNetworkPathsAsync(dateFrom, dateTo, forceRescan);

                var processedItems = await Task.Run(() =>
                {
                    var sortedList = loaded
                        .OrderBy(i => i.SourceName)
                        .ThenByDescending(i => i.RecordDate ?? DateTime.MinValue)
                        .ThenBy(i => i.SourceFile)
                        .ToList();

                    CalculateTotalClients(sortedList);
                    LoadStatuses(sortedList);

                    return sortedList;
                });

                // Обновляем UI в главном потоке
                _items.Clear();

                foreach (var item in processedItems)
                {
                    _items.Add(item);
                }

                if (_view != null)
                {
                    _view.Refresh();
                }

                // Обновляем диапазон загруженных данных
                _loadedDateFrom = dateFrom;
                _loadedDateTo = dateTo;
                UpdateDateRangeHint();

                _lastSuccessfulLoad = DateTime.Now;

                // Показываем период загрузки (используются выбранные пользователем даты)
                string fromStr = dateFrom.HasValue ? dateFrom.Value.ToString("dd.MM.yyyy") : "...";
                string toStr = dateTo.HasValue ? dateTo.Value.ToString("dd.MM.yyyy") : "...";
                string dateRange = $" (период: {fromStr} - {toStr})";
                
                // Отладочная информация
                System.Diagnostics.Debug.WriteLine($"[LoadFromDbf] Loading data from {fromStr} to {toStr}, loaded {processedItems.Count} items");

                string message = processedItems.Count == 0 
                    ? $"Данные не найдены{dateRange}. Проверьте:\n- Доступность сетевых путей\n- Наличие DBF файлов в указанных директориях\n- Наличие в DBF файлах полей: CLIENT, NAMECL, ADDR_CL, POLUCH, ADDRID, CL_KOD, CUST_ID\n- Соответствие выбранному диапазону дат"
                    : $"Загружено записей: {processedItems.Count}{dateRange}";

                MessageBox.Show(this, message, loaded.Count == 0 ? "Предупреждение" : "Загрузка завершена", 
                    MessageBoxButton.OK, 
                    loaded.Count == 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                string errorMessage = $"Не удалось загрузить данные из DBF.\n\nОшибка: {ex.Message}";
                if (ex.InnerException != null)
                {
                    errorMessage += $"\nВнутренняя ошибка: {ex.InnerException.Message}";
                }
                MessageBox.Show(this, errorMessage, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                LoadButton.IsEnabled = true;
                LoadButton.Content = "Загрузить";
            }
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
                    PriceCode = GetPriceCodeForSupplier(item.SourceName),
                    RecordDate = item.RecordDate ?? DateTime.MinValue,
                    FileDate = TryGetSourceFileDate(item)
                })
                .Where(x => !string.IsNullOrEmpty(x.Code))
                .GroupBy(x => new
                {
                    Code = x.Code.ToUpperInvariant(),
                    Price = string.IsNullOrEmpty(x.PriceCode) ? (x.Item.SourceName ?? string.Empty).ToUpperInvariant() : x.PriceCode.ToUpperInvariant()
                })
                .ToList();

            Parallel.ForEach(grouped, group =>
            {
                var ordered = group
                    .OrderByDescending(x => x.RecordDate)
                    .ThenByDescending(x => x.FileDate)
                    .ThenBy(x => x.Item.SourceFile, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                int total = ordered.Count;
                for (int i = 0; i < total; i++)
                {
                    ordered[i].Item.TotalClients = $"{i + 1} из {total}";
                }
            });
        }

        private DateTime TryGetSourceFileDate(DataItem item)
        {
            if (string.IsNullOrEmpty(item.SourcePath) || string.IsNullOrEmpty(item.SourceFile))
            {
                return DateTime.MinValue;
            }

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

            return DateTime.MinValue;
        }

        private void ItemsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PrintButton != null)
            {
                PrintButton.IsEnabled = ItemsGrid.SelectedItem is DataItem;
            }
        }
        
        /// <summary>
        /// Секретная функция: предпросмотр наклейки при нажатии Shift+F6
        /// </summary>
        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            // Проверяем комбинацию Shift+F6
            if (e.Key == Key.F6 && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                // Проверяем, что мы в разделе "Главная"
                if (_currentView != "Main")
                {
                    return;
                }
                
                // Проверяем, что выбрана накладная
                if (ItemsGrid?.SelectedItem is not DataItem selected)
                {
                    return;
                }
                
                // Открываем предпросмотр наклейки
                ShowLabelPreview(selected);
                e.Handled = true;
            }
        }
        
        /// <summary>
        /// Показывает предпросмотр наклейки для выбранной накладной (без сохранения статуса)
        /// </summary>
        private async void ShowLabelPreview(DataItem selected)
        {
            try
            {
                string clientCode = !string.IsNullOrEmpty(selected.AddressId) ? selected.AddressId :
                                    !string.IsNullOrEmpty(selected.ClientKod) ? selected.ClientKod :
                                    selected.CustomerId;

                // Используем значения по умолчанию для предпросмотра
                int totalLabels = 1;
                int coldLabels = 0;
                
                // Учитываем выбранный диапазон дат
                DateTime? from = DateFromPicker.SelectedDate;
                DateTime? to = DateToPicker.SelectedDate;

                // Нумерация "Место" ведется по клиенту, ограничивается выбранным диапазоном дат
                int previousTotalLabels = SortStatusService.GetTotalPrintedForClient(clientCode, from, to);
                int previousColdLabels = SortStatusService.GetTotalColdForClient(clientCode, from, to);
                
                int cumulativeTotalLabels = previousTotalLabels + totalLabels;
                int cumulativeColdLabels = Math.Min(previousColdLabels + coldLabels, cumulativeTotalLabels);
                int startIndex = Math.Max(previousTotalLabels + 1, 1);
                int endIndex = cumulativeTotalLabels;

                var sameCodeItems = _items.Where(i =>
                    (i.AddressId == clientCode || i.ClientKod == clientCode || i.CustomerId == clientCode) &&
                    (!from.HasValue || (i.RecordDate ?? DateTime.MinValue) >= from.Value.Date) &&
                    (!to.HasValue || (i.RecordDate ?? DateTime.MaxValue) <= to.Value.Date.AddDays(1).AddTicks(-1))
                ).ToList();

                var bySupplierCounts = sameCodeItems
                    .GroupBy(i => i.SourceName)
                    .Select(g => new { Supplier = g.Key, Count = g.Count() - (g.Any(x => x == selected) ? 1 : 0) })
                    .Where(x => x.Count > 0)
                    .OrderBy(x => x.Supplier)
                    .ToList();

                string mestoDetails = string.Join(", ", bySupplierCounts.Select(x => $"+{x.Count} от {x.Supplier}"));
                string mesto = string.IsNullOrWhiteSpace(mestoDetails) ? cumulativeTotalLabels.ToString() : $"{cumulativeTotalLabels} ({mestoDetails})";

                // Пытаемся найти в контрагентах получателя по коду
                // Выполняем свежий запрос к базе данных (без кеширования)
                // В разделе "Главная" для наклейки используем NAME — ADDRESS (полное название с адресом)
                string? receiverName = null;
                bool contractorFound = false;
                try
                {
                    var match = await SqlTestRunner.FindByCodeAsync(clientCode);
                    if (match != null && !string.IsNullOrWhiteSpace(match.NAME))
                    {
                        // В РАЗДЕЛЕ "ГЛАВНАЯ" для наклейки (предпросмотр) используем NAME — ADDRESS (полное название с адресом)
                        var parts = new List<string>();
                        parts.Add(match.NAME.Trim());
                        
                        if (!string.IsNullOrWhiteSpace(match.ADDRESS))
                        {
                            parts.Add(match.ADDRESS.Trim());
                        }

                        if (parts.Count > 0)
                        {
                            receiverName = string.Join(" — ", parts);
                            contractorFound = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Preview] Contractors lookup failed: {ex.Message}");
                }

                // Формируем текст для "Получатель:" на наклейке
                // В РАЗДЕЛЕ "ГЛАВНАЯ" для наклейки (предпросмотр) используем NAME — ADDRESS (полное название с адресом)
                // Если контрагент не найден - используем только адрес из DBF
                string buyerHeaderText;
                if (contractorFound)
                {
                    buyerHeaderText = receiverName ?? string.Empty;
                }
                else
                {
                    buyerHeaderText = selected.ClientAddress ?? string.Empty;
                }

                // Получаем значения номера накладной
                string invoiceNumberDb = selected.InvoiceNumber ?? string.Empty;
                string invoiceNumberForLabel = GetInvoiceNumberForLabel(selected);
                string displayInvoiceNumber = selected.DisplayInvoiceNumber;
                string invoiceNumberForStatus = !string.IsNullOrWhiteSpace(invoiceNumberDb)
                    ? invoiceNumberDb
                    : (!string.IsNullOrWhiteSpace(displayInvoiceNumber)
                        ? displayInvoiceNumber
                        : (!string.IsNullOrWhiteSpace(invoiceNumberForLabel) ? invoiceNumberForLabel : clientCode));
                
                var labels = new List<LabelPrintModel>();
                for (int labelIndex = startIndex; labelIndex <= endIndex; labelIndex++)
                {
                    labels.Add(new LabelPrintModel
                    {
                        LabelIndex = labelIndex,
                        TotalLabels = cumulativeTotalLabels,
                        Place = mesto,
                        WhichOf = selected.TotalClients,
                        InvoiceNumber = invoiceNumberForStatus,
                        InvoiceDate = selected.RecordDate?.ToString("dd.MM.yyyy") ?? string.Empty,
                        Customer = string.Empty,
                        Cold = labelIndex <= cumulativeColdLabels ? "Да" : "Нет",
                        Supplier = selected.SourceName,
                        BuyerHeader = buyerHeaderText,
                        PriceCode = GetPriceCodeForSupplier(selected.SourceName),
                        PrintedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                    });
                }

                var preview = new LabelPreviewWindow(labels)
                {
                    Owner = this,
                    Title = "Предпросмотр наклейки (Shift+F6)"
                };
                
                // НЕ подписываемся на событие Printed - это только предпросмотр, без сохранения
                preview.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Ошибка при создании предпросмотра: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (ItemsGrid.SelectedItem is not DataItem selected)
            {
                MessageBox.Show("Выберите накладную для печати.", "Печать", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string clientCode = !string.IsNullOrEmpty(selected.AddressId) ? selected.AddressId :
                                !string.IsNullOrEmpty(selected.ClientKod) ? selected.ClientKod :
                                selected.CustomerId;

            // Нумерация "Место" ведется по клиенту, ограничивается выбранным диапазоном дат
            DateTime? fromFilter = DateFromPicker.SelectedDate;
            DateTime? toFilter = DateToPicker.SelectedDate;
            int previousTotalLabels = SortStatusService.GetTotalPrintedForClient(clientCode, fromFilter, toFilter);
            int previousColdLabels = SortStatusService.GetTotalColdForClient(clientCode, fromFilter, toFilter);

            // Проверяем статус накладной
            // Разрешаем печать накладных со статусом "Склад" (0 или null) и "Сортировка" (1)
            // Запрещаем печать только для накладных со статусом "Отгружен" (2)
            var status = SortStatusService.GetStatus(clientCode, selected.SourcePath, selected.SourceFile);
            if (status.HasValue && status.Value == 2)
            {
                MessageBox.Show(
                    "Эта накладная уже была распечатана и имеет статус 'Отгружен'. Повторная печать невозможна.",
                    "Печать недоступна",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var optionsWindow = new PrintOptionsWindow()
            {
                Owner = this
            };
            if (optionsWindow.ShowDialog() != true)
            {
                return;
            }

            int totalLabels = optionsWindow.TotalLabels;
            int coldLabels = Math.Min(optionsWindow.ColdLabels, totalLabels);
            int cumulativeTotalLabels = previousTotalLabels + totalLabels;
            int cumulativeColdLabels = Math.Min(previousColdLabels + coldLabels, cumulativeTotalLabels);
            int startIndex = Math.Max(previousTotalLabels + 1, 1);
            int endIndex = cumulativeTotalLabels;

            DateTime? from = DateFromPicker.SelectedDate;
            DateTime? to = DateToPicker.SelectedDate;

            var sameCodeItems = _items.Where(i =>
                (i.AddressId == clientCode || i.ClientKod == clientCode || i.CustomerId == clientCode) &&
                (!from.HasValue || (i.RecordDate ?? DateTime.MinValue) >= from.Value.Date) &&
                (!to.HasValue || (i.RecordDate ?? DateTime.MaxValue) <= to.Value.Date.AddDays(1).AddTicks(-1))
            ).ToList();

            var bySupplierCounts = sameCodeItems
                .GroupBy(i => i.SourceName)
                .Select(g => new { Supplier = g.Key, Count = g.Count() - (g.Any(x => x == selected) ? 1 : 0) })
                .Where(x => x.Count > 0)
                .OrderBy(x => x.Supplier)
                .ToList();

            string mestoDetails = string.Join(", ", bySupplierCounts.Select(x => $"+{x.Count} от {x.Supplier}"));
            string mesto = string.IsNullOrWhiteSpace(mestoDetails) ? cumulativeTotalLabels.ToString() : $"{cumulativeTotalLabels} ({mestoDetails})";

            // Пытаемся найти в контрагентах получателя по коду
            // Выполняем свежий запрос к базе данных (без кеширования)
            // Кеш DBF файлов НЕ влияет на данные контрагентов - они всегда загружаются из SQL базы
            // Это гарантирует актуальные данные даже если контрагент был обновлён после первой печати
            // В РАЗДЕЛЕ "ГЛАВНАЯ" для наклейки используем NAME — ADDRESS (полное название с адресом)
            // Для сохранения в sortstatus.config используем только NAME (для разделов "Общее" и "Водитель")
            string? receiverName = null;
            string? receiverNameOnly = null; // Только NAME (без адреса) для сохранения в статус
            bool contractorFound = false;
            string region = string.Empty;
            string route = string.Empty;
            try
            {
                var match = await SqlTestRunner.FindByCodeAsync(clientCode);
                if (match != null && !string.IsNullOrWhiteSpace(match.NAME))
                {
                    // Сохраняем только NAME (без адреса) для сохранения в статус
                    receiverNameOnly = match.NAME.Trim();
                    
                    // В РАЗДЕЛЕ "ГЛАВНАЯ" для наклейки используем NAME — ADDRESS (полное название с адресом)
                    var parts = new List<string>();
                    parts.Add(match.NAME.Trim());
                    
                    if (!string.IsNullOrWhiteSpace(match.ADDRESS))
                    {
                        parts.Add(match.ADDRESS.Trim());
                    }

                    if (parts.Count > 0)
                    {
                        receiverName = string.Join(" — ", parts);
                        contractorFound = true;
                    }

                    // Получаем дополнительные атрибуты контрагента (регион и маршрут)
                    var attributes = ContractorAttributesService.GetAttributes(clientCode);
                    if (attributes != null)
                    {
                        region = attributes.Region ?? string.Empty;
                        route = attributes.Route ?? string.Empty;
                    }
                }
            }
            catch (Exception ex)
            {
                // В случае ошибки соединения оставляем исходное значение
                System.Diagnostics.Debug.WriteLine($"[Print] Contractors lookup failed: {ex.Message}");
            }

            // Формируем текст для "Получатель:" на наклейке
            // В РАЗДЕЛЕ "ГЛАВНАЯ" используем NAME — ADDRESS (полное название с адресом) для наклейки
            // Если контрагент не найден - используем только адрес из DBF
            string buyerHeaderText;
            if (contractorFound)
            {
                // Контрагент найден - используем NAME — ADDRESS для наклейки в разделе "Главная"
                buyerHeaderText = receiverName ?? string.Empty;
            }
            else
            {
                // Контрагент не найден - используем только адрес из DBF
                buyerHeaderText = selected.ClientAddress ?? string.Empty;
            }
            
            // Для сохранения в sortstatus.config используем только NAME (без адреса)
            // Это нужно для отображения в разделах "Общее" и "Водитель"
            string receiverForStatus = contractorFound && !string.IsNullOrWhiteSpace(receiverNameOnly) 
                ? receiverNameOnly 
                : buyerHeaderText;

            // Получаем значения номера накладной
            string invoiceNumberDb = selected.InvoiceNumber ?? string.Empty;
            string invoiceNumberForLabel = GetInvoiceNumberForLabel(selected);
            string displayInvoiceNumber = selected.DisplayInvoiceNumber;
            string invoiceNumberForStatus = !string.IsNullOrWhiteSpace(invoiceNumberDb)
                ? invoiceNumberDb
                : (!string.IsNullOrWhiteSpace(displayInvoiceNumber)
                    ? displayInvoiceNumber
                    : (!string.IsNullOrWhiteSpace(invoiceNumberForLabel) ? invoiceNumberForLabel : clientCode));
            
            var labels = new List<LabelPrintModel>();
            for (int labelIndex = startIndex; labelIndex <= endIndex; labelIndex++)
            {
                labels.Add(new LabelPrintModel
                {
                    LabelIndex = labelIndex,
                    TotalLabels = cumulativeTotalLabels,
                    Place = mesto,
                    WhichOf = selected.TotalClients,
                    InvoiceNumber = invoiceNumberForStatus,
                    InvoiceDate = selected.RecordDate?.ToString("dd.MM.yyyy") ?? string.Empty,
                    Customer = string.Empty,
                    Cold = labelIndex <= cumulativeColdLabels ? "Да" : "Нет",
                    Supplier = selected.SourceName,
                    BuyerHeader = buyerHeaderText,
                    PriceCode = GetPriceCodeForSupplier(selected.SourceName),
                    PrintedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                });
            }

            var preview = new LabelPreviewWindow(labels)
            {
                Owner = this
            };

            // Подписываемся на событие успешной печати
            preview.Printed += async (s, args) =>
            {
                // Сохраняем статус накладной как "Сортировка" (1)
                var statusRecord = new SortStatusRecord
                {
                    ClientCode = clientCode,
                    Supplier = selected.SourceName,
                    RecordDate = selected.RecordDate?.ToString("dd.MM.yyyy") ?? string.Empty,
                    SourcePath = selected.SourcePath,
                    SourceFile = selected.SourceFile,
                    Receiver = receiverForStatus, // Сохраняем только NAME (без адреса) для разделов "Общее" и "Водитель"
                    TotalLabels = totalLabels,
                    ColdLabels = coldLabels,
                    WhichOf = selected.TotalClients,
                    Status = 1, // "Сортировка"
                    Username = _currentUsername, // Логин пользователя, который распечатал
                    PrintedAt = DateTime.Now,
                    InvoiceNumber = invoiceNumberForStatus,
                    Region = region,
                    Route = route
                };

                try
                {
                    var savedRecord = SortStatusService.SaveStatus(statusRecord);

                    UpdateHistoryAndDriverCollections(savedRecord);
                    LoadHistoryAsync();
                    LoadDriverRecordsAsync();
                    UpdateDriverCalculation(); // Обновляем расчет наклеек за сегодня

                    // Обновляем статус в UI
                    selected.Status = "Сортировка";
                if (_view != null)
                {
                    _view.Refresh();
                }

                    MessageBox.Show(
                        "Накладная успешно распечатана. Статус изменен на 'Сортировка'. Для отправки на FTP используйте кнопку \"Отправить на FTP Fagot2\" в разделе \"Водитель\".",
                        "Печать завершена",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                    System.Diagnostics.Debug.WriteLine($"[Print] Error saving status: {ex.Message}");
                    MessageBox.Show(
                        $"Накладная распечатана, но не удалось сохранить статус: {ex.Message}",
                        "Предупреждение",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
            }
            };

            preview.ShowDialog();
        }

        private static string GetPriceCodeForSupplier(string? supplier)
        {
            if (string.IsNullOrWhiteSpace(supplier)) return string.Empty;
            var s = supplier.Trim();
            if (s.Equals("Медчест", StringComparison.OrdinalIgnoreCase)) return "Афарма2М";
            if (s.Equals("Пульс", StringComparison.OrdinalIgnoreCase)) return "Афарма2П";
            if (s.Equals("Катрен", StringComparison.OrdinalIgnoreCase)) return "Афарма2К";
            if (s.Equals("Юг", StringComparison.OrdinalIgnoreCase) || s.Equals("Юг-фарм", StringComparison.OrdinalIgnoreCase) || s.Equals("Юг-фарм", StringComparison.OrdinalIgnoreCase)) return "Афарма2Ю";
            if (s.Equals("Фармкомплект", StringComparison.OrdinalIgnoreCase)) return "Афарма2Ф";
            if (s.Equals("Агроресурс", StringComparison.OrdinalIgnoreCase) || s.Equals("Агроресурсы", StringComparison.OrdinalIgnoreCase)) return "Афарма2А";

            // На случай вариаций в названии - contains
            var si = s.ToLowerInvariant();
            if (si.Contains("медчест")) return "Афарма2М";
            if (si.Contains("пульс")) return "Афарма2П";
            if (si.Contains("катрен")) return "Афарма2К";
            if (si.Contains("юг-фарм") || si.Contains("югф") || si.Contains("юг фарм") || si.Contains("юг")) return "Афарма2Ю";
            if (si.Contains("фармкомплект")) return "Афарма2Ф";
            if (si.Contains("агроресурс")) return "Афарма2А";
            return string.Empty;
        }

        /// <summary>
        /// Обновляет подсказку о диапазоне загруженных данных
        /// </summary>
        private void UpdateDateRangeHint()
        {
            if (DateRangeHint == null) return;

            if (_loadedDateFrom.HasValue && _loadedDateTo.HasValue)
            {
                string fromStr = _loadedDateFrom.Value.ToString("dd.MM.yyyy");
                string toStr = _loadedDateTo.Value.ToString("dd.MM.yyyy");
                DateRangeHint.Text = $"Загружено: {fromStr} - {toStr} ({_items.Count} записей)";
            }
            else if (_items.Count > 0)
            {
                DateRangeHint.Text = $"Загружено: {_items.Count} записей";
            }
            else
            {
                DateRangeHint.Text = "";
            }
        }

        private string GetFieldValue(DataItem item, string selectedField)
        {
            switch (selectedField)
            {
                case "Источник": return item.SourceName;
                case "Статус": return item.Status;
                case "Адрес клиента": return item.ClientAddress;
                case "Код клиента": return item.AddressId;
                case "Код клиента (CL_KOD)": return item.ClientKod;
                case "ID клиента": return item.CustomerId;
                case "Номер накладной": 
                    {
                        // Для Пульса номер накладной в PulseINum, для остальных в InvoiceNumber
                        string sourceUpper = (item.SourceName ?? string.Empty).ToUpperInvariant();
                        if (sourceUpper.Contains("ПУЛЬС"))
                        {
                            return item.PulseINum ?? string.Empty;
                        }
                        // Для Агроресурса и других - в InvoiceNumber
                        return item.InvoiceNumber ?? string.Empty;
                    }
                case "Номер накладной и код клиента": return GetInvoiceNumberForLabel(item);
                case "Дата записи": return item.RecordDate?.ToString("dd.MM.yyyy") ?? string.Empty;
                case "Путь": return item.SourcePath;
                case "Файл": return item.SourceFile;
                case "Все поля":
                default:
                    {
                        // Для Пульса добавляем PulseINum, для остальных InvoiceNumber
                        string sourceUpper = (item.SourceName ?? string.Empty).ToUpperInvariant();
                        string invoiceNumber = sourceUpper.Contains("ПУЛЬС") 
                            ? (item.PulseINum ?? string.Empty)
                            : (item.InvoiceNumber ?? string.Empty);
                        
                        return string.Join(" ", new[]
                        {
                            item.SourceName,
                            item.Status,
                            item.ClientAddress,
                            item.AddressId,
                            item.ClientKod,
                            item.CustomerId,
                            invoiceNumber,
                            item.RecordDate?.ToString("dd.MM.yyyy"),
                            item.SourcePath,
                            item.SourceFile
                        }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    }
            }
        }

        private bool MatchesSearch(DataItem item, string selectedField, string search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return true;
            }

            if (selectedField == "Все поля")
            {
                // Для Пульса номер накладной в PulseINum, для остальных в InvoiceNumber
                string sourceUpper = (item.SourceName ?? string.Empty).ToUpperInvariant();
                string invoiceNumber = sourceUpper.Contains("ПУЛЬС") 
                    ? (item.PulseINum ?? string.Empty)
                    : (item.InvoiceNumber ?? string.Empty);
                
                return
                    (item.SourceName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.Status?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.ClientAddress?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.AddressId?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.ClientKod?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.CustomerId?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (invoiceNumber?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.RecordDate?.ToString("dd.MM.yyyy")?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.SourcePath?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                    (item.SourceFile?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
            }

            string value = GetFieldValue(item, selectedField);
            return value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
        }

        private void FilterButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                button.ContextMenu.IsOpen = true;
            }
        }

        private void FilterMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.Tag is string fieldName)
            {
                _selectedFilterField = fieldName;
                
                // Обновляем галочки в меню
                if (menuItem.Parent is ContextMenu contextMenu)
        {
                    foreach (MenuItem item in contextMenu.Items.OfType<MenuItem>())
                    {
                        item.IsChecked = item == menuItem;
                    }
                }
                
                // Обновляем текст кнопки
                if (FilterButton != null)
                {
                    FilterButton.Content = $"Фильтр: {fieldName}";
                }
                
            if (_view != null)
            {
                _view.Refresh();
            }
            }
        }

        private void FilterStatusMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.Tag is string statusValue)
            {
                // Фильтруем по полю "Статус" и значению из меню
                _selectedFilterField = "Статус";

                if (FilterButton != null)
                {
                    FilterButton.Content = $"Фильтр: Статус = {statusValue}";
                }

                if (SearchTextBox != null)
                {
                    SearchTextBox.Text = statusValue;
                }

            if (_view != null)
            {
                _view.Refresh();
                }
            }
        }

        private void DatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            // Обновляем подсказку о диапазоне при изменении дат
            UpdateDateRangeHint();
        }

        private void ClearDatesButton_Click(object sender, RoutedEventArgs e)
        {
            DateFromPicker.SelectedDate = null;
            DateToPicker.SelectedDate = null;
            _loadedDateFrom = null;
            _loadedDateTo = null;
            UpdateDateRangeHint();
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string viewName)
            {
                SetActiveNavigation(viewName);
            }
        }

        private void SetActiveNavigation(string viewName)
        {
            _currentView = viewName;

            // Сбрасываем выделение всех кнопок
            if (NavMainButton != null) NavMainButton.Tag = "Main";
            if (NavContractorsButton != null) NavContractorsButton.Tag = "Contractors";
            if (NavHistoryButton != null) NavHistoryButton.Tag = "History";
            if (NavDriverButton != null) NavDriverButton.Tag = "Driver";
            if (NavCommonButton != null) NavCommonButton.Tag = "Common";
            if (NavFagot1Button != null) NavFagot1Button.Tag = "Fagot1";
            if (NavFagot2Button != null) NavFagot2Button.Tag = "Fagot2";
            if (NavReferenceButton != null) NavReferenceButton.Tag = "Reference";
            if (NavQrUserButton != null) NavQrUserButton.Tag = "QrUser";

            // Устанавливаем выделение активной кнопки
            Button? activeButton = viewName switch
            {
                "Main" => NavMainButton,
                "Contractors" => NavContractorsButton,
                "History" => NavHistoryButton,
                "Driver" => NavDriverButton,
                "Common" => NavCommonButton,
                "Fagot1" => NavFagot1Button,
                "Fagot2" => NavFagot2Button,
                "Reference" => NavReferenceButton,
                "QrUser" => NavQrUserButton,
                _ => null
            };

            if (activeButton != null)
            {
                activeButton.Tag = "Selected";
            }

            // Переключаем видимость контента
            switch (viewName)
            {
                case "Main":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Visible;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Visible;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    break;
                case "Contractors":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Visible;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймер автообновления Fagot 2
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    // Загружаем контрагентов, если еще не загружены
                    if (_contractors.Count == 0)
                    {
                        LoadContractorsAsync();
                    }
                    break;
                case "History":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Visible;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    // Загружаем историю, если еще не загружена
                    if (_historyRecords.Count == 0)
                    {
                        LoadHistoryAsync();
                    }
                    break;
                case "Driver":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Visible;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    // Загружаем накладные для водителя, если еще не загружены
                    if (_driverRecords.Count == 0)
                    {
                        LoadDriverRecordsAsync();
                    }
                    break;
                case "Common":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Visible;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    InitializeCommonSection();
                    LoadCommonRecords(CommonFromDatePicker?.SelectedDate, CommonToDatePicker?.SelectedDate);
                    break;
                case "Fagot1":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Visible;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймер автообновления Fagot 2
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    break;
                case "Fagot2":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Visible;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймер автообновления Fagot 1
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    // Загружаем накладные для Fagot 2 из FTP (папка fagot2)
                    LoadFagot2RecordsAsync();
                    // Запускаем таймер автообновления, если он остановлен
                    if (_fagot2RefreshTimer != null && !_fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Start();
                    }
                    break;
                case "Reference":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Collapsed;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    break;
                case "QrUser":
                    if (MainDataBorder != null) MainDataBorder.Visibility = Visibility.Collapsed;
                    if (MainControlPanel != null) MainControlPanel.Visibility = Visibility.Collapsed;
                    if (ContractorsBorder != null) ContractorsBorder.Visibility = Visibility.Collapsed;
                    if (HistoryBorder != null) HistoryBorder.Visibility = Visibility.Collapsed;
                    if (DriverBorder != null) DriverBorder.Visibility = Visibility.Collapsed;
                    if (CommonBorder != null) CommonBorder.Visibility = Visibility.Collapsed;
                    if (Fagot1Border != null) Fagot1Border.Visibility = Visibility.Collapsed;
                    if (Fagot2Border != null) Fagot2Border.Visibility = Visibility.Collapsed;
                    if (ReferenceBorder != null) ReferenceBorder.Visibility = Visibility.Collapsed;
                    if (QrUserBorder != null) QrUserBorder.Visibility = Visibility.Visible;
                    if (ContentArea != null) ContentArea.Visibility = Visibility.Collapsed;
                    // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
                    if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                    {
                        _fagot1RefreshTimer.Stop();
                    }
                    if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                    {
                        _fagot2RefreshTimer.Stop();
                    }
                    // Загружаем пользователей QR
                    LoadQrUsers();
                    break;
                }
        }

        // Методы для работы с контрагентами
        private async void LoadContractorsAsync()
        {
            try
            {
                var contractors = await SqlTestRunner.RunAsync();
                _contractors.Clear();
                foreach (var contractor in contractors)
                {
                    _contractors.Add(contractor);
                }
                if (ContractorsGrid != null)
                {
                    ContractorsGrid.ItemsSource = _contractorsView;
                }
                if (_contractorsView != null)
                {
                    _contractorsView.Refresh();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Не удалось загрузить контрагентов: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool ContractorsFilterPredicate(object obj)
        {
            if (obj is not ContractorRecord contractor)
            {
                return false;
            }

            if (ContractorsSearchTextBox == null)
            {
                return true;
            }

            string search = ContractorsSearchTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(search))
            {
                return true;
            }

            // Поиск по всем полям контрагента
            return
                (contractor.ID_CONTRACTOR.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (contractor.NAME?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (contractor.FULL_NAME?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (contractor.ADDRESS?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (contractor.PHONE?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (contractor.CODE?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        private void ContractorsSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_contractorsView != null)
            {
                _contractorsView.Refresh();
            }
        }

        private void ContractorsSearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (ContractorsSearchBorder != null)
            {
                ContractorsSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                ContractorsSearchBorder.BorderThickness = new Thickness(2);
            }
            if (ContractorsSearchIcon != null)
            {
                ContractorsSearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }

        private void ContractorsSearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (ContractorsSearchBorder != null)
            {
                ContractorsSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                ContractorsSearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (ContractorsSearchIcon != null)
            {
                ContractorsSearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }

        private void ContractorsGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (ContractorsAttributesButton != null)
            {
                ContractorsAttributesButton.IsEnabled = ContractorsGrid?.SelectedItem != null;
            }
        }

        private void ContractorsAttributesButton_Click(object sender, RoutedEventArgs e)
        {
            if (ContractorsGrid?.SelectedItem is not ContractorRecord selected)
            {
                MessageBox.Show(this, "Выберите контрагента", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var attributesWindow = new ContractorAttributesWindow(selected)
            {
                Owner = this
            };
            attributesWindow.ShowDialog();
        }

        // Методы для работы с историей
        private async void LoadHistoryAsync()
        {
            try
            {
                var records = SortStatusService.LoadAll();
                _historyRecords.Clear();
                
                // Конвертируем в ViewModel с StatusText
                foreach (var record in records.OrderByDescending(r => r.RecordDate))
                {
                    _historyRecords.Add(new HistoryRecordViewModel(record));
                }
                
                if (HistoryGrid != null)
                {
                    HistoryGrid.ItemsSource = _historyView;
                }
                if (_historyView != null)
                {
                    _historyView.Refresh();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Не удалось загрузить историю: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool HistoryFilterPredicate(object obj)
        {
            if (obj is not HistoryRecordViewModel record)
            {
                return false;
            }

            if (HistorySearchTextBox == null)
            {
                return true;
            }

            string search = HistorySearchTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(search))
            {
                return true;
            }

            // Поиск по всем полям истории
            return
                (record.ClientCode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Supplier?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.RecordDate?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Receiver?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.TotalLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.ColdLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.StatusText?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.WhichOf?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.SourceFile?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Username?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }
        
        private void HistorySearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_historyView != null)
            {
                _historyView.Refresh();
            }
        }
 
        private void HistorySearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (HistorySearchBorder != null)
            {
                HistorySearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                HistorySearchBorder.BorderThickness = new Thickness(2);
            }
            if (HistorySearchIcon != null)
            {
                HistorySearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }
 
        private void HistorySearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (HistorySearchBorder != null)
            {
                HistorySearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                HistorySearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (HistorySearchIcon != null)
            {
                HistorySearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }
        
        // Методы для работы с водителем
        private async void LoadDriverRecordsAsync()
        {
            try
            {
                // Загружаем данные из файла заново, чтобы получить самые свежие значения
                // Добавляем задержку для сетевых файлов
                await System.Threading.Tasks.Task.Delay(500);
                
                // LoadAll() всегда читает файл напрямую, без кеширования
                var records = SortStatusService.LoadAll();
                
                // Фильтруем только записи со статусом "Сортировка" (Status = 1)
                var sortedRecords = records
                    .Where(r => r.Status == 1)
                    .OrderByDescending(r => r.RecordDate)
                    .ToList();
                
                // Создаем словарь для быстрого поиска существующих записей
                var existingRecordsDict = _driverRecords
                    .ToDictionary(vm => GetRecordKey(vm.ClientCode, vm.SourcePath, vm.SourceFile), vm => vm);
                
                // Создаем словарь для новых записей из файла
                var newRecordsDict = sortedRecords
                    .ToDictionary(r => GetRecordKey(r.ClientCode, r.SourcePath, r.SourceFile), r => r);
                
                // Обновляем существующие записи или добавляем новые
                var recordsToRemove = new List<HistoryRecordViewModel>();
                foreach (var viewModel in _driverRecords.ToList())
                {
                    string key = GetRecordKey(viewModel.ClientCode, viewModel.SourcePath, viewModel.SourceFile);
                    if (newRecordsDict.TryGetValue(key, out var newRecord))
                    {
                        // Не перезаписываем TotalLabels и ColdLabels, если они были изменены пользователем
                        
                        // Обновляем только другие поля из новой записи
                        viewModel.StatusText = newRecord.Status == 1 ? "Сортировка" : "Склад";
                        viewModel.Username = newRecord.Username ?? string.Empty;
                        viewModel.Region = newRecord.Region ?? string.Empty;
                        viewModel.Route = newRecord.Route ?? string.Empty;
                        
                        // TotalLabels и ColdLabels не обновляем из файла, чтобы сохранить изменения пользователя
                    }
                    else
                    {
                        // Запись больше не существует в файле - удаляем
                        recordsToRemove.Add(viewModel);
                    }
                }
                
                // Удаляем записи, которых больше нет
                foreach (var toRemove in recordsToRemove)
                {
                    _driverRecords.Remove(toRemove);
                }
                
                // Добавляем новые записи
                foreach (var record in sortedRecords)
                {
                    string key = GetRecordKey(record.ClientCode, record.SourcePath, record.SourceFile);
                    if (!existingRecordsDict.ContainsKey(key))
                    {
                        _driverRecords.Add(new HistoryRecordViewModel(record));
                    }
                }
                
                // Сортируем коллекцию
                var sortedList = _driverRecords
                    .OrderByDescending(vm => vm.RecordDate)
                    .ToList();
                _driverRecords.Clear();
                foreach (var item in sortedList)
                {
                    _driverRecords.Add(item);
                }
                
                if (DriverGrid != null)
                {
                    DriverGrid.ItemsSource = _driverView;
                }
                if (_driverView != null)
                {
                    _driverView.Refresh();
                }

                // Обновляем расчет наклеек за сегодня
                UpdateDriverCalculation();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Не удалось загрузить накладные для водителя: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        
        /// <summary>
        /// Создает ключ для идентификации записи
        /// </summary>
        private string GetRecordKey(string? clientCode, string? sourcePath, string? sourceFile)
        {
            return $"{clientCode ?? string.Empty}|{sourcePath ?? string.Empty}|{sourceFile ?? string.Empty}";
        }

        /// <summary>
        /// Обновляет расчет количества наклеек, распечатанных за сегодня
        /// </summary>
        private void UpdateDriverCalculation()
        {
            try
            {
                if (DriverCalculationText == null)
                {
                    return;
                }

                var today = DateTime.Today;
                var records = SortStatusService.LoadAll();

                // Считаем все наклейки (TotalLabels), которые были распечатаны сегодня
                // Учитываем записи с PrintedAt за сегодня, независимо от статуса
                int totalLabelsToday = records
                    .Where(r => r.PrintedAt.HasValue && r.PrintedAt.Value.Date == today)
                    .Sum(r => r.TotalLabels);

                // Также считаем количество накладных
                int invoicesCount = records
                    .Where(r => r.PrintedAt.HasValue && r.PrintedAt.Value.Date == today)
                    .Count();

                DriverCalculationText.Text = $"Всего наклеек распечатано за сегодня: {totalLabelsToday} (из {invoicesCount} накладных)";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DriverCalculation] Error updating calculation: {ex.Message}");
                if (DriverCalculationText != null)
                {
                    DriverCalculationText.Text = "Ошибка расчета";
                }
            }
        }

        private bool DriverFilterPredicate(object obj)
        {
            if (obj is not HistoryRecordViewModel record)
            {
                return false;
            }

            if (DriverSearchTextBox == null)
            {
                return true;
            }

            string search = DriverSearchTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(search))
            {
                return true;
            }

            // Поиск по всем полям накладных для водителя
            return
                (record.ClientCode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Supplier?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.RecordDate?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Receiver?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.TotalLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.ColdLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.WhichOf?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.SourceFile?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Username?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        private void DriverSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_driverView != null)
            {
                _driverView.Refresh();
            }
        }

        private void DriverSearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (DriverSearchBorder != null)
            {
                DriverSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                DriverSearchBorder.BorderThickness = new Thickness(2);
            }
            if (DriverSearchIcon != null)
            {
                DriverSearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }

        private void DriverSearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (DriverSearchBorder != null)
            {
                DriverSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                DriverSearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (DriverSearchIcon != null)
            {
                DriverSearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }

        // Методы для работы с Fagot 1
        private async Task LoadFagot1RecordsAsync(bool force = false)
        {
            // Предотвращаем множественные одновременные загрузки
            if (_isFagot1Loading || (_fagot1Blocked && !force))
            {
                return;
            }

            _isFagot1Loading = true;
            try
            {
                // Обновляем индикатор загрузки
                UpdateFagot1LoadingState(true);
                
                // Загружаем накладные со статусом "Отгружен" из FTP папки fagot1
                var ftpRecords = await FtpService.DownloadShippedInvoicesAsync("fagot1");
                _fagot1Blocked = false;
                _fagot1ErrorNotified = false;
                _fagot1Records.Clear();
                
                // Конвертируем в ViewModel
                foreach (var record in ftpRecords)
                {
                    _fagot1Records.Add(new HistoryRecordViewModel(record));
                }
                
                if (Fagot1Grid != null)
                {
                    Fagot1Grid.ItemsSource = _fagot1View;
                }
                if (_fagot1View != null)
                {
                    _fagot1View.Refresh();
                }
                
                // Обновляем время последнего обновления
                _fagot1LastUpdate = DateTime.Now;
                UpdateFagot1LastUpdateText();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Fagot1] Error loading records: {ex.Message}");
                _fagot1Blocked = true;
                if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
                {
                    _fagot1RefreshTimer.Stop();
                }
                // Не показываем MessageBox при автообновлении, только логируем
                if (_fagot1Records.Count == 0 && !_fagot1ErrorNotified)
                {
                    _fagot1ErrorNotified = true;
                    // Показываем ошибку только если данных еще нет
                    MessageBox.Show(this, $"Не удалось загрузить накладные для Fagot 1 из FTP: {ex.Message}", "Ошибка", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _isFagot1Loading = false;
                UpdateFagot1LoadingState(false);
            }
        }
        
        /// <summary>
        /// Обновляет состояние индикатора загрузки для Fagot 1
        /// </summary>
        private void UpdateFagot1LoadingState(bool isLoading)
        {
            if (Fagot1RefreshButton != null)
            {
                Fagot1RefreshButton.IsEnabled = !isLoading;
            }
            if (Fagot1LoadingIndicator != null)
            {
                Fagot1LoadingIndicator.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Обновляет текст с временем последнего обновления для Fagot 1
        /// </summary>
        private void UpdateFagot1LastUpdateText()
        {
            if (Fagot1LastUpdateText != null)
            {
                if (_fagot1LastUpdate == DateTime.MinValue)
                {
                    Fagot1LastUpdateText.Text = "Данные не загружены";
                }
                else
                {
                    Fagot1LastUpdateText.Text = $"Обновлено: {_fagot1LastUpdate:HH:mm:ss}";
                }
            }
        }
        
        /// <summary>
        /// Обработчик кнопки обновления Fagot 1
        /// </summary>
        private async void Fagot1RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadFagot1RecordsAsync(force: true);
        }
        
        private bool Fagot1FilterPredicate(object obj)
        {
            if (obj is not HistoryRecordViewModel record)
            {
                return false;
            }

            if (Fagot1SearchTextBox == null)
            {
                return true;
            }

            string search = Fagot1SearchTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(search))
            {
                return true;
            }

            // Поиск по всем полям накладных Fagot 1
            return
                (record.ClientCode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Supplier?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.RecordDate?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Receiver?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.TotalLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.ColdLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.WhichOf?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.SourceFile?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Username?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        private void Fagot1SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_fagot1View != null)
            {
                _fagot1View.Refresh();
            }
        }

        private void Fagot1SearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (Fagot1SearchBorder != null)
            {
                Fagot1SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                Fagot1SearchBorder.BorderThickness = new Thickness(2);
            }
            if (Fagot1SearchIcon != null)
            {
                Fagot1SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }

        private void Fagot1SearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (Fagot1SearchBorder != null)
            {
                Fagot1SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                Fagot1SearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (Fagot1SearchIcon != null)
            {
                Fagot1SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }
        
        // Методы для работы с Fagot 2
        private async Task LoadFagot2RecordsAsync(bool force = false)
        {
            // Предотвращаем множественные одновременные загрузки
            if (_isFagot2Loading || (_fagot2Blocked && !force))
            {
                return;
            }

            _isFagot2Loading = true;
            try
            {
                // Обновляем индикатор загрузки
                UpdateFagot2LoadingState(true);
                
                // Загружаем накладные со статусом "Отгружен" из FTP папки fagot2
                var ftpRecords = await FtpService.DownloadShippedInvoicesAsync("fagot2");
                _fagot2Blocked = false;
                _fagot2ErrorNotified = false;
                _fagot2Records.Clear();
                
                if (ftpRecords.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("[Fagot2] No JSON invoices found on FTP.");
                }
                
                // Конвертируем в ViewModel
                foreach (var record in ftpRecords)
                {
                    _fagot2Records.Add(new HistoryRecordViewModel(record));
                }
                
                if (Fagot2Grid != null)
                {
                    Fagot2Grid.ItemsSource = _fagot2View;
                }
                if (_fagot2View != null)
                {
                    _fagot2View.Refresh();
                }
                
                // Обновляем время последнего обновления
                _fagot2LastUpdate = DateTime.Now;
                UpdateFagot2LastUpdateText();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Fagot2] Error loading records: {ex.Message}");
                _fagot2Blocked = true;
                if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
                {
                    _fagot2RefreshTimer.Stop();
                }
                // Не показываем MessageBox при автообновлении, только логируем
                if (_fagot2Records.Count == 0 && !_fagot2ErrorNotified)
                {
                    _fagot2ErrorNotified = true;
                    // Показываем ошибку только если данных еще нет
                    MessageBox.Show(this, $"Не удалось загрузить накладные для Fagot 2 из FTP: {ex.Message}", "Ошибка", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _isFagot2Loading = false;
                UpdateFagot2LoadingState(false);
            }
        }
        
        /// <summary>
        /// Обновляет состояние индикатора загрузки для Fagot 2
        /// </summary>
        private void UpdateFagot2LoadingState(bool isLoading)
        {
            if (Fagot2RefreshButton != null)
            {
                Fagot2RefreshButton.IsEnabled = !isLoading;
            }
            if (Fagot2LoadingIndicator != null)
            {
                Fagot2LoadingIndicator.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Обновляет текст с временем последнего обновления
        /// </summary>
        private void UpdateFagot2LastUpdateText()
        {
            if (Fagot2LastUpdateText != null)
            {
                if (_fagot2LastUpdate == DateTime.MinValue)
                {
                    Fagot2LastUpdateText.Text = "Данные не загружены";
                }
                else
                {
                    Fagot2LastUpdateText.Text = $"Обновлено: {_fagot2LastUpdate:HH:mm:ss}";
                }
            }
        }
        
        /// <summary>
        /// Обработчик кнопки обновления Fagot 2
        /// </summary>
        private async void Fagot2RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadFagot2RecordsAsync(force: true);
        }
        
        /// <summary>
        /// Обработчик закрытия окна
        /// </summary>
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Останавливаем таймеры автообновления Fagot 1 и Fagot 2
            if (_fagot1RefreshTimer != null && _fagot1RefreshTimer.IsEnabled)
            {
                _fagot1RefreshTimer.Stop();
            }
            if (_fagot2RefreshTimer != null && _fagot2RefreshTimer.IsEnabled)
            {
                _fagot2RefreshTimer.Stop();
            }
        }

        private bool Fagot2FilterPredicate(object obj)
        {
            if (obj is not HistoryRecordViewModel record)
            {
                return false;
            }

            if (Fagot2SearchTextBox == null)
            {
                return true;
            }

            string search = Fagot2SearchTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(search))
            {
                return true;
            }

            // Поиск по всем полям накладных Fagot 2
            return
                (record.ClientCode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Supplier?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.RecordDate?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Receiver?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.TotalLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.ColdLabels.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                (record.WhichOf?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.SourceFile?.Contains(search, StringComparison.OrdinalIgnoreCase) == true) ||
                (record.Username?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        private void Fagot2SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_fagot2View != null)
            {
                _fagot2View.Refresh();
            }
        }

        private void Fagot2SearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (Fagot2SearchBorder != null)
            {
                Fagot2SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
                Fagot2SearchBorder.BorderThickness = new Thickness(2);
            }
            if (Fagot2SearchIcon != null)
            {
                Fagot2SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79, 70, 229)); // #4F46E5
            }
        }

        private void Fagot2SearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (Fagot2SearchBorder != null)
            {
                Fagot2SearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)); // #D1D5DB
                Fagot2SearchBorder.BorderThickness = new Thickness(1.5);
            }
            if (Fagot2SearchIcon != null)
            {
                Fagot2SearchIcon.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156, 163, 175)); // #9CA3AF
            }
        }

        private void DriverGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int selectedCount = DriverGrid?.SelectedItems.Count ?? 0;
            if (DriverPrintButton != null)
            {
                DriverPrintButton.IsEnabled = selectedCount > 0;
            }
            if (DriverUploadButton != null)
            {
                DriverUploadButton.IsEnabled = selectedCount > 0;
            }
        }

        private async void DriverUploadButton_Click(object sender, RoutedEventArgs e)
        {
            if (DriverGrid == null)
            {
                return;
            }

            var selectedRecords = DriverGrid.SelectedItems
                .OfType<HistoryRecordViewModel>()
                .ToList();

            if (selectedRecords.Count == 0)
            {
                MessageBox.Show(this,
                    "Выберите накладные в таблице, которые нужно отправить на FTP Fagot2.",
                    "Нет выбранных накладных",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var recordsToUpload = new List<SortStatusRecord>();
            foreach (var viewModel in selectedRecords)
            {
                if (viewModel == null)
                {
                    continue;
                }

                var record = SortStatusService.GetRecord(viewModel.ClientCode ?? string.Empty,
                    viewModel.SourcePath ?? string.Empty,
                    viewModel.SourceFile ?? string.Empty);

                if (record != null && record.Status == 1)
                {
                    recordsToUpload.Add(record);
                }
            }

            if (recordsToUpload.Count == 0)
            {
                MessageBox.Show(this,
                    "Не удалось найти выбранные накладные со статусом \"Сортировка\" в файле sortstatus.config. Проверьте, что статус не был изменён.",
                    "Отправка невозможна",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                await FtpService.UploadInvoicesAsync(recordsToUpload);
                SortStatusService.MarkSortingUploaded(recordsToUpload);
                LoadHistoryAsync();
                LoadDriverRecordsAsync();

                MessageBox.Show(this,
                    $"На FTP Fagot2 отправлено {recordsToUpload.Count} накладных.",
                    "Отправка завершена",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DriverUpload] FTP upload error: {ex.Message}");
                MessageBox.Show(this,
                    $"Не удалось отправить накладные на FTP Fagot2:\n{ex.Message}",
                    "Ошибка отправки",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        
        /// <summary>
        /// Обработчик начала редактирования ячейки в таблице водителя
        /// </summary>
        private void DriverGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            // Разрешаем редактирование только колонок "Всего листов" и "Холодных"
            var column = e.Column;
            if (column != null)
            {
                string header = column.Header?.ToString() ?? string.Empty;
                if (header != "Всего листов" && header != "Холодных")
                {
                    e.Cancel = true;
                }
            }
        }
        
        /// <summary>
        /// Обработчик завершения редактирования ячейки в таблице водителя
        /// </summary>
        private void DriverGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            string header = e.Column.Header?.ToString() ?? string.Empty;

            if (header == "Всего листов" || header == "Холодных")
            {
                if (e.EditingElement is TextBox textBox)
                {
                    string newValueText = textBox.Text?.Trim() ?? string.Empty;
                    
                    // Обрабатываем пустую строку - возвращаем старое значение
                    if (string.IsNullOrWhiteSpace(newValueText))
                    {
                        e.Cancel = true;
                        // Не показываем сообщение, просто отменяем редактирование
                        return;
                    }
                    
                    // Парсим новое значение
                    if (!int.TryParse(newValueText, out int newValue))
                    {
                        // Если не удалось распарсить, отменяем редактирование
                        e.Cancel = true;
                        MessageBox.Show(this, "Введите корректное число.", "Ошибка", 
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    // Проверяем валидность значения
                    if (header == "Всего листов" && newValue <= 0)
                    {
                        e.Cancel = true;
                        MessageBox.Show(this, "Количество листов должно быть больше 0.", "Ошибка", 
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    if (header == "Холодных" && newValue < 0)
                    {
                        e.Cancel = true;
                        MessageBox.Show(this, "Количество холодных не может быть отрицательным.", "Ошибка", 
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    // Получаем ViewModel из строки
                    if (e.Row.DataContext is HistoryRecordViewModel viewModel)
                    {
                        // Сохраняем старые значения на случай отмены
                        int oldTotalLabels = viewModel.TotalLabels;
                        int oldColdLabels = viewModel.ColdLabels;
                        
                        // Обновляем ViewModel
                        if (header == "Всего листов")
                        {
                            viewModel.TotalLabels = newValue;
                        }
                        else if (header == "Холодных")
                        {
                            viewModel.ColdLabels = newValue;
                            // Проверяем, что холодных не больше чем всего листов
                            if (viewModel.ColdLabels > viewModel.TotalLabels)
                            {
                                viewModel.ColdLabels = viewModel.TotalLabels;
                                newValue = viewModel.TotalLabels;
                            }
                        }

                        // Находим соответствующий SortStatusRecord и сохраняем
                        var existingRecord = SortStatusService.GetRecord(viewModel.ClientCode, viewModel.SourcePath, viewModel.SourceFile);
                        if (existingRecord != null)
                        {
                            // Сохраняем старые значения для отладки
                            int oldTotal = existingRecord.TotalLabels;
                            int oldCold = existingRecord.ColdLabels;
                            
                            // Обновляем запись новыми значениями из ViewModel
                            existingRecord.TotalLabels = viewModel.TotalLabels;
                            existingRecord.ColdLabels = viewModel.ColdLabels;
                            
                            try
                            {
                                // Сохраняем через сервис с флагом overwriteLabels = true для ручного редактирования
                                var savedRecord = SortStatusService.SaveStatus(existingRecord, overwriteLabels: true);
                                
                                // После сохранения не обновляем ViewModel из файла
                                
                                // Обновляем представление, чтобы изменения сразу отобразились
                                _driverView?.Refresh();
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[DriverEdit] ОШИБКА при сохранении: {ex.Message}\n{ex.StackTrace}");
                                MessageBox.Show(this, 
                                    $"Не удалось сохранить изменения: {ex.Message}", 
                                    "Ошибка сохранения", 
                                    MessageBoxButton.OK, 
                                    MessageBoxImage.Error);
                                
                                // Возвращаем старые значения при ошибке
                                viewModel.TotalLabels = oldTotalLabels;
                                viewModel.ColdLabels = oldColdLabels;
                                e.Cancel = true;
                            }
                        }
                        else
                        {
                            // Если запись не найдена, возвращаем старые значения и отменяем редактирование
                            viewModel.TotalLabels = oldTotalLabels;
                            viewModel.ColdLabels = oldColdLabels;
                            e.Cancel = true;
                            MessageBox.Show(this, "Не удалось найти запись для сохранения.", "Ошибка", 
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            }
        }
        
        /// <summary>
        /// Обработчик получения фокуса TextBox для редактирования TotalLabels
        /// </summary>
        private void DriverTotalLabelsTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                // Выделяем весь текст для удобного редактирования
                textBox.SelectAll();
            }
        }
        
        /// <summary>
        /// Обработчик потери фокуса TextBox для редактирования TotalLabels
        /// </summary>
        private void DriverTotalLabelsTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            // Сохранение происходит автоматически через CellEditEnding
        }
        
        /// <summary>
        /// Обработчик нажатия клавиш в TextBox для редактирования TotalLabels
        /// </summary>
        private void DriverTotalLabelsTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                // При нажатии Enter завершаем редактирование и сохраняем
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    if (DriverGrid != null)
                    {
                        // Принудительно завершаем редактирование, что вызовет CellEditEnding и сохранит значение
                        DriverGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true);
                        e.Handled = true;
                    }
                }
                // При нажатии Escape отменяем редактирование
                else if (e.Key == System.Windows.Input.Key.Escape)
                {
                    if (DriverGrid != null)
                    {
                        DriverGrid.CancelEdit(System.Windows.Controls.DataGridEditingUnit.Cell);
                        e.Handled = true;
                    }
                }
                // Разрешаем только цифры, Backspace, Delete, Tab, Enter и стрелки навигации
                else if (!(e.Key >= System.Windows.Input.Key.D0 && e.Key <= System.Windows.Input.Key.D9) &&
                         !(e.Key >= System.Windows.Input.Key.NumPad0 && e.Key <= System.Windows.Input.Key.NumPad9) &&
                         e.Key != System.Windows.Input.Key.Back &&
                         e.Key != System.Windows.Input.Key.Delete &&
                         e.Key != System.Windows.Input.Key.Tab &&
                         e.Key != System.Windows.Input.Key.Left &&
                         e.Key != System.Windows.Input.Key.Right &&
                         e.Key != System.Windows.Input.Key.Home &&
                         e.Key != System.Windows.Input.Key.End &&
                         e.Key != System.Windows.Input.Key.Escape)
                {
                    e.Handled = true;
                }
            }
        }

        private void DriverColdLabelsTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        private void DriverColdLabelsTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            // Обновление выполняется в CellEditEnding
        }

        private void DriverColdLabelsTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    if (DriverGrid != null)
                    {
                        DriverGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true);
                        e.Handled = true;
                    }
                }
                else if (e.Key == System.Windows.Input.Key.Escape)
                {
                    if (DriverGrid != null)
                    {
                        DriverGrid.CancelEdit(System.Windows.Controls.DataGridEditingUnit.Cell);
                        e.Handled = true;
                    }
                }
                else if (!(e.Key >= System.Windows.Input.Key.D0 && e.Key <= System.Windows.Input.Key.D9) &&
                         !(e.Key >= System.Windows.Input.Key.NumPad0 && e.Key <= System.Windows.Input.Key.NumPad9) &&
                         e.Key != System.Windows.Input.Key.Back &&
                         e.Key != System.Windows.Input.Key.Delete &&
                         e.Key != System.Windows.Input.Key.Tab &&
                         e.Key != System.Windows.Input.Key.Left &&
                         e.Key != System.Windows.Input.Key.Right &&
                         e.Key != System.Windows.Input.Key.Home &&
                         e.Key != System.Windows.Input.Key.End &&
                         e.Key != System.Windows.Input.Key.Escape)
                {
                    e.Handled = true;
                }
            }
        }

        private void HandleDriverNumericEdit(DataGridCellEditEndingEventArgs e,
            Func<HistoryRecordViewModel, int> getter,
            Action<HistoryRecordViewModel, int> setter,
            Action<SortStatusRecord, int> recordSetter,
            Func<HistoryRecordViewModel, string> originalValueString,
            Action<SortStatusRecord, HistoryRecordViewModel> viewModelUpdater)
        {
            if (e.EditingElement is not TextBox textBox || e.Row.DataContext is not HistoryRecordViewModel viewModel)
            {
                return;
            }

            string inputText = textBox.Text?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(inputText))
            {
                e.Cancel = true;
                textBox.Text = originalValueString(viewModel);
                return;
            }

            if (!int.TryParse(inputText, out int newValue) || newValue < 0)
            {
                e.Cancel = true;
                textBox.Text = originalValueString(viewModel);
                MessageBox.Show(this, "Введите корректное число (>= 0)", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int oldValue = getter(viewModel);
            setter(viewModel, newValue);

            try
            {
                var allRecords = SortStatusService.LoadAll();
                var existingRecord = allRecords.FirstOrDefault(r =>
                    r.ClientCode == viewModel.ClientCode &&
                    r.SourcePath == viewModel.SourcePath &&
                    r.SourceFile == viewModel.SourceFile);

                if (existingRecord != null)
                {
                    recordSetter(existingRecord, newValue);
                    SortStatusService.SaveStatus(existingRecord);

                    var historyRecord = _historyRecords.FirstOrDefault(r =>
                        r.ClientCode == viewModel.ClientCode &&
                        r.SourcePath == viewModel.SourcePath &&
                        r.SourceFile == viewModel.SourceFile);
                    if (historyRecord != null)
                    {
                        viewModelUpdater(existingRecord, historyRecord);
                        historyRecord.PrintedAt = existingRecord.PrintedAt?.ToString("dd.MM.yyyy HH:mm") ?? string.Empty;
                        _historyView?.Refresh();
                    }

                    var driverRecord = _driverRecords.FirstOrDefault(r =>
                        r.ClientCode == viewModel.ClientCode &&
                        r.SourcePath == viewModel.SourcePath &&
                        r.SourceFile == viewModel.SourceFile);
                    if (driverRecord != null)
                    {
                        driverRecord.PrintedAt = existingRecord.PrintedAt?.ToString("dd.MM.yyyy HH:mm") ?? string.Empty;
                    }

                    _driverView?.Refresh();
                    UpdateDriverCalculation();
                }
                else
                {
                    var newRecord = new SortStatusRecord
                    {
                        ClientCode = viewModel.ClientCode,
                        InvoiceNumber = string.IsNullOrWhiteSpace(viewModel.InvoiceNumber) ? viewModel.ClientCode : viewModel.InvoiceNumber,
                        Supplier = viewModel.Supplier,
                        RecordDate = viewModel.RecordDate,
                        SourcePath = viewModel.SourcePath,
                        SourceFile = viewModel.SourceFile,
                        Receiver = viewModel.Receiver,
                        TotalLabels = viewModel.TotalLabels,
                        ColdLabels = viewModel.ColdLabels,
                        Status = 1,
                        WhichOf = viewModel.WhichOf,
                        Username = viewModel.Username,
                        PrintedAt = DateTime.Now
                    };
                    SortStatusService.SaveStatus(newRecord);
                    UpdateDriverCalculation();

                    var driverRecord = _driverRecords.FirstOrDefault(r =>
                        r.ClientCode == viewModel.ClientCode &&
                        r.SourcePath == viewModel.SourcePath &&
                        r.SourceFile == viewModel.SourceFile);
                    if (driverRecord != null)
                    {
                        driverRecord.PrintedAt = newRecord.PrintedAt?.ToString("dd.MM.yyyy HH:mm") ?? string.Empty;
                    }
                }
            }
            catch (Exception ex)
            {
                setter(viewModel, oldValue);
                textBox.Text = oldValue.ToString();
                e.Cancel = true;
                MessageBox.Show(this, $"Не удалось сохранить значение: {ex.Message}", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DriverPrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (DriverGrid.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Выберите накладные для печати", "Предупреждение", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedRecords = DriverGrid.SelectedItems
                .OfType<HistoryRecordViewModel>()
                .ToList();

            if (selectedRecords.Count == 0)
            {
                return;
            }

            // Обновляем данные контрагента для каждой накладной из базы данных (без кеширования)
            // Кеш DBF файлов НЕ влияет на данные контрагентов - они всегда загружаются из SQL базы
            // Это гарантирует, что на путевом листе будут актуальные данные
            // (например, если контрагент был создан или обновлён после первой печати)
            foreach (var invoice in selectedRecords)
            {
                try
                {
                    var contractor = await SqlTestRunner.FindByCodeAsync(invoice.ClientCode);
                    if (contractor != null && !string.IsNullOrWhiteSpace(contractor.NAME))
                    {
                        // ИСПОЛЬЗУЕМ ТОЛЬКО NAME (без адреса) для отображения на путевом листе
                        invoice.Receiver = contractor.NAME.Trim();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DriverPrint] Failed to update contractor data for {invoice.ClientCode}: {ex.Message}");
                    // Продолжаем с существующими данными, если запрос не удался
                }
            }

            var printWindow = new DriverInvoicePrintWindow(selectedRecords)
            {
                Owner = this
            };

            // Подписываемся на событие успешной печати
            printWindow.Printed += async (s, printedInvoices) =>
            {
                try
                {
                    var statusRecordsToUpload = new List<SortStatusRecord>();

                    // Обновляем статус каждой накладной на "Отгружен" (Status = 2)
                    foreach (var invoice in printedInvoices)
                    {
                        // Загружаем текущую запись из sortstatus.config
                        var allRecords = SortStatusService.LoadAll();
                        var existingRecord = allRecords.FirstOrDefault(r =>
                            r.ClientCode == invoice.ClientCode &&
                            r.SourcePath == invoice.SourcePath &&
                            r.SourceFile == invoice.SourceFile);

                        if (existingRecord != null)
                        {
                            // Обновляем статус на "Отгружен"
                            existingRecord.Status = 2; // "Отгружен"
                            SortStatusService.SaveStatus(existingRecord);
                            statusRecordsToUpload.Add(existingRecord);
                        }
                        else
                        {
                            // Создаем новую запись со статусом "Отгружен"
                            var newRecord = new SortStatusRecord
                            {
                                ClientCode = invoice.ClientCode,
                                InvoiceNumber = string.IsNullOrWhiteSpace(invoice.InvoiceNumber) ? invoice.ClientCode : invoice.InvoiceNumber,
                                Supplier = invoice.Supplier,
                                RecordDate = invoice.RecordDate ?? DateTime.Now.ToString("dd.MM.yyyy"),
                                SourcePath = invoice.SourcePath,
                                SourceFile = invoice.SourceFile,
                                Receiver = invoice.Receiver,
                                TotalLabels = invoice.TotalLabels,
                                ColdLabels = invoice.ColdLabels,
                                WhichOf = invoice.WhichOf,
                                Status = 2, // "Отгружен"
                                Username = _currentUsername
                            };
                            SortStatusService.SaveStatus(newRecord);
                            statusRecordsToUpload.Add(newRecord);
                        }

                        // Обновляем статус в UI (если накладная видна в других разделах)
                        invoice.StatusText = "Отгружен";
                    }

                    // Отправляем на FTP
                    try
                    {
                        await FtpService.UploadInvoicesAsync(statusRecordsToUpload);
                        await LoadFagot2RecordsAsync(force: true);
                        System.Diagnostics.Debug.WriteLine($"[DriverPrint] Successfully uploaded {statusRecordsToUpload.Count} invoices to FTP");
                    }
                    catch (Exception ftpEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[DriverPrint] FTP upload error: {ftpEx.Message}");
                        MessageBox.Show(this,
                            $"Накладные распечатаны и статус изменен на 'Отгружен', но не удалось отправить данные на FTP:\n{ftpEx.Message}",
                            "Предупреждение",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }

                    // Обновляем данные в разделе "Водитель" (удаляем отгруженные накладные)
                    LoadDriverRecordsAsync();

                    // Обновляем данные в главной таблице, если они там есть
                    if (_view != null)
                    {
                        _view.Refresh();
                    }

                    MessageBox.Show(this,
                        $"Накладные успешно распечатаны. Статус изменен на 'Отгружен'. Отправлено на FTP: {statusRecordsToUpload.Count} накладных.",
                        "Печать завершена",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DriverPrint] Error updating status: {ex.Message}");
                    MessageBox.Show(this,
                        $"Накладные распечатаны, но не удалось обновить статус: {ex.Message}",
                        "Ошибка",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            };

            printWindow.ShowDialog();
        }

        private void UpdateHistoryAndDriverCollections(SortStatusRecord record)
        {
            if (record == null)
            {
                return;
            }

            // Обновляем/добавляем запись в истории
            var historyRecord = _historyRecords.FirstOrDefault(r =>
                r.ClientCode == record.ClientCode &&
                r.SourcePath == record.SourcePath &&
                r.SourceFile == record.SourceFile);

            if (historyRecord != null)
            {
                historyRecord.Supplier = record.Supplier;
                historyRecord.RecordDate = record.RecordDate;
                historyRecord.Receiver = record.Receiver;
                historyRecord.TotalLabels = record.TotalLabels;
                historyRecord.ColdLabels = record.ColdLabels;
                historyRecord.InvoiceNumber = !string.IsNullOrWhiteSpace(record.InvoiceNumber)
                    ? record.InvoiceNumber
                    : record.ClientCode;
                historyRecord.StatusText = record.Status switch
                {
                    1 => "Сортировка",
                    2 => "Отгружен",
                    _ => "Склад"
                };
                historyRecord.WhichOf = record.WhichOf;
                historyRecord.Username = record.Username ?? string.Empty;
                historyRecord.RemoteFilePath = record.RemoteFilePath ?? string.Empty;
                historyRecord.PrintedAt = record.PrintedAt.HasValue ? record.PrintedAt.Value.ToString("dd.MM.yyyy HH:mm") : string.Empty;
                historyRecord.Region = record.Region ?? string.Empty;
                historyRecord.Route = record.Route ?? string.Empty;
            }
            else
            {
                _historyRecords.Add(new HistoryRecordViewModel(record));
            }

            _historyView?.Refresh();

            // Обновляем/добавляем запись в разделе "Водитель"
            var driverRecord = _driverRecords.FirstOrDefault(r =>
                r.ClientCode == record.ClientCode &&
                r.SourcePath == record.SourcePath &&
                r.SourceFile == record.SourceFile);

            if (record.Status == 1)
            {
                if (driverRecord != null)
                {
                    driverRecord.Supplier = record.Supplier;
                    driverRecord.RecordDate = record.RecordDate;
                    driverRecord.Receiver = record.Receiver;
                    driverRecord.TotalLabels = record.TotalLabels;
                    driverRecord.ColdLabels = record.ColdLabels;
                    driverRecord.InvoiceNumber = !string.IsNullOrWhiteSpace(record.InvoiceNumber)
                        ? record.InvoiceNumber
                        : record.ClientCode;
                    driverRecord.StatusText = "Сортировка";
                    driverRecord.WhichOf = record.WhichOf;
                    driverRecord.Username = record.Username ?? string.Empty;
                    driverRecord.RemoteFilePath = record.RemoteFilePath ?? string.Empty;
                    driverRecord.PrintedAt = record.PrintedAt.HasValue ? record.PrintedAt.Value.ToString("dd.MM.yyyy HH:mm") : string.Empty;
                    driverRecord.Region = record.Region ?? string.Empty;
                    driverRecord.Route = record.Route ?? string.Empty;
                }
                else
                {
                    _driverRecords.Add(new HistoryRecordViewModel(record));
                }
            }
            else if (driverRecord != null)
            {
                _driverRecords.Remove(driverRecord);
            }

            _driverView?.Refresh();
            RefreshCommonViewIfVisible();
        }

        /// <summary>
        /// Получает номер накладной для отображения на наклейке и в главном экране
        /// Для Катрен, Юг, Фармкомплект, Медчеста - только номер накладной (без кода клиента)
        /// Для Пульс - пустая строка (раздел "Номер накладной" не показывается на наклейке)
        /// </summary>
        private string GetInvoiceNumberForLabel(DataItem item)
        {
            string invoiceNumber = item.InvoiceNumber ?? string.Empty;
            string clientCode = !string.IsNullOrEmpty(item.AddressId) ? item.AddressId :
                               !string.IsNullOrEmpty(item.ClientKod) ? item.ClientKod :
                               item.CustomerId ?? string.Empty;
            
            string sourceName = item.SourceName ?? string.Empty;
            string sourceUpper = sourceName.ToUpperInvariant();
            
            // Для Пульс - возвращаем пустую строку (раздел "Номер накладной" не показывается на наклейке)
            if (sourceUpper.Contains("ПУЛЬС"))
            {
                return string.Empty;
            }
            
            // Для Агроресурс - показываем только номер накладной (NOMNAKL), без кода клиента
            if (sourceUpper.Contains("АГРОРЕСУРС"))
            {
                // Для Агроресурса показываем только номер накладной из NOMNAKL
                return invoiceNumber ?? string.Empty;
            }
            
            // Для Катрен, Юг, Фармкомплект, Медчеста - показываем только номер накладной (без кода клиента)
            if (sourceUpper.Contains("КАТРЕН") || 
                sourceUpper.Contains("ЮГ") || 
                sourceUpper.Contains("ФАРМКОМПЛЕКТ") || 
                sourceUpper.Contains("МЕДЧЕСТА"))
            {
                // Если есть номер накладной - показываем только его
                if (!string.IsNullOrWhiteSpace(invoiceNumber))
                {
                    return invoiceNumber;
                }
                // Если номера накладной нет - показываем код клиента
                else if (!string.IsNullOrWhiteSpace(clientCode))
                {
                    return clientCode;
                }
            }
            
            // Если ничего нет - возвращаем пустую строку
            return string.Empty;
        }

        private void UpdateCommonSummary(DateTime? startDate, DateTime? endDate)
        {
            if (CommonSummaryText == null)
            {
                return;
            }

            int filteredCount = _commonView?.Cast<HistoryRecordViewModel>().Count() ?? _commonRecords.Count;
            int totalCount = _commonRecords.Count;

            string range = string.Empty;
            if (startDate.HasValue || endDate.HasValue)
            {
                string fromStr = startDate.HasValue ? startDate.Value.ToString("dd.MM.yyyy") : "...";
                string toStr = endDate.HasValue ? endDate.Value.ToString("dd.MM.yyyy") : "...";
                range = $" (период: {fromStr} — {toStr})";
            }

            string filterInfo = string.Empty;
            if (_selectedRegions.Count > 0 || _selectedRoutes.Count > 0)
            {
                var parts = new List<string>();
                if (_selectedRegions.Count > 0)
                {
                    parts.Add($"Регионов: {_selectedRegions.Count}");
                }
                if (_selectedRoutes.Count > 0)
                {
                    parts.Add($"Маршрутов: {_selectedRoutes.Count}");
                }
                filterInfo = $" ({string.Join(", ", parts)})";
            }

            CommonSummaryText.Text = $"Найдено: {filteredCount} из {totalCount}{range}{filterInfo}";
        }

        private void InitializeCommonSection()
        {
            if (_isCommonInitialized)
            {
                return;
            }

            if (CommonGrid != null && CommonGrid.ItemsSource == null)
            {
                CommonGrid.ItemsSource = _commonView;
            }

            var today = DateTime.Today;
            if (CommonFromDatePicker != null)
            {
                CommonFromDatePicker.SelectedDate = today;
            }
            if (CommonToDatePicker != null)
            {
                CommonToDatePicker.SelectedDate = today;
            }

            _isCommonInitialized = true;
        }

        private void LoadCommonRecords(DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                var records = SortStatusService.LoadAll();
                _commonRecords.Clear();

                DateTime? start = fromDate?.Date;
                DateTime? end = toDate?.Date;
                DateTime? endInclusive = end?.AddDays(1).AddTicks(-1);

                DateTime ParseRecordDate(string? value) => DateTime.TryParse(value, out var parsed) ? parsed : DateTime.MinValue;

                var filtered = records
                    .Where(r => r.Status == 1)
                    .Where(r =>
                    {
                        DateTime? printedAt = r.PrintedAt;
                        if (start.HasValue && (!printedAt.HasValue || printedAt.Value < start.Value))
                        {
                            return false;
                        }
                        if (endInclusive.HasValue && (!printedAt.HasValue || printedAt.Value > endInclusive.Value))
                        {
                            return false;
                        }
                        return true;
                    })
                    .ToList();

                // Группируем записи ПО КОНТРАГЕНТУ (по полю Receiver, т.е. имени контрагента),
                // независимо от поставщика/файла/номера накладной. Если Receiver пустой — резервно по ClientCode.
                string ContractorKey(SortStatusRecord r)
                {
                    string key = (r.Receiver ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        key = (r.ClientCode ?? string.Empty).Trim();
                    }
                    return key.ToUpperInvariant();
                }

                var grouped = filtered
                    .GroupBy(r => ContractorKey(r))
                    .Select(g =>
                    {
                        // Берем запись с самой последней датой печати как базовую
                        var records = g.OrderByDescending(r => r.PrintedAt ?? DateTime.MinValue)
                                       .ThenByDescending(r => ParseRecordDate(r.RecordDate))
                                       .ToList();
                        var baseRecord = records.First();

                        // Суммируем TotalLabels и ColdLabels для всех записей группы
                        int totalLabels = g.Sum(r => r.TotalLabels);
                        int coldLabels = g.Sum(r => r.ColdLabels);

                        // Берем Region и Route из базовой записи (если они есть)
                        // Если в группе есть записи с разными Region/Route, берем из самой последней
                        string region = baseRecord.Region ?? string.Empty;
                        string route = baseRecord.Route ?? string.Empty;

                        // Берем самую последнюю дату записи из группы (максимальную)
                        string recordDate = baseRecord.RecordDate ?? string.Empty;
                        var allRecordDates = g
                            .Where(r => !string.IsNullOrWhiteSpace(r.RecordDate))
                            .Select(r => ParseRecordDate(r.RecordDate))
                            .Where(d => d != DateTime.MinValue)
                            .ToList();
                        if (allRecordDates.Count > 0)
                        {
                            var maxRecordDate = allRecordDates.Max();
                            recordDate = maxRecordDate.ToString("dd.MM.yyyy");
                        }

                        // Создаем объединенную запись
                        var mergedRecord = new SortStatusRecord
                        {
                            // Сохраняем базовый ClientCode (он может отличаться внутри группы, но для UI он не используется)
                            ClientCode = baseRecord.ClientCode,
                            Supplier = string.Empty,
                            RecordDate = recordDate,
                            SourcePath = string.Empty,
                            SourceFile = string.Empty,
                            // Ключ группировки — по контрагенту: оставляем его имя из базовой записи
                            Receiver = baseRecord.Receiver,
                            TotalLabels = totalLabels, // Суммарное значение для всех накладных клиента
                            ColdLabels = coldLabels, // Суммарное значение для всех накладных клиента
                            WhichOf = string.Empty,
                            Status = baseRecord.Status,
                            Username = string.Empty,
                            PrintedAt = g.Max(r => r.PrintedAt) ?? baseRecord.PrintedAt,
                            InvoiceNumber = string.Empty,
                            Region = region,
                            Route = route,
                            RemoteFilePath = string.Empty
                        };

                        return mergedRecord;
                    })
                    .OrderByDescending(r => r.PrintedAt ?? DateTime.MinValue)
                    .ThenByDescending(r => ParseRecordDate(r.RecordDate))
                    .ThenBy(r => r.Receiver, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var record in grouped)
                {
                    _commonRecords.Add(new HistoryRecordViewModel(record));
                }

                if (CommonGrid != null && CommonGrid.ItemsSource == null)
                {
                    CommonGrid.ItemsSource = _commonView;
                }

                _commonView?.Refresh();
                UpdateCommonSummary(start, end);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Не удалось загрузить накладные для раздела 'Общее': {ex.Message}", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CommonApplyButton_Click(object sender, RoutedEventArgs e)
        {
            LoadCommonRecords(CommonFromDatePicker?.SelectedDate, CommonToDatePicker?.SelectedDate);
        }

        private void CommonTodayButton_Click(object sender, RoutedEventArgs e)
        {
            var today = DateTime.Today;
            if (CommonFromDatePicker != null) CommonFromDatePicker.SelectedDate = today;
            if (CommonToDatePicker != null) CommonToDatePicker.SelectedDate = today;
            LoadCommonRecords(today, today);
        }

        private void CommonResetButton_Click(object sender, RoutedEventArgs e)
        {
            if (CommonFromDatePicker != null) CommonFromDatePicker.SelectedDate = null;
            if (CommonToDatePicker != null) CommonToDatePicker.SelectedDate = null;
            _selectedRegions.Clear();
            _selectedRoutes.Clear();
            LoadCommonRecords(null, null);
        }

        private void CommonGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (CommonPrintButton != null)
            {
                CommonPrintButton.IsEnabled = CommonGrid?.SelectedItems?.Count > 0;
            }
        }

        private void CommonPrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (CommonGrid?.SelectedItems == null || CommonGrid.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Выберите накладные для печати", "Предупреждение", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedRecords = CommonGrid.SelectedItems.Cast<HistoryRecordViewModel>().ToList();
            var printWindow = new CommonPrintWindow(selectedRecords)
            {
                Owner = this
            };
            printWindow.ShowDialog();
        }

        private void RefreshCommonViewIfVisible()
        {
            if (_currentView == "Common")
            {
                LoadCommonRecords(CommonFromDatePicker?.SelectedDate, CommonToDatePicker?.SelectedDate);
            }
        }

        private bool CommonFilterPredicate(object obj)
        {
            if (obj is not HistoryRecordViewModel record)
            {
                return false;
            }

            // Фильтр по регионам
            if (_selectedRegions.Count > 0)
            {
                string recordRegion = record.Region ?? string.Empty;
                if (!_selectedRegions.Contains(recordRegion))
                {
                    return false;
                }
            }

            // Фильтр по маршрутам
            if (_selectedRoutes.Count > 0)
            {
                string recordRoute = record.Route ?? string.Empty;
                if (!_selectedRoutes.Contains(recordRoute))
                {
                    return false;
                }
            }

            return true;
        }

        private void CommonRegionFilterButton_Click(object sender, RoutedEventArgs e)
        {
            // Получаем все уникальные районы из всех маршрутов
            var config = ContractorAttributesService.GetDefaultConfig();
            var allDistricts = new HashSet<string>();
            
            foreach (var route in config.Routes)
            {
                var districts = ContractorAttributesService.GetDistrictsByRoute(route);
                foreach (var district in districts)
                {
                    if (!string.IsNullOrWhiteSpace(district))
                    {
                        allDistricts.Add(district);
                    }
                }
            }
            
            var filterWindow = new CommonFilterWindow(
                "Районы",
                allDistricts.OrderBy(d => d).ToList(),
                _selectedRegions.ToList())
            {
                Owner = this
            };

            if (filterWindow.ShowDialog() == true)
            {
                _selectedRegions = new HashSet<string>(filterWindow.SelectedItems);
                _commonView?.Refresh();
                UpdateCommonSummary(CommonFromDatePicker?.SelectedDate, CommonToDatePicker?.SelectedDate);
            }
        }

        private void CommonRouteFilterButton_Click(object sender, RoutedEventArgs e)
        {
            // Используем обновленные маршруты (М:0-М:19 без "Запас:М")
            var config = ContractorAttributesService.GetDefaultConfig();
            var filterWindow = new CommonFilterWindow(
                "Маршруты",
                config.Routes,
                _selectedRoutes.ToList())
            {
                Owner = this
            };

            if (filterWindow.ShowDialog() == true)
            {
                _selectedRoutes = new HashSet<string>(filterWindow.SelectedItems);
                _commonView?.Refresh();
                UpdateCommonSummary(CommonFromDatePicker?.SelectedDate, CommonToDatePicker?.SelectedDate);
            }
        }

        private async void Fagot2RecallButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not HistoryRecordViewModel viewModel)
            {
                return;
            }

            await RecallFagot2InvoiceAsync(viewModel);
        }

        private async Task RecallFagot2InvoiceAsync(HistoryRecordViewModel viewModel)
        {
            if (viewModel == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(viewModel.RemoteFilePath))
            {
                MessageBox.Show(this,
                    "Не удалось определить файл на FTP для выбранной накладной. Отозвать невозможно.",
                    "Отзыв накладной",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                var existingRecord = SortStatusService.GetRecord(viewModel.ClientCode, viewModel.SourcePath, viewModel.SourceFile);
                if (existingRecord == null)
                {
                    existingRecord = new SortStatusRecord
                    {
                        ClientCode = viewModel.ClientCode,
                        InvoiceNumber = viewModel.InvoiceNumber,
                        Supplier = viewModel.Supplier,
                        RecordDate = viewModel.RecordDate,
                        SourcePath = viewModel.SourcePath,
                        SourceFile = viewModel.SourceFile,
                        Receiver = viewModel.Receiver,
                        TotalLabels = viewModel.TotalLabels,
                        ColdLabels = viewModel.ColdLabels,
                        WhichOf = viewModel.WhichOf,
                        Username = viewModel.Username,
                        Status = 1,
                        PrintedAt = DateTime.Now
                    };
                }
                else
                {
                    existingRecord.Status = 1;
                    existingRecord.PrintedAt = DateTime.Now;
                    existingRecord.InvoiceNumber = viewModel.InvoiceNumber;
                    existingRecord.TotalLabels = viewModel.TotalLabels;
                    existingRecord.ColdLabels = viewModel.ColdLabels;
                    existingRecord.Receiver = viewModel.Receiver;
                    existingRecord.WhichOf = viewModel.WhichOf;
                    existingRecord.Supplier = viewModel.Supplier;
                }

                existingRecord.RemoteFilePath = viewModel.RemoteFilePath;

                await FtpService.RemoveInvoiceFromFtpAsync(existingRecord);

                var savedRecord = SortStatusService.SaveStatus(existingRecord);
                savedRecord.RemoteFilePath = string.Empty;

                UpdateHistoryAndDriverCollections(savedRecord);
                LoadDriverRecordsAsync();

                _fagot2Records.Remove(viewModel);
                _fagot2View?.Refresh();

                RefreshCommonViewIfVisible();

                MessageBox.Show(this,
                    "Накладная отозвана: статус изменён на 'Сортировка', запись возвращена в раздел 'Водитель'.",
                    "Отозвать накладную",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    $"Не удалось отозвать накладную: {ex.Message}",
                    "Отозвать накладную",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void DriverRefreshButton_Click(object sender, RoutedEventArgs e)
        {
            // При обновлении загружаем данные заново из файла
            // Это гарантирует, что мы получим самые свежие данные, включая все сохраненные изменения
            LoadDriverRecordsAsync();
            LoadHistoryAsync();
        }

        /// <summary>
        /// Обновляет видимость элементов навигации в зависимости от прав пользователя
        /// </summary>
        private void UpdateNavigationVisibility()
        {
            // Проверяем, является ли пользователь администратором
            bool isAdmin = string.Equals(_currentUsername, "admin", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(_currentUsername, "Админ", StringComparison.OrdinalIgnoreCase);

            // Показываем/скрываем раздел QR-User только для администратора
            if (NavQrUserButton != null)
            {
                NavQrUserButton.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
            }
            if (AdminSectionText != null)
            {
                AdminSectionText.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Загружает пользователей QR
        /// </summary>
        private void LoadQrUsers()
        {
            try
            {
                var users = QrUserService.LoadAll();
                _qrUsers.Clear();
                foreach (var user in users)
                {
                    _qrUsers.Add(user);
                }

                // Обновляем DataGrid
                if (QrUserGrid != null)
                {
                    QrUserGrid.ItemsSource = _qrUsers;
                    // Показываем/скрываем DataGrid в зависимости от наличия данных
                    QrUserGrid.Visibility = _qrUsers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }

                // Показываем/скрываем сообщение о пустом списке
                if (QrUserEmptyText != null)
                {
                    QrUserEmptyText.Visibility = _qrUsers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[QrUser] Error loading users: {ex.Message}");
                MessageBox.Show(this, 
                    $"Не удалось загрузить пользователей QR: {ex.Message}", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Обработчик нажатия кнопки "Добавить пользователя по QR-коду"
        /// </summary>
        private void QrUserAddButton_Click(object sender, RoutedEventArgs e)
        {
            var addWindow = new AddQrUserWindow(_currentUsername)
            {
                Owner = this
            };

            if (addWindow.ShowDialog() == true && addWindow.Result != null)
            {
                // Обновляем список пользователей
                LoadQrUsers();
                
                MessageBox.Show(this, 
                    $"Пользователь '{addWindow.Result.Username}' успешно добавлен.", 
                    "Успех", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
            }
        }
    }

    // Конвертер для преобразования int в string и обратно (обрабатывает пустые строки)
    // Используется для TotalLabels и ColdLabels в редактируемых колонках DataGrid
    public sealed class IntToStringConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is int intValue)
            {
                return intValue.ToString();
            }
            // Если значение null или не int, возвращаем пустую строку (будет обработано в ConvertBack)
            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is string strValue)
            {
                // Обрабатываем пустую строку - возвращаем DependencyProperty.UnsetValue
                if (string.IsNullOrWhiteSpace(strValue))
                {
                    // Возвращаем UnsetValue, чтобы привязка не обновлялась с пустым значением
                    // Реальное значение будет установлено в DriverGrid_CellEditEnding
                    return System.Windows.DependencyProperty.UnsetValue;
                }
                
                if (int.TryParse(strValue, out int result))
                {
                    return result;
                }
            }
            // Если не удалось распарсить, возвращаем UnsetValue
            return System.Windows.DependencyProperty.UnsetValue;
        }
    }

    // ViewModel для отображения истории в таблице
    public sealed class HistoryRecordViewModel : INotifyPropertyChanged
    {
        private int _totalLabels;
        private int _coldLabels;
        
        public string ClientCode { get; set; } = string.Empty;
        public string Supplier { get; set; } = string.Empty;
        public string RecordDate { get; set; } = string.Empty;
        public string Receiver { get; set; } = string.Empty;
        
        public int TotalLabels 
        { 
            get => _totalLabels;
            set
            {
                // Гарантируем, что значение всегда >= 1 (минимум 1 лист)
                // Это предотвращает ошибки при привязке к TextBox
                int safeValue = value < 1 ? 1 : value;
                if (_totalLabels != safeValue)
                {
                    _totalLabels = safeValue;
                    OnPropertyChanged(nameof(TotalLabels));
                }
            }
        }
        
        public int ColdLabels 
        { 
            get => _coldLabels;
            set
            {
                // Гарантируем, что значение всегда >= 0 (холодных не может быть отрицательным)
                // Это предотвращает ошибки при привязке к TextBox
                int safeValue = value < 0 ? 0 : value;
                if (_coldLabels != safeValue)
                {
                    _coldLabels = safeValue;
                    OnPropertyChanged(nameof(ColdLabels));
                }
            }
        }
        public string StatusText { get; set; } = string.Empty;
        public string WhichOf { get; set; } = string.Empty;
        public string SourceFile { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string PrintedAt { get; set; } = string.Empty;
        public string InvoiceNumber { get; set; } = string.Empty;
        public string RemoteFilePath { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public string Route { get; set; } = string.Empty;

        public HistoryRecordViewModel(SortStatusRecord record)
        {
            ClientCode = record.ClientCode;
            Supplier = record.Supplier;
            RecordDate = record.RecordDate;
            Receiver = record.Receiver;
            // Гарантируем корректные значения при инициализации
            // TotalLabels должен быть минимум 1, ColdLabels минимум 0
            TotalLabels = record.TotalLabels < 1 ? 1 : record.TotalLabels;
            ColdLabels = record.ColdLabels < 0 ? 0 : record.ColdLabels;
            StatusText = record.Status switch
            {
                1 => "Сортировка",
                2 => "Отгружен",
                _ => "Склад"
            };
            WhichOf = record.WhichOf;
            SourceFile = record.SourceFile;
            SourcePath = record.SourcePath;
            Username = record.Username ?? string.Empty;
            if (record.PrintedAt.HasValue)
            {
                PrintedAt = record.PrintedAt.Value.ToString("dd.MM.yyyy HH:mm");
            }
            InvoiceNumber = !string.IsNullOrWhiteSpace(record.InvoiceNumber)
                ? record.InvoiceNumber
                : record.ClientCode;
            RemoteFilePath = record.RemoteFilePath ?? string.Empty;
            Region = record.Region ?? string.Empty;
            Route = record.Route ?? string.Empty;
        }
        
        public event PropertyChangedEventHandler? PropertyChanged;
        
        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}