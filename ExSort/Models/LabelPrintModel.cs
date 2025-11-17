namespace ExSort.Models
{
    public sealed class LabelPrintModel
    {
        public int LabelIndex { get; set; }                        // Номер места (1..N)
        public int TotalLabels { get; set; }                       // Накладных всего (листов)
        public string Place { get; set; } = string.Empty;          // Детали места ("N (+X от Катрен, ...)" если нужно)
        public string WhichOf { get; set; } = string.Empty;        // "Какая из: N из M"
        public string InvoiceNumber { get; set; } = string.Empty;  // Номер накладной = код клиента
        public string InvoiceDate { get; set; } = string.Empty;    // Дата накладной = дата записи
        public string Customer { get; set; } = string.Empty;       // Покупатель = адрес клиента
        public string Cold { get; set; } = "Нет";                 // Холод: Да/Нет
        public string Supplier { get; set; } = string.Empty;       // Поставщик
        public string BuyerHeader { get; set; } = string.Empty;    // "32069 Аптека ..." (код + имя)
        public string PriceCode { get; set; } = string.Empty;       // Прайс: Афарма2*
        public string PrintedAt { get; set; } = string.Empty;      // Время печати
    }
}

