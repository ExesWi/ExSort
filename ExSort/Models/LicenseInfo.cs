using System;

namespace ExSort.Models
{
    /// <summary>
    /// Информация о лицензии
    /// </summary>
    public sealed class LicenseInfo
    {
        /// <summary>
        /// Дата начала действия лицензии
        /// </summary>
        public DateTime StartDate { get; set; }

        /// <summary>
        /// Дата окончания действия лицензии
        /// </summary>
        public DateTime EndDate { get; set; }

        /// <summary>
        /// Проверяет, действительна ли лицензия на текущую дату
        /// </summary>
        public bool IsValid()
        {
            DateTime now = DateTime.Now;
            return now >= StartDate && now <= EndDate;
        }

        /// <summary>
        /// Проверяет, истекла ли лицензия
        /// </summary>
        public bool IsExpired()
        {
            return DateTime.Now > EndDate;
        }

        /// <summary>
        /// Получает количество оставшихся дней
        /// </summary>
        public int GetRemainingDays()
        {
            if (IsExpired())
                return 0;

            TimeSpan remaining = EndDate - DateTime.Now;
            return (int)Math.Ceiling(remaining.TotalDays);
        }
    }
}

