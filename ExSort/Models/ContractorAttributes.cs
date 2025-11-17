using System;
using System.Collections.Generic;

namespace ExSort.Models
{
    /// <summary>
    /// Дополнительные атрибуты контрагента (регион, маршрут)
    /// </summary>
    public sealed class ContractorAttributes
    {
        /// <summary>
        /// Код контрагента (ключ)
        /// </summary>
        public string ContractorCode { get; set; } = string.Empty;

        /// <summary>
        /// Наименование контрагента (NAME)
        /// </summary>
        public string ObjectName { get; set; } = string.Empty;

        /// <summary>
        /// Выбранный маршрут
        /// </summary>
        public string Route { get; set; } = string.Empty;

        /// <summary>
        /// Выбранный регион
        /// </summary>
        public string Region { get; set; } = string.Empty;
    }

    /// <summary>
    /// Конфигурация с предопределенными списками маршрутов и регионов
    /// </summary>
    public sealed class ContractorAttributesConfig
    {
        public List<string> Routes { get; set; } = new List<string>();
        public List<string> Regions { get; set; } = new List<string>();
    }

    /// <summary>
    /// Конфигурация маршрутов и районов
    /// </summary>
    public sealed class RouteConfig
    {
        /// <summary>
        /// Список маршрутов с их районами
        /// </summary>
        public List<RouteInfo> Routes { get; set; } = new List<RouteInfo>();
    }

    /// <summary>
    /// Информация о маршруте
    /// </summary>
    public sealed class RouteInfo
    {
        /// <summary>
        /// Название маршрута (например, "М:0", "М:1")
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Список районов для этого маршрута
        /// </summary>
        public List<string> Districts { get; set; } = new List<string>();
    }
}

