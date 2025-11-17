using System;

namespace ExSort.Models
{
    /// <summary>
    /// Пользователь, добавленный через QR-код
    /// </summary>
    public sealed class QrUser
    {
        /// <summary>
        /// Штрих-код (уникальный идентификатор)
        /// </summary>
        public string Barcode { get; set; } = string.Empty;

        /// <summary>
        /// Логин пользователя
        /// </summary>
        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// Должность
        /// </summary>
        public string Position { get; set; } = string.Empty;

        /// <summary>
        /// Дата и время добавления
        /// </summary>
        public DateTime AddedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// Пользователь, который добавил этого пользователя (логин)
        /// </summary>
        public string AddedBy { get; set; } = string.Empty;
    }
}

