using System;
using System.Windows;

namespace ExSort
{
    public partial class PrintOptionsWindow : Window
    {
        public int TotalLabels { get; private set; } = 1;
        public int ColdLabels { get; private set; } = 0;

        public PrintOptionsWindow()
        {
            InitializeComponent();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TotalTextBox.Text.Trim(), out int total) || total <= 0)
            {
                MessageBox.Show(this, "Введите корректное число листов (>=1).", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(ColdTextBox.Text.Trim(), out int cold) || cold < 0)
            {
                MessageBox.Show(this, "Введите корректное число холодов (>=0).", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (cold > total)
            {
                cold = total;
            }

            TotalLabels = total;
            ColdLabels = cold;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}


