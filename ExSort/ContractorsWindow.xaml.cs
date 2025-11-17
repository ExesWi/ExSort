using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using ExSort.Services;

namespace ExSort
{
    public partial class ContractorsWindow : Window
    {
        public ContractorsWindow()
        {
            InitializeComponent();
        }

        public async Task LoadAsync()
        {
            List<ContractorRecord> rows;
            try
            {
                rows = await SqlTestRunner.RunAsync().ConfigureAwait(true);
            }
            catch (System.Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            Grid.ItemsSource = rows;
            CountText.Text = rows.Count.ToString();
            Grid.SelectionChanged += Grid_SelectionChanged;
        }

        private void Grid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            AttributesButton.IsEnabled = Grid.SelectedItem != null;
        }

        private void AttributesButton_Click(object sender, RoutedEventArgs e)
        {
            if (Grid.SelectedItem is not ContractorRecord selected)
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
    }
}


