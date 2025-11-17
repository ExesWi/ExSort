using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using ExSort.Models;

namespace ExSort.Services
{
    public static class DriverInvoiceConfigService
    {
        private sealed class AppConfig
        {
            public DriverInvoiceSection? DriverInvoice { get; set; }
        }

        private sealed class DriverInvoiceSection
        {
            public string? ConfigPath { get; set; }
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static string GetConfigPath()
        {
            try
            {
                var baseDir = AppContext.BaseDirectory;
                var appConfigPath = Path.Combine(baseDir, "config.json");
                if (!File.Exists(appConfigPath))
                {
                    return Path.Combine(baseDir, "driverinvoice.config");
                }

                var json = File.ReadAllText(appConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                var path = cfg?.DriverInvoice?.ConfigPath;
                if (string.IsNullOrWhiteSpace(path))
                {
                    return Path.Combine(baseDir, "driverinvoice.config");
                }

                if (!Path.IsPathRooted(path))
                {
                    path = Path.Combine(baseDir, path);
                }
                return path!;
            }
            catch
            {
                return Path.Combine(AppContext.BaseDirectory, "driverinvoice.config");
            }
        }

        public static DriverInvoiceConfig Load()
        {
            var path = GetConfigPath();
            if (!File.Exists(path))
            {
                var defaults = CreateDefaults();
                Save(defaults);
                return defaults;
            }

            try
            {
                var json = File.ReadAllText(path);
                var cfg = JsonSerializer.Deserialize<DriverInvoiceConfig>(json, JsonOptions) ?? CreateDefaults();
                // Перезаписываем файл, чтобы нормализовать формат (кириллица без \uXXXX)
                try { Save(cfg); } catch { /* ignore */ }
                return cfg;
            }
            catch
            {
                return CreateDefaults();
            }
        }

        public static void Save(DriverInvoiceConfig config)
        {
            var path = GetConfigPath();
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(path, json);
        }

        private static DriverInvoiceConfig CreateDefaults()
        {
            var cfg = new DriverInvoiceConfig
            {
                CompanyName = "ООО « АФАРМА 2 »",
                LabelsHint = "Тут будут кол мест(листов-наклеек)",
                HeaderVehicleNumber = "№ТС",
                HeaderReturnMoney = "Возврат денег\nсумма",
                HeaderReturnGoods = "Возврат товара\nКол-во мест",
                HeaderPaid = "Оплачено",
                HeaderDriverSign = "Подпись водителя",
                HeaderClientSign = "Подпись клиента",
                Drivers = new List<DriverItem>
                {
                    new DriverItem { Name = "Мухтаров Ш.", VehicleNumber = "М139КУ95" },
                    new DriverItem { Name = "Бахаев А-Р.", VehicleNumber = "М135КУ95" },
                    new DriverItem { Name = "Шахгириев И.", VehicleNumber = "М705СН95" },
                    new DriverItem { Name = "Осмаев М.", VehicleNumber = "М706СН95" },
                    new DriverItem { Name = "Муцаев А.", VehicleNumber = "К059СР95" },
                    new DriverItem { Name = "Хизиров Ш.", VehicleNumber = "М049ВУ95" },
                    new DriverItem { Name = "Мусаитов А.", VehicleNumber = "М773СР95" },
                    new DriverItem { Name = "Бачаев У.", VehicleNumber = "Е915ВС95" },
                    new DriverItem { Name = "Оздамиров У.", VehicleNumber = "М332ВМ95" },
                    new DriverItem { Name = "Насаров А.", VehicleNumber = "М349НХ95" },
                    new DriverItem { Name = "Баргишев З.", VehicleNumber = "М223РС95" },
                    new DriverItem { Name = "Уздемиров А.", VehicleNumber = "К507СК95" },
                    new DriverItem { Name = "Гасанов М.", VehicleNumber = "К364МО95" },
                    new DriverItem { Name = "Сабиров М.", VehicleNumber = "М026ВР95" },
                    new DriverItem { Name = "Гациев Ш.", VehicleNumber = "" },
                    new DriverItem { Name = "Дагиев З.", VehicleNumber = "М972ОУ95" },
                    new DriverItem { Name = "Хатуев Р.", VehicleNumber = "М693КО95" },
                    new DriverItem { Name = "Хатуев Т.", VehicleNumber = "М189РС95" },
                    new DriverItem { Name = "Магомадов И.", VehicleNumber = "М189РС95" },
                    new DriverItem { Name = "Бакаев И.", VehicleNumber = "М702РК95" },
                    new DriverItem { Name = "Умаров М", VehicleNumber = "М634ТР95" },
                    new DriverItem { Name = "Хабаев Б.", VehicleNumber = "М910РО95" },
                    new DriverItem { Name = "Магаметмерзоев Р.", VehicleNumber = "М960ВУ95" },
                    new DriverItem { Name = "Гантамиров А.", VehicleNumber = "М960ВУ95" }
                }
            };
            return cfg;
        }
    }
}


