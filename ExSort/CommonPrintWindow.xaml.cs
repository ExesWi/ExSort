using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ExSort.Models;
using ExSort.Services;

namespace ExSort
{
    public partial class CommonPrintWindow : Window
    {
        private readonly List<HistoryRecordViewModel> _records;
        private readonly Dictionary<string, string> _contractorReceivers = new Dictionary<string, string>(); // Кэш получателей с NAME — ADDRESS
        private const int RowsPerPage = 20; // Количество строк на странице

        public CommonPrintWindow(List<HistoryRecordViewModel> records)
        {
            InitializeComponent();
            _records = records ?? new List<HistoryRecordViewModel>();
            Loaded += async (s, e) => await LoadContractorDataAsync();
        }

        private async System.Threading.Tasks.Task LoadContractorDataAsync()
        {
            // Загружаем данные контрагентов для всех записей
            var uniqueClientCodes = _records.Select(r => r.ClientCode).Distinct().ToList();
            
            foreach (var clientCode in uniqueClientCodes)
            {
                if (string.IsNullOrWhiteSpace(clientCode))
                {
                    continue;
                }

                try
                {
                    var contractor = await SqlTestRunner.FindByCodeAsync(clientCode);
                    if (contractor != null && !string.IsNullOrWhiteSpace(contractor.NAME))
                    {
                        // В разделе "Общее" для таблицы используем NAME — ADDRESS (полное название с адресом)
                        var parts = new List<string>();
                        parts.Add(contractor.NAME.Trim());
                        
                        if (!string.IsNullOrWhiteSpace(contractor.ADDRESS))
                        {
                            parts.Add(contractor.ADDRESS.Trim());
                        }

                        if (parts.Count > 0)
                        {
                            _contractorReceivers[clientCode] = string.Join(" — ", parts);
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[CommonPrintWindow] Failed to load contractor for {clientCode}: {ex.Message}");
                    // В случае ошибки используем сохраненное значение из record.Receiver
                }
            }

            // После загрузки данных контрагентов генерируем превью
            GeneratePreview();
        }

        private void GeneratePreview()
        {
            var pages = new List<FrameworkElement>();
            int recordIndex = 0;
            int pageNumber = 1;

            while (recordIndex < _records.Count)
            {
                // Передняя сторона листа
                var frontRecords = _records.Skip(recordIndex).Take(RowsPerPage).ToList();
                var frontPage = CreatePage(frontRecords, pageNumber, true);
                pages.Add(frontPage);
                recordIndex += frontRecords.Count;

                // Если есть еще записи, создаем обратную сторону того же листа
                if (recordIndex < _records.Count)
                {
                    var backRecords = _records.Skip(recordIndex).Take(RowsPerPage).ToList();
                    var backPage = CreatePage(backRecords, pageNumber, false);
                    pages.Add(backPage);
                    recordIndex += backRecords.Count;
                }

                pageNumber++;
            }

            PagesContainer.Children.Clear();
            foreach (var page in pages)
            {
                var border = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                    BorderThickness = new Thickness(2),
                    Margin = new Thickness(0, 0, 0, 20),
                    Padding = new Thickness(24),
                    CornerRadius = new CornerRadius(4)
                };
                border.Child = page;
                PagesContainer.Children.Add(border);
            }
        }

        private FrameworkElement CreatePage(List<HistoryRecordViewModel> records, int pageNumber, bool isFrontSide)
        {
            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.Margin = new Thickness(20);

            // Заголовок с AF2 и номером страницы
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.Margin = new Thickness(0, 0, 0, 15);

            var af2Text = new TextBlock
            {
                Text = "AF2",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Montserrat, Segoe UI"),
                Foreground = Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid.SetColumn(af2Text, 0);
            headerGrid.Children.Add(af2Text);

            var pageText = new TextBlock
            {
                Text = $"Конечный лист: {pageNumber}",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Montserrat, Segoe UI"),
                Foreground = Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(pageText, 1);
            headerGrid.Children.Add(pageText);

            var sideText = new TextBlock
            {
                Text = isFrontSide ? "Лицевая сторона" : "Обратная сторона",
                FontSize = 13,
                FontFamily = new FontFamily("Montserrat, Segoe UI"),
                Foreground = new SolidColorBrush(Color.FromRgb(100, 100, 100)),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(sideText, 2);
            headerGrid.Children.Add(sideText);

            Grid.SetRow(headerGrid, 0);
            mainGrid.Children.Add(headerGrid);

            // Таблица с данными - создаем вручную из Grid
            // Таблица с данными
            var tableGrid = new Grid();
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) }); // Аптека
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Фикс.кол-во мест
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Холодных
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Для Стар.отгрузки
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Для водителя
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) }); // Для клиента

            // Заголовки таблицы
            tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int currentRow = 0;

            var headers = new[] { "Аптека", "Фикс.кол-во мест", "Холодных", "Для Стар.отгрузки:", "Для водителя:", "Для клиента:" };
            for (int col = 0; col < headers.Length; col++)
            {
                var headerBorder = new Border
                {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 0)),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)),
                    Padding = new Thickness(12, 10, 12, 10)
                };
                var headerText = new TextBlock
                {
                    Text = headers[col],
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    FontFamily = new FontFamily("Montserrat, Segoe UI"),
                    TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0, 0, 0))
                };
                headerBorder.Child = headerText;
                Grid.SetRow(headerBorder, currentRow);
                Grid.SetColumn(headerBorder, col);
                tableGrid.Children.Add(headerBorder);
            }
            currentRow++;

            // Строки данных
            foreach (var record in records)
            {
                tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // Аптека (Получатель) - в разделе "Общее" используем NAME — ADDRESS из контрагента
                string receiverText = record.Receiver ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(record.ClientCode) && 
                    _contractorReceivers.TryGetValue(record.ClientCode, out var contractorReceiver))
                {
                    receiverText = contractorReceiver; // Используем NAME — ADDRESS из контрагента
                }
                var cell1 = CreateTableCell(receiverText, 0, currentRow);
                tableGrid.Children.Add(cell1);

                // Фикс.кол-во мест (Всего листов)
                var cell2 = CreateTableCell(record.TotalLabels.ToString(), 1, currentRow);
                tableGrid.Children.Add(cell2);

                // Холодных
                var cell3 = CreateTableCell(record.ColdLabels.ToString(), 2, currentRow);
                tableGrid.Children.Add(cell3);

                // Для Стар.отгрузки (пустая ячейка)
                var cell4 = CreateEmptySignatureCell(3, currentRow);
                tableGrid.Children.Add(cell4);

                // Для водителя (пустая ячейка)
                var cell5 = CreateEmptySignatureCell(4, currentRow);
                tableGrid.Children.Add(cell5);

                // Для клиента (пустая ячейка)
                var cell6 = CreateEmptySignatureCell(5, currentRow);
                tableGrid.Children.Add(cell6);

                currentRow++;
            }

            Grid.SetRow(tableGrid, 1);
            mainGrid.Children.Add(tableGrid);

            return mainGrid;
        }

        private Border CreateTableCell(string text, int column, int row)
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 0)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Background = Brushes.White
            };
            var textBlock = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Montserrat, Segoe UI"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0, 0, 0))
            };
            border.Child = textBlock;
            Grid.SetRow(border, row);
            Grid.SetColumn(border, column);
            return border;
        }

        private Border CreateEmptySignatureCell(int column, int row)
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                BorderThickness = new Thickness(1),
                Height = 40,
                Background = Brushes.White
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, column);
            return border;
        }



        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var printDialog = new PrintDialog();
                if (printDialog.ShowDialog() == true)
                {
                    // Альбомная ориентация для наклеек AF2
                    if (printDialog.PrintTicket != null)
                    {
                        printDialog.PrintTicket.PageOrientation = PageOrientation.Landscape;
                    }

                    var document = new FixedDocument();
                    var pageSize = new Size(printDialog.PrintableAreaWidth, printDialog.PrintableAreaHeight);
                    document.DocumentPaginator.PageSize = pageSize;

                    int recordIndex = 0;
                    int pageNumber = 1;

                    while (recordIndex < _records.Count)
                    {
                        // Передняя сторона листа
                        var frontRecords = _records.Skip(recordIndex).Take(RowsPerPage).ToList();
                        var frontPage = CreatePrintPage(frontRecords, pageNumber, true, pageSize);
                        document.Pages.Add(frontPage);
                        recordIndex += frontRecords.Count;

                        // Если есть еще записи, создаем обратную сторону того же листа
                        if (recordIndex < _records.Count)
                        {
                            var backRecords = _records.Skip(recordIndex).Take(RowsPerPage).ToList();
                            var backPage = CreatePrintPage(backRecords, pageNumber, false, pageSize);
                            document.Pages.Add(backPage);
                            recordIndex += backRecords.Count;
                        }

                        pageNumber++;
                    }

                    printDialog.PrintDocument(document.DocumentPaginator, "Наклейки AF2");
                    MessageBox.Show(this, "Печать завершена", "Информация", 
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    DialogResult = true;
                    Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Ошибка при печати: {ex.Message}", "Ошибка", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private PageContent CreatePrintPage(List<HistoryRecordViewModel> records, int pageNumber, bool isFrontSide, Size pageSize)
        {
            var pageContent = new PageContent();
            // PrintDialog уже учитывает альбомную ориентацию в pageSize
            var fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height
            };

            var pageElement = CreatePage(records, pageNumber, isFrontSide);
            FixedPage.SetLeft(pageElement, 20);
            FixedPage.SetTop(pageElement, 20);
            fixedPage.Children.Add(pageElement);

            pageContent.Child = fixedPage;
            return pageContent;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

