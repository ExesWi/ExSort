using System.Collections.Generic;

namespace ExSort.Models
{
    public sealed class DriverInvoiceConfig
    {
        public string CompanyName { get; set; } = "ООО « АФАРМА 2 »";
        public string LabelsHint { get; set; } = "Тут будут кол мест(листов-наклеек)";

        // Headers
        public string HeaderVehicleNumber { get; set; } = "№ТС";
        public string HeaderReturnMoney { get; set; } = "Возврат денег\nсумма";
        public string HeaderReturnGoods { get; set; } = "Возврат товара\nКол-во мест";
        public string HeaderPaid { get; set; } = "Оплачено";
        public string HeaderDriverSign { get; set; } = "Подпись водителя";
        public string HeaderClientSign { get; set; } = "Подпись клиента";

        public List<DriverItem> Drivers { get; set; } = new List<DriverItem>();
    }

    public sealed class DriverItem
    {
        public string Name { get; set; } = string.Empty;
        public string VehicleNumber { get; set; } = string.Empty;
    }
}


