using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ExSort
{
    public partial class CommonFilterWindow : Window
    {
        private readonly List<FilterItem> _items = new List<FilterItem>();

        public List<string> SelectedItems => _items.Where(i => i.IsSelected).Select(i => i.Value).ToList();

        public CommonFilterWindow(string title, List<string> availableItems, List<string> selectedItems)
        {
            InitializeComponent();
            TitleText.Text = title;

            foreach (var item in availableItems)
            {
                _items.Add(new FilterItem
                {
                    Value = item,
                    IsSelected = selectedItems.Contains(item)
                });
            }

            ItemsList.ItemsSource = _items;
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _items)
            {
                item.IsSelected = true;
            }
            RefreshItems();
        }

        private void DeselectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _items)
            {
                item.IsSelected = false;
            }
            RefreshItems();
        }

        private void ApplyButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void RefreshItems()
        {
            ItemsList.ItemsSource = null;
            ItemsList.ItemsSource = _items;
        }
    }

    public class FilterItem : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _isSelected;

        public string Value { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }
}

