using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ExSort.Services;

namespace ExSort
{
    public partial class LoginWindow : Window
    {
        private readonly AuthService _authService = new AuthService();
        private bool _isQrCodeMode = false;

        public string? Username { get; private set; }

        public LoginWindow()
        {
            InitializeComponent();
            
            // Подписываемся на события RadioButton после инициализации
            if (LoginPasswordRadio != null)
            {
                LoginPasswordRadio.Checked += LoginMode_Changed;
            }
            if (QrCodeRadio != null)
            {
                QrCodeRadio.Checked += LoginMode_Changed;
            }
            
            // Устанавливаем начальное состояние после загрузки
            Loaded += LoginWindow_Loaded;
        }

        private void LoginWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Устанавливаем начальное состояние (режим логин/пароль)
            _isQrCodeMode = false;
            
            if (LoginPasswordPanel != null)
            {
                LoginPasswordPanel.Visibility = Visibility.Visible;
            }
            if (QrCodePanel != null)
            {
                QrCodePanel.Visibility = Visibility.Collapsed;
            }
            
            // Фокус на поле ввода при загрузке
            if (UsernameTextBox != null)
            {
                UsernameTextBox.Focus();
            }
        }

        private void LoginMode_Changed(object sender, RoutedEventArgs e)
        {
            // Проверяем, что элементы инициализированы
            if (LoginPasswordPanel == null || QrCodePanel == null)
            {
                return;
            }

            if (sender is System.Windows.Controls.RadioButton radioButton)
            {
                _isQrCodeMode = radioButton == QrCodeRadio;
                
                // Переключаем видимость панелей
                if (_isQrCodeMode)
                {
                    LoginPasswordPanel.Visibility = Visibility.Collapsed;
                    QrCodePanel.Visibility = Visibility.Visible;
                    
                    // Фокусируем поле QR-кода только если оно доступно
                    if (QrCodeTextBox != null)
                    {
                        QrCodeTextBox.Focus();
                    }
                    
                    if (MessageText != null)
                    {
                        MessageText.Text = string.Empty;
                    }
                }
                else
                {
                    LoginPasswordPanel.Visibility = Visibility.Visible;
                    QrCodePanel.Visibility = Visibility.Collapsed;
                    
                    // Фокусируем поле логина только если оно доступно
                    if (UsernameTextBox != null)
                    {
                        UsernameTextBox.Focus();
                    }
                    
                    if (MessageText != null)
                    {
                        MessageText.Text = string.Empty;
                    }
                }
            }
        }

        private void QrCodeTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBox textBox)
            {
                textBox.SelectAll();
            }
            // Обновляем стиль Border при фокусе
            if (QrCodeBorder != null)
            {
                var brushConverter = new BrushConverter();
                QrCodeBorder.BorderBrush = (Brush)brushConverter.ConvertFromString("#2563EB");
                QrCodeBorder.BorderThickness = new Thickness(2);
            }
        }

        private void QrCodeTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            // Возвращаем обычный стиль Border
            if (QrCodeBorder != null)
            {
                var brushConverter = new BrushConverter();
                QrCodeBorder.BorderBrush = (Brush)brushConverter.ConvertFromString("#E5E7EB");
                QrCodeBorder.BorderThickness = new Thickness(1);
            }
        }

        private void QrCodeTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            // При нажатии Enter выполняем вход
            if (e.Key == Key.Enter)
            {
                LoginButton_Click(sender, e);
                e.Handled = true;
            }
        }

        private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            // При нажатии Enter выполняем вход
            if (e.Key == Key.Enter)
            {
                LoginButton_Click(sender, e);
                e.Handled = true;
            }
        }

        private void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            if (MessageText != null)
            {
                MessageText.Text = string.Empty;
            }

            if (_isQrCodeMode)
            {
                // Вход через QR-код
                if (QrCodeTextBox == null || MessageText == null)
                {
                    return;
                }

                string qrCode = QrCodeTextBox.Text?.Trim() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(qrCode))
                {
                    MessageText.Text = "Введите или отсканируйте QR-код";
                    QrCodeTextBox.Focus();
                    return;
                }

                try
                {
                    // Проверяем QR-код в базе пользователей QR
                    var qrUser = _authService.ValidateQrCode(qrCode);
                    if (qrUser == null)
                    {
                        MessageText.Text = "QR-код не найден или неверный";
                        QrCodeTextBox.Focus();
                        QrCodeTextBox.SelectAll();
                        return;
                    }

                    // Успешный вход
                    Username = qrUser.Username;
                    DialogResult = true;
                }
                catch (Exception ex)
                {
                    MessageText.Text = $"Ошибка: {ex.Message}";
                    System.Diagnostics.Debug.WriteLine($"[Login] QR code validation error: {ex.Message}");
                }
            }
            else
            {
                // Вход через логин/пароль
                if (UsernameTextBox == null || PasswordBox == null || MessageText == null)
                {
                    return;
                }

                string username = UsernameTextBox.Text;
                string password = PasswordBox.Password;

                bool ok = _authService.ValidateCredentials(username, password);
                if (!ok)
                {
                    MessageText.Text = "Неверный логин или пароль";
                    UsernameTextBox.Focus();
                    return;
                }

                Username = username;
                DialogResult = true;
            }
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }
    }
}


