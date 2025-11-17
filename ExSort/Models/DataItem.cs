namespace ExSort.Models
{
    public sealed class DataItem
    {
        // Адрес клиента (из таблиц CLIENT, NAMECL, ADDR_CL, POLUCH)
        public string ClientCode { get; set; } = string.Empty;      // CLIENT
        public string ClientName { get; set; } = string.Empty;       // NAMECL
        public string ClientAddress { get; set; } = string.Empty;    // ADDR_CL
        public string Recipient { get; set; } = string.Empty;       // POLUCH

        // Код доставки (из таблиц ADDRID, CL_KOD, CUST_ID)
        public string AddressId { get; set; } = string.Empty;        // ADDRID
        public string ClientKod { get; set; } = string.Empty;       // CL_KOD
        public string CustomerId { get; set; } = string.Empty;      // CUST_ID

        // Источник данных
        public string SourcePath { get; set; } = string.Empty;      // Путь к файлу
        public string SourceFile { get; set; } = string.Empty;      // Имя файла
        public string SourceName { get; set; } = string.Empty;      // Название источника (Катрен, Медчеста, и т.д.)
        
        public DateTime? RecordDate { get; set; }
        
        // Всего клиентов с таким же кодом
        public string TotalClients { get; set; } = string.Empty;

        // Статус накладной: "Склад" или "Сортировка"
        public string Status { get; set; } = "Склад";
        
        // Номер накладной (из разных полей в зависимости от источника)
        public string InvoiceNumber { get; set; } = string.Empty;

        // Специальное поле Пульса (номер из столбца I_NUM)
        public string PulseINum { get; set; } = string.Empty;
        
        // Отображаемое значение номера накладной (для Катрен, Юг, Фармкомплект, Медчеста - только номер накладной, для Пульс - код клиента)
        public string DisplayInvoiceNumber
        {
            get
            {
                string sourceUpper = (SourceName ?? string.Empty).ToUpperInvariant();
                string invoiceNumber = InvoiceNumber ?? string.Empty;
                string clientCode = !string.IsNullOrEmpty(AddressId) ? AddressId :
                                   !string.IsNullOrEmpty(ClientKod) ? ClientKod :
                                   CustomerId ?? string.Empty;
                string pulseINum = PulseINum ?? string.Empty;
                
                // Для Агроресурс - показываем только номер накладной из NOMNAKL (без кода клиента)
                if (sourceUpper.Contains("АГРОРЕСУРС"))
                {
                    // Для Агроресурса показываем только номер накладной из NOMNAKL
                    return invoiceNumber ?? string.Empty;
                }
                
                // Для Катрен, Юг, Фармкомплект, Медчеста - показываем только номер накладной (без кода клиента)
                if (sourceUpper.Contains("КАТРЕН") || 
                    sourceUpper.Contains("ЮГ") || 
                    sourceUpper.Contains("ФАРМКОМПЛЕКТ") || 
                    sourceUpper.Contains("МЕДЧЕСТА"))
                {
                    // Если есть номер накладной - показываем только его
                    if (!string.IsNullOrWhiteSpace(invoiceNumber))
                    {
                        return invoiceNumber;
                    }
                    // Если номера накладной нет - показываем код клиента
                    else if (!string.IsNullOrWhiteSpace(clientCode))
                    {
                        return clientCode;
                    }
                }
                // Для Пульс - берём значение из I_NUM (если есть), иначе код клиента
                else if (sourceUpper.Contains("ПУЛЬС"))
                {
                    if (!string.IsNullOrWhiteSpace(pulseINum))
                    {
                        return pulseINum;
                    }
                    if (!string.IsNullOrWhiteSpace(clientCode))
                    {
                        return clientCode;
                    }
                }
                // Для других - показываем только код клиента (номер накладной не используется)
                else
                {
                    if (!string.IsNullOrWhiteSpace(clientCode))
                    {
                        return clientCode;
                    }
                }
                
                return string.Empty;
            }
        }
    }
}


