using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    /// <summary>
    /// Interaction logic for AddQrUserWindow.xaml
    /// </summary>
    public partial class AddQrUserWindow : Window
    {
        private readonly string _addedBy;

        public QrUser? Result { get; private set; }

        public AddQrUserWindow(string addedBy)
        {
            InitializeComponent();
            _addedBy = addedBy;
            
            // Заполняем список должностей
            PositionComboBox.ItemsSource = new List<string>
            {
                "Приемка",
                "Недовоз",
                "Зав.склад",
                "Директор",
                "Программист"
            };

            // Фокус на поле штрих-кода
            Loaded += (s, e) => BarcodeTextBox.Focus();
        }

        private void BarcodeTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        private void BarcodeTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            // При нажатии Enter переходим к полю логина
            if (e.Key == Key.Enter)
            {
                UsernameTextBox.Focus();
                UsernameTextBox.SelectAll();
                e.Handled = true;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            // Валидация
            string barcode = BarcodeTextBox.Text?.Trim() ?? string.Empty;
            string username = UsernameTextBox.Text?.Trim() ?? string.Empty;
            string position = PositionComboBox.SelectedItem?.ToString() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(barcode))
            {
                MessageBox.Show(this, 
                    "Введите штрих-код.", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Warning);
                BarcodeTextBox.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                MessageBox.Show(this, 
                    "Введите логин пользователя.", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Warning);
                UsernameTextBox.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(position))
            {
                MessageBox.Show(this, 
                    "Выберите должность.", 
                    "Ошибка", 
                    MessageBoxButton.OK, 
                    MessageBoxImage.Warning);
                PositionComboBox.Focus();
                return;
            }

            // Проверяем, не существует ли уже пользователь с таким штрих-кодом
            try
            {
                var existingUsers = QrUserService.LoadAll();
                if (existingUsers.Any(u => string.Equals(u.Barcode, barcode, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, 
                        $"Пользователь с штрих-кодом '{barcode}' уже существует.", 
                        "Ошибка", 
                        MessageBoxButton.OK, 
                        MessageBoxImage.Warning);
                    BarcodeTextBox.Focus();
                    BarcodeTextBox.SelectAll();
                    return;
                }

                // Проверяем, не существует ли уже пользователь с таким логином
                if (existingUsers.Any(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, 
                        $"Пользователь с логином '{username}' уже существует.", 
                        "Ошибка", 
                        MessageBoxButton.OK, 
                        MessageBoxImage.Warning);
                    UsernameTextBox.Focus();
                    UsernameTextBox.SelectAll();
                    return;
                }

                // Создаем нового пользователя
                var newUser = new QrUser
                {
                    Barcode = barcode,
                    Username = username,
                    Position = position,
                    AddedAt = DateTime.Now,
                    AddedBy = _addedBy
                };

                // Сохраняем
                QrUserService.AddUser(newUser);

                Result = newUser;
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, 
                    $"Не удалось сохранить пользователя: {ex.Message}", 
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

