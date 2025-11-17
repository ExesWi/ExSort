using System;
using System.Text.Json.Serialization;

namespace ExSort.Models
{
    /// <summary>
    /// Модель для хранения статуса накладной в sortstatus.config
    /// </summary>
    public sealed class SortStatusRecord
    {
        /// <summary>
        /// Код клиента (уникальный идентификатор накладной)
        /// </summary>
        public string ClientCode { get; set; } = string.Empty;

        /// <summary>
        /// Отображаемый номер накладной (может отличаться от кода клиента)
        /// </summary>
        public string InvoiceNumber { get; set; } = string.Empty;

        /// <summary>
        /// Источник (поставщик)
        /// </summary>
        public string Supplier { get; set; } = string.Empty;

        /// <summary>
        /// Дата записи
        /// </summary>
        public string RecordDate { get; set; } = string.Empty;

        /// <summary>
        /// Путь к файлу
        /// </summary>
        public string SourcePath { get; set; } = string.Empty;

        /// <summary>
        /// Имя файла
        /// </summary>
        public string SourceFile { get; set; } = string.Empty;

        /// <summary>
        /// Получатель (адрес клиента)
        /// </summary>
        public string Receiver { get; set; } = string.Empty;

        /// <summary>
        /// Всего листов
        /// </summary>
        public int TotalLabels { get; set; }

        /// <summary>
        /// Количество холодных листов
        /// </summary>
        public int ColdLabels { get; set; }

        /// <summary>
        /// Статус: 0 = "Склад", 1 = "Сортировка", 2 = "Отгружен"
        /// </summary>
        public int Status { get; set; } = 0;

        /// <summary>
        /// Дополнительная информация для идентификации (например, "Какая из:")
        /// </summary>
        public string WhichOf { get; set; } = string.Empty;

        /// <summary>
        /// Логин пользователя, который распечатал накладную
        /// </summary>
        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// Время (UTC), когда статус был в последний раз обновлен
        /// </summary>
        public DateTime StatusUpdatedUtc { get; set; }

        /// <summary>
        /// Время (UTC), когда накладная со статусом "Сортировка" была отправлена на FTP
        /// </summary>
        public DateTime? SortingUploadedUtc { get; set; }

        /// <summary>
        /// Время (локальное), когда накладная была отправлена на печать
        /// </summary>
        public DateTime? PrintedAt { get; set; }

        /// <summary>
        /// Относительный путь к файлу на FTP, из которого была загружена накладная
        /// </summary>
        [JsonIgnore]
        public string? RemoteFilePath { get; set; }

        /// <summary>
        /// Регион контрагента
        /// </summary>
        public string Region { get; set; } = string.Empty;

        /// <summary>
        /// Маршрут контрагента
        /// </summary>
        public string Route { get; set; } = string.Empty;
    }
}

