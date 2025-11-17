using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Controls;
using ExSort.Services;

namespace ExSort.UserControls
{
    public partial class ContractorsView : UserControl
    {
        public ContractorsView()
        {
            InitializeComponent();
            LoadContractorsAsync();
        }

        private async void LoadContractorsAsync()
        {
            try
            {
                var contractors = await SqlTestRunner.RunAsync();
                ContractorsGrid.ItemsSource = contractors;
                CountText.Text = contractors.Count.ToString();
            }
            catch
            {
                CountText.Text = "0";
            }
        }
    }
}

