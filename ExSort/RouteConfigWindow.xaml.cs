using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    public partial class RouteConfigWindow : Window
    {
        private RouteConfig _config;
        private RouteInfo? _selectedRoute;

        public RouteConfigWindow()
        {
            InitializeComponent();
            LoadConfig();
            // Инициализируем состояние элементов
            DistrictsListBox.IsEnabled = false;
            NewDistrictTextBox.IsEnabled = false;
        }

        private void LoadConfig()
        {
            _config = RouteConfigService.Load();
            RoutesListBox.ItemsSource = _config.Routes.OrderBy(r => r.Name).ToList();
        }

        private void RoutesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedRoute = RoutesListBox.SelectedItem as RouteInfo;
            if (_selectedRoute != null)
            {
                DistrictsTitle.Text = $"Районы для маршрута: {_selectedRoute.Name}";
                DistrictsListBox.ItemsSource = new ObservableCollection<string>(_selectedRoute.Districts);
                DistrictsListBox.IsEnabled = true;
                NewDistrictTextBox.IsEnabled = true;
            }
            else
            {
                DistrictsTitle.Text = "Районы для маршрута:";
                DistrictsListBox.ItemsSource = null;
                DistrictsListBox.IsEnabled = false;
                NewDistrictTextBox.IsEnabled = false;
            }
        }

        private void AddRouteButton_Click(object sender, RoutedEventArgs e)
        {
            var inputDialog = new Window
            {
                Title = "Добавить маршрут",
                Width = 400,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize
            };

            var grid = new Grid { Margin = new Thickness(20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = "Введите название маршрута:",
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(label, 0);

            var textBox = new TextBox
            {
                FontSize = 14,
                Height = 32,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = "М:"
            };
            Grid.SetRow(textBox, 1);
            textBox.Focus();
            textBox.SelectAll();

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 15, 0, 0)
            };
            Grid.SetRow(buttonPanel, 2);

            var okButton = new Button
            {
                Content = "ОК",
                Width = 80,
                Height = 32,
                Margin = new Thickness(0, 0, 10, 0),
                IsDefault = true
            };
            okButton.Click += (s, args) => inputDialog.DialogResult = true;

            var cancelButton = new Button
            {
                Content = "Отмена",
                Width = 80,
                Height = 32,
                IsCancel = true
            };

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);

            grid.Children.Add(label);
            grid.Children.Add(textBox);
            grid.Children.Add(buttonPanel);

            inputDialog.Content = grid;

            if (inputDialog.ShowDialog() == true)
            {
                string routeName = textBox.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(routeName))
                {
                    return;
                }

                // Проверяем, не существует ли уже такой маршрут
                if (_config.Routes.Any(r => string.Equals(r.Name, routeName, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, 
                        $"Маршрут '{routeName}' уже существует.", 
                        "Ошибка", 
                        MessageBoxButton.OK, 
                        MessageBoxImage.Warning);
                    return;
                }

                var newRoute = new RouteInfo
                {
                    Name = routeName,
                    Districts = new System.Collections.Generic.List<string>()
                };

                _config.Routes.Add(newRoute);
                RoutesListBox.ItemsSource = _config.Routes.OrderBy(r => r.Name).ToList();
                RoutesListBox.SelectedItem = newRoute;
            }
        }

        private void DeleteRouteButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedRoute == null)
            {
                MessageBox.Show(this, 
                    "Выберите маршрут для удаления.", 
                    "Внимание", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(this,
                $"Вы уверены, что хотите удалить маршрут '{_selectedRoute.Name}' и все его районы?",
                "Подтверждение удаления",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _config.Routes.Remove(_selectedRoute);
                RoutesListBox.ItemsSource = _config.Routes.OrderBy(r => r.Name).ToList();
                RoutesListBox.SelectedItem = null;
                _selectedRoute = null;
                DistrictsListBox.ItemsSource = null;
            }
        }

        private void AddDistrictButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedRoute == null)
            {
                MessageBox.Show(this, 
                    "Выберите маршрут для добавления района.", 
                    "Внимание", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
                return;
            }

            string districtName = NewDistrictTextBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(districtName))
            {
                MessageBox.Show(this, 
                    "Введите название района.", 
                    "Внимание", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
                return;
            }

            // Проверяем, не существует ли уже такой район
            if (_selectedRoute.Districts.Any(d => string.Equals(d, districtName, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(this, 
                    $"Район '{districtName}' уже существует в этом маршруте.", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Warning);
                return;
            }

            _selectedRoute.Districts.Add(districtName);
            DistrictsListBox.ItemsSource = new ObservableCollection<string>(_selectedRoute.Districts);
            NewDistrictTextBox.Clear();
            NewDistrictTextBox.Focus();
        }

        private void DeleteDistrictButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedRoute == null || sender is not Button button || button.Tag is not string districtName)
            {
                return;
            }

            var result = MessageBox.Show(this,
                $"Вы уверены, что хотите удалить район '{districtName}'?",
                "Подтверждение удаления",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _selectedRoute.Districts.Remove(districtName);
                DistrictsListBox.ItemsSource = new ObservableCollection<string>(_selectedRoute.Districts);
            }
        }

        private void NewDistrictTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddDistrictButton_Click(sender, e);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                RouteConfigService.Save(_config);
                MessageBox.Show(this, 
                    "Конфигурация успешно сохранена.", 
                    "Успех", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, 
                    $"Не удалось сохранить конфигурацию: {ex.Message}", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}