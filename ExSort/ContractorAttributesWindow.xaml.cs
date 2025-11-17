using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    public partial class ContractorAttributesWindow : Window
    {
        private readonly ContractorRecord _contractor;
        private ContractorAttributes? _attributes;

        public ContractorAttributesWindow(ContractorRecord contractor)
        {
            InitializeComponent();
            _contractor = contractor;
            LoadAttributes();
            
            // Подписываемся на изменения конфигурации маршрутов
            RouteConfigService.ConfigChanged += RouteConfigService_ConfigChanged;
        }

        private void RouteConfigService_ConfigChanged(object? sender, RouteConfig config)
        {
            // Обновляем данные при изменении конфигурации
            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    // Сохраняем текущий выбранный маршрут и район
                    string? currentRoute = RouteComboBox.SelectedItem?.ToString();
                    string? currentRegion = RegionComboBox.SelectedItem?.ToString();
                    
                    // Обновляем список маршрутов
                    var updatedConfig = ContractorAttributesService.GetDefaultConfig();
                    RouteComboBox.ItemsSource = updatedConfig.Routes;
                    
                    // Восстанавливаем выбранный маршрут, если он еще существует
                    if (!string.IsNullOrWhiteSpace(currentRoute) && updatedConfig.Routes.Contains(currentRoute))
                    {
                        RouteComboBox.SelectedItem = currentRoute;
                        UpdateDistrictsForRoute(currentRoute);
                        
                        // Восстанавливаем выбранный район, если он еще существует
                        if (!string.IsNullOrWhiteSpace(currentRegion))
                        {
                            var districts = ContractorAttributesService.GetDistrictsByRoute(currentRoute);
                            if (districts.Contains(currentRegion))
                            {
                                RegionComboBox.SelectedItem = currentRegion;
                            }
                        }
                    }
                    else
                    {
                        // Если маршрут больше не существует, обновляем районы для текущего выбора
                        UpdateDistrictsForRoute(RouteComboBox.SelectedItem?.ToString());
                    }
                }
                catch (System.Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ContractorAttributesWindow] Error updating after config change: {ex.Message}");
                }
            });
        }

        protected override void OnClosed(System.EventArgs e)
        {
            // Отписываемся от события при закрытии окна
            RouteConfigService.ConfigChanged -= RouteConfigService_ConfigChanged;
            base.OnClosed(e);
        }

        private void LoadAttributes()
        {
            // Используем только NAME, FULL_NAME не используется
            ObjectNameText.Text = !string.IsNullOrWhiteSpace(_contractor.NAME) 
                ? _contractor.NAME 
                : string.Empty;

            var config = ContractorAttributesService.GetDefaultConfig();
            RouteComboBox.ItemsSource = config.Routes;

            _attributes = ContractorAttributesService.GetAttributes(_contractor.CODE);
            if (_attributes != null)
            {
                // Устанавливаем маршрут
                RouteComboBox.SelectedItem = _attributes.Route;
                
                // Загружаем районы для выбранного маршрута
                UpdateDistrictsForRoute(_attributes.Route);
                
                // Устанавливаем выбранный район
                RegionComboBox.SelectedItem = _attributes.Region;
            }
            else
            {
                // Если атрибутов нет, очищаем список районов
                RegionComboBox.ItemsSource = new List<string>();
            }
        }

        private void RouteComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            string? selectedRoute = RouteComboBox.SelectedItem?.ToString();
            UpdateDistrictsForRoute(selectedRoute);
            
            // Сбрасываем выбранный район при смене маршрута
            RegionComboBox.SelectedItem = null;
        }

        private void UpdateDistrictsForRoute(string? route)
        {
            if (string.IsNullOrWhiteSpace(route))
            {
                RegionComboBox.ItemsSource = new List<string>();
                return;
            }

            var districts = ContractorAttributesService.GetDistrictsByRoute(route);
            RegionComboBox.ItemsSource = districts;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            var attributes = new ContractorAttributes
            {
                ContractorCode = _contractor.CODE,
                ObjectName = ObjectNameText.Text,
                Route = RouteComboBox.SelectedItem?.ToString() ?? string.Empty,
                Region = RegionComboBox.SelectedItem?.ToString() ?? string.Empty
            };

            try
            {
                ContractorAttributesService.SaveAttributes(attributes);
                MessageBox.Show(this, "Атрибуты успешно сохранены", "Сохранение", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show(this, $"Не удалось сохранить атрибуты: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

