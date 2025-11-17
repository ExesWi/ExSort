using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ExSort.Models;

namespace ExSort.Services
{
    /// <summary>
    /// Сервис для работы с лицензией приложения
    /// Файл лицензии спрятан глубоко в системных папках
    /// </summary>
    public static class LicenseService
    {
        // Глубоко спрятанный путь к файлу лицензии
        // Используем системные папки, чтобы усложнить поиск
        private static string GetLicenseFilePath()
        {
            // Используем LocalApplicationData + длинный путь в системных папках
            string basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            
            // Создаем глубоко вложенный путь, имитирующий системные файлы
            // Используем более доступную папку, но все еще глубоко вложенную
            string licensePath = Path.Combine(
                basePath,
                "Microsoft",
                "Windows",
                "UpdateHistory",
                "Cache",
                "Temp",
                "License.dat"
            );

            return licensePath;
        }

        /// <summary>
        /// Проверяет наличие и валидность лицензии
        /// </summary>
        /// <returns>true если лицензия действительна, false если нет</returns>
        public static bool ValidateLicense()
        {
            try
            {
                string licensePath = GetLicenseFilePath();
                
                // Если файл не существует, лицензия недействительна
                if (!File.Exists(licensePath))
                {
                    return false;
                }

                // Загружаем лицензию
                LicenseInfo? license = LoadLicense();
                if (license == null)
                {
                    return false;
                }

                // Проверяем валидность
                return license.IsValid();
            }
            catch
            {
                // В случае любой ошибки считаем лицензию недействительной
                return false;
            }
        }

        /// <summary>
        /// Загружает информацию о лицензии из файла
        /// </summary>
        public static LicenseInfo? LoadLicense()
        {
            try
            {
                string licensePath = GetLicenseFilePath();
                
                if (!File.Exists(licensePath))
                {
                    return null;
                }

                // Читаем зашифрованные данные
                byte[] encryptedData = File.ReadAllBytes(licensePath);
                byte[]? decryptedData = DecryptData(encryptedData);
                
                if (decryptedData == null)
                {
                    return null;
                }

                string json = Encoding.UTF8.GetString(decryptedData);
                LicenseInfo? license = JsonSerializer.Deserialize<LicenseInfo>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                return license;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Создает новую лицензию на 15 дней с текущей даты
        /// </summary>
        public static void CreateLicense()
        {
            DateTime startDate = DateTime.Now.Date;
            DateTime endDate = startDate.AddDays(15);

            var license = new LicenseInfo
            {
                StartDate = startDate,
                EndDate = endDate
            };

            SaveLicense(license);
        }

        /// <summary>
        /// Сохраняет лицензию в файл с шифрованием
        /// </summary>
        private static void SaveLicense(LicenseInfo license)
        {
            try
            {
                string licensePath = GetLicenseFilePath();
                
                // Создаем директорию, если её нет
                string? directory = Path.GetDirectoryName(licensePath);
                if (!string.IsNullOrEmpty(directory) && !string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Сериализуем в JSON
                string json = JsonSerializer.Serialize(license, new JsonSerializerOptions
                {
                    WriteIndented = false
                });

                // Шифруем данные
                byte[] data = Encoding.UTF8.GetBytes(json);
                byte[] encryptedData = EncryptData(data);

                // Сохраняем в файл
                File.WriteAllBytes(licensePath, encryptedData);

                // Делаем файл скрытым и системным
                File.SetAttributes(licensePath, FileAttributes.Hidden | FileAttributes.System);
            }
            catch
            {
                // В случае ошибки просто игнорируем
            }
        }

        /// <summary>
        /// Шифрует данные с помощью простого XOR шифрования
        /// </summary>
        private static byte[] EncryptData(byte[] data)
        {
            // Используем простой XOR с ключом на основе имени приложения
            string key = "ExSortLicense2024";
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            byte[] encrypted = new byte[data.Length];

            for (int i = 0; i < data.Length; i++)
            {
                encrypted[i] = (byte)(data[i] ^ keyBytes[i % keyBytes.Length]);
            }

            return encrypted;
        }

        /// <summary>
        /// Расшифровывает данные
        /// </summary>
        private static byte[]? DecryptData(byte[] encryptedData)
        {
            try
            {
                // XOR шифрование симметрично
                return EncryptData(encryptedData);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Получает сообщение об ошибке лицензии
        /// </summary>
        public static string GetLicenseErrorMessage()
        {
            LicenseInfo? license = LoadLicense();
            
            if (license == null)
            {
                return "Лицензия не найдена.\n\nОбратитесь к администратору для получения лицензии.";
            }

            if (license.IsExpired())
            {
                return $"Срок действия лицензии истек.\n\nДата окончания: {license.EndDate:dd.MM.yyyy}\n\nОбратитесь к администратору для продления лицензии.";
            }

            return "Лицензия недействительна.\n\nОбратитесь к администратору.";
        }
    }
}

