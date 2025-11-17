using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Markup;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    public partial class DriverInvoicePrintWindow : Window
    {
        private readonly List<HistoryRecordViewModel> _invoices;
        private readonly DriverInvoiceConfig _config;

        /// <summary>
        /// Событие, которое возникает при успешной печати
        /// </summary>
        public event EventHandler<List<HistoryRecordViewModel>>? Printed;

        // Конфигурируемые данные загружаются из driverinvoice.config

        public DriverInvoicePrintWindow(List<HistoryRecordViewModel> invoices)
        {
            InitializeComponent();
            _invoices = invoices ?? new List<HistoryRecordViewModel>();
            _config = DriverInvoiceConfigService.Load();
            
            // Создаем предпросмотр для каждой накладной
            foreach (var invoice in _invoices)
            {
                var preview = CreateInvoicePreview(invoice);
                InvoicesItems.Items.Add(preview);
            }
        }

        private UIElement CreateInvoicePreview(HistoryRecordViewModel invoice)
        {
            var border = new Border
            {
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(24),
                Margin = new Thickness(8),
                Background = Brushes.White
            };

            var stackPanel = new StackPanel();

            // Заголовок
            stackPanel.Children.Add(MakeText(_config.CompanyName, 24, FontWeights.Bold, new Thickness(0, 0, 0, 12)));
            
            // Дата
            string dateText = !string.IsNullOrEmpty(invoice.RecordDate) 
                ? $"Дата {invoice.RecordDate}г" 
                : $"Дата {DateTime.Now:dd.MM.yyyy}г";
            stackPanel.Children.Add(MakeText(dateText, 14, FontWeights.Bold, new Thickness(0, 0, 0, 8)));

            // Адрес накладной
            if (!string.IsNullOrEmpty(invoice.Receiver))
            {
                stackPanel.Children.Add(MakeText(invoice.Receiver, 14, FontWeights.Bold, new Thickness(0, 0, 0, 8)));
            }

            // Кол мест(листов-наклеек)
            stackPanel.Children.Add(MakeText($"{_config.LabelsHint}: {invoice.TotalLabels}", 14, FontWeights.Bold, new Thickness(0, 0, 0, 16)));

            // Таблица водителей
            var driversTable = CreateDriversTable();
            stackPanel.Children.Add(driversTable);

            // Отпуск груза
            stackPanel.Children.Add(new TextBlock { Height = 40 });
            var releaseSection = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            releaseSection.Children.Add(MakeText("Отпуск груза произвел: ______________________", 13, FontWeights.Bold, new Thickness(0, 0, 0, 4)));
            releaseSection.Children.Add(MakeText("______________(Подпись)", 13, FontWeights.Bold, new Thickness(0, 0, 0, 0)));
            stackPanel.Children.Add(releaseSection);

            border.Child = stackPanel;
            return border;
        }

        private Grid CreateDriversTable()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 16)
            };

            // Определяем колонки (убрали "Кол-во мест")
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) }); // ФИО
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) }); // №ТС
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Возврат денег сумма
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Возврат товара Кол-во мест
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Оплачено
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) }); // Подпись водителя
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) }); // Подпись клиента

            // Заголовок "водители"
            int row = 0;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var driversHeaderStyle = new Style(typeof(TextBlock));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 14.0));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 6, 8, 6)));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
            var driversHeader = CreateTableText("водители", row, 0, driversHeaderStyle);
            Grid.SetColumnSpan(driversHeader, 7);
            grid.Children.Add(driversHeader);

            // Заголовки таблицы - одна строка
            row++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            
            var headerStyle = new Style(typeof(TextBlock));
            headerStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            headerStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 11.0));
            headerStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 8, 8, 8)));
            headerStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
            headerStyle.Setters.Add(new Setter(TextBlock.BackgroundProperty, new SolidColorBrush(Color.FromRgb(217, 217, 217))));
            // Border будет создан в CreateTableText

            grid.Children.Add(CreateTableText("", row, 0, headerStyle)); // Пустая ячейка для ФИО
            grid.Children.Add(CreateTableText(_config.HeaderVehicleNumber, row, 1, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderReturnMoney, row, 2, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderReturnGoods, row, 3, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderPaid, row, 4, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderDriverSign, row, 5, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderClientSign, row, 6, headerStyle));

            // Добавляем строки водителей
            foreach (var driver in _config.Drivers)
            {
                row++;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                
                var cellStyle = new Style(typeof(TextBlock));
                cellStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 11.0));
                cellStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                cellStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 6, 8, 6)));
                cellStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Left));
                cellStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
                // Border будет создан в CreateTableText

                grid.Children.Add(CreateTableText(driver.Name, row, 0, cellStyle));
                
                string tsNumber = !string.IsNullOrEmpty(driver.VehicleNumber) ? $"№ ТС–{driver.VehicleNumber}" : "№ ТС–";
                grid.Children.Add(CreateTableText(tsNumber, row, 1, cellStyle));
                
                grid.Children.Add(CreateTableText("", row, 2, cellStyle)); // Возврат денег сумма
                grid.Children.Add(CreateTableText("", row, 3, cellStyle)); // Возврат товара Кол-во мест
                grid.Children.Add(CreateTableText("", row, 4, cellStyle)); // Оплачено
                grid.Children.Add(CreateTableText("", row, 5, cellStyle)); // Подпись водителя
                grid.Children.Add(CreateTableText("", row, 6, cellStyle)); // Подпись клиента
            }

            return grid;
        }

        private UIElement CreateTableText(string text, int row, int col, Style style)
        {
            var textBlock = new TextBlock
            {
                Style = style
            };
            
            // Поддержка переноса строки через \n
            if (text.Contains("\n"))
            {
                var lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0)
                    {
                        textBlock.Inlines.Add(new System.Windows.Documents.LineBreak());
                    }
                    textBlock.Inlines.Add(new System.Windows.Documents.Run(lines[i]));
                }
            }
            else
            {
                textBlock.Text = text;
            }
            
            // Всегда создаем Border для ячеек таблицы для правильного отображения границ
            var border = new Border
            {
                Child = textBlock,
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Black
            };
            
            // Копируем Background из стиля, если есть
            var backgroundSetter = style.Setters.OfType<Setter>()
                .FirstOrDefault(s => s.Property == TextBlock.BackgroundProperty);
            if (backgroundSetter != null && backgroundSetter.Value is Brush brush)
            {
                border.Background = brush;
            }
            
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            return border;
        }

        private void Print_Click(object sender, RoutedEventArgs e)
        {
            var printDialog = new PrintDialog();
            if (printDialog.ShowDialog() != true)
            {
                return;
            }

            // Альбомная ориентация
            if (printDialog.PrintTicket != null)
            {
                printDialog.PrintTicket.PageOrientation = PageOrientation.Landscape;
            }

            // Создаем документ для печати
            FixedDocument doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = new Size(printDialog.PrintableAreaWidth, printDialog.PrintableAreaHeight);

            foreach (var invoice in _invoices)
            {
                var page = CreateInvoicePage(invoice, doc.DocumentPaginator.PageSize);
                doc.Pages.Add(page);
            }

            printDialog.PrintDocument(doc.DocumentPaginator, "Печать накладных для водителя");
            
            // Уведомляем о успешной печати
            Printed?.Invoke(this, _invoices);
            
            // Закрываем окно после печати
            DialogResult = true;
            Close();
        }

        private PageContent CreateInvoicePage(HistoryRecordViewModel invoice, Size pageSize)
        {
            FixedPage fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height
            };

            Border border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(30, 20, 30, 20),
                Width = pageSize.Width - 60,
                Height = pageSize.Height - 40
            };

            StackPanel panel = new StackPanel();

            // Заголовок
            panel.Children.Add(MakeText(_config.CompanyName, 18, FontWeights.Bold, new Thickness(0, 0, 0, 8)));
            
            // Дата
            string dateText = !string.IsNullOrEmpty(invoice.RecordDate) 
                ? $"Дата {invoice.RecordDate}г" 
                : $"Дата {DateTime.Now:dd.MM.yyyy}г";
            panel.Children.Add(MakeText(dateText, 11, FontWeights.Bold, new Thickness(0, 0, 0, 6)));

            // Адрес накладной
            if (!string.IsNullOrEmpty(invoice.Receiver))
            {
                panel.Children.Add(MakeText(invoice.Receiver, 11, FontWeights.Bold, new Thickness(0, 0, 0, 6)));
            }

            // Кол мест(листов-наклеек)
            panel.Children.Add(MakeText($"{_config.LabelsHint}: {invoice.TotalLabels}", 11, FontWeights.Bold, new Thickness(0, 0, 0, 10)));

            // Таблица водителей
            var driversTable = CreateDriversTableForPrint();
            panel.Children.Add(driversTable);

            // Отпуск груза
            panel.Children.Add(new TextBlock { Height = 20 });
            var releaseSection = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            releaseSection.Children.Add(MakeText("Отпуск груза произвел: ______________________", 11, FontWeights.Bold, new Thickness(0, 0, 0, 4)));
            releaseSection.Children.Add(MakeText("______________(Подпись)", 11, FontWeights.Bold, new Thickness(0, 0, 0, 0)));
            panel.Children.Add(releaseSection);

            border.Child = panel;
            FixedPage.SetLeft(border, 30);
            FixedPage.SetTop(border, 20);
            fixedPage.Children.Add(border);

            PageContent pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            return pageContent;
        }

        private Grid CreateDriversTableForPrint()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };

            // Определяем колонки (убрали "Кол-во мест")
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) }); // ФИО
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) }); // №ТС
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Возврат денег сумма
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Возврат товара Кол-во мест
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Оплачено
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) }); // Подпись водителя
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) }); // Подпись клиента

            // Заголовок "водители"
            int row = 0;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var driversHeaderStyle = new Style(typeof(TextBlock));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 12.0));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(6, 4, 6, 4)));
            driversHeaderStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
            var driversHeader = CreateTableText("водители", row, 0, driversHeaderStyle);
            Grid.SetColumnSpan(driversHeader, 7);
            grid.Children.Add(driversHeader);

            // Заголовки таблицы - одна строка
            row++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            
            var headerStyle = new Style(typeof(TextBlock));
            headerStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            headerStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 9.0));
            headerStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(4, 4, 4, 4)));
            headerStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
            headerStyle.Setters.Add(new Setter(TextBlock.BackgroundProperty, new SolidColorBrush(Color.FromRgb(217, 217, 217))));
            // Border будет создан в CreateTableText

            grid.Children.Add(CreateTableText("", row, 0, headerStyle)); // Пустая ячейка для ФИО
            grid.Children.Add(CreateTableText(_config.HeaderVehicleNumber, row, 1, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderReturnMoney, row, 2, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderReturnGoods, row, 3, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderPaid, row, 4, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderDriverSign, row, 5, headerStyle));
            grid.Children.Add(CreateTableText(_config.HeaderClientSign, row, 6, headerStyle));

            // Строки водителей
            foreach (var driver in _config.Drivers)
            {
                row++;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                
                var cellStyle = new Style(typeof(TextBlock));
                cellStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 9.0));
                cellStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                cellStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(4, 3, 4, 3)));
                cellStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Left));
                cellStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
                // Border будет создан в CreateTableText

                grid.Children.Add(CreateTableText(driver.Name, row, 0, cellStyle));
                
                string tsNumber = !string.IsNullOrEmpty(driver.VehicleNumber) ? $"№ ТС–{driver.VehicleNumber}" : "№ ТС–";
                grid.Children.Add(CreateTableText(tsNumber, row, 1, cellStyle));
                
                grid.Children.Add(CreateTableText("", row, 2, cellStyle)); // Возврат денег сумма
                grid.Children.Add(CreateTableText("", row, 3, cellStyle)); // Возврат товара Кол-во мест
                grid.Children.Add(CreateTableText("", row, 4, cellStyle)); // Оплачено
                grid.Children.Add(CreateTableText("", row, 5, cellStyle)); // Подпись водителя
                grid.Children.Add(CreateTableText("", row, 6, cellStyle)); // Подпись клиента
            }

            return grid;
        }

        private TextBlock MakeText(string text, double fontSize = 12, FontWeight? weight = null, Thickness? margin = null, bool wrap = false)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = weight ?? FontWeights.Normal,
                Margin = margin ?? new Thickness(0, 0, 0, 2),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
            };
        }
    }
}

