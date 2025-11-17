using System.Collections.Generic;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Markup;
using ExSort.Models;

namespace ExSort
{
    public partial class LabelPreviewWindow : Window
    {
        private readonly List<LabelPrintModel> _labels;

        /// <summary>
        /// Событие, которое возникает при успешной печати
        /// </summary>
        public event EventHandler? Printed;

        public LabelPreviewWindow(List<LabelPrintModel> labels)
        {
            InitializeComponent();
            _labels = labels;
            LabelsItems.ItemsSource = _labels;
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

            foreach (var label in _labels)
            {
                var page = CreateLabelPage(label, doc.DocumentPaginator.PageSize);
                doc.Pages.Add(page);
            }

            printDialog.PrintDocument(doc.DocumentPaginator, "Печать наклеек");

            // Уведомляем о успешной печати
            Printed?.Invoke(this, EventArgs.Empty);
            
            // Закрываем окно после печати
            DialogResult = true;
            Close();
        }

        private PageContent CreateLabelPage(LabelPrintModel label, Size pageSize)
        {
            FixedPage fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height
            };

            Border card = new Border
            {
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16),
                Margin = new Thickness(24),
                Width = pageSize.Width - 48
            };

            StackPanel panel = new StackPanel();
            panel.Children.Add(MakeText($"Место:{label.LabelIndex}", 26, FontWeights.Bold, new Thickness(0, 0, 0, 8)));

            Grid details = new Grid();
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            
            int rowCount = 3; // Показываем только: Номер накладной, Прайс, Дата накладной
            for (int r = 0; r < rowCount; r++) details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            
            int currentRow = 0;
            // Удалена строка "Мест всего" по требованию
            
            details.Children.Add(MakeGridText("Номер накладной", currentRow, 0, 26, FontWeights.Bold));
            details.Children.Add(MakeGridText(label.InvoiceNumber, currentRow, 2, 26, FontWeights.Bold));
            currentRow++;
            
            details.Children.Add(MakeGridText("Прайс", currentRow, 0, 26, FontWeights.Bold));
            details.Children.Add(MakeGridText(label.PriceCode, currentRow, 2, 26, FontWeights.Bold));
            currentRow++;
            
            details.Children.Add(MakeGridText("Дата накладной", currentRow, 0, 26, FontWeights.Bold));
            details.Children.Add(MakeGridText(label.InvoiceDate, currentRow, 2, 26, FontWeights.Bold));
            panel.Children.Add(details);

            panel.Children.Add(MakeText("Получатель:", 12, FontWeights.Bold));
            panel.Children.Add(MakeText(label.BuyerHeader, 48, FontWeights.Bold, new Thickness(0,4,0,4), true));
            panel.Children.Add(MakeText(label.Customer, 48, FontWeights.Bold, null, true));

            Border coldBadge = new Border
            {
                Background = Brushes.LightGray,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8,4,8,4),
                Margin = new Thickness(0,8,0,0),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            coldBadge.Child = MakeText($"Холод: {label.Cold}", 20, FontWeights.SemiBold);
            panel.Children.Add(coldBadge);

            if (!string.IsNullOrWhiteSpace(label.PrintedAt))
            {
                panel.Children.Add(MakeText($"Время печати: {label.PrintedAt}", 16, FontWeights.Normal, new Thickness(0,4,0,0)));
            }

            card.Child = panel;
            FixedPage.SetLeft(card, 0);
            FixedPage.SetTop(card, 0);
            fixedPage.Children.Add(card);

            PageContent pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            return pageContent;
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

        private TextBlock MakeGridText(string text, int row, int col, double fontSize = 12, FontWeight? fontWeight = null)
        {
            var tb = MakeText(text, fontSize, fontWeight ?? FontWeights.Normal);
            Grid.SetRow(tb, row);
            Grid.SetColumn(tb, col);
            return tb;
        }
    }
}


