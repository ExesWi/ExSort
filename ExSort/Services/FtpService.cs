using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ExSort.Models;

namespace ExSort.Services
{
    /// <summary>
    /// Сервис для работы с FTP сервером для отправки и загрузки данных накладных
    /// Настройки FTP берутся из config.json (секция Ftp)
    /// </summary>
    public static class FtpService
    {
        /// <summary>
        /// Получает настройки FTP из конфигурации
        /// </summary>
        private static AppConfig.FtpSection GetFtpSettings()
        {
            return ConfigService.Current.Ftp;
        }

        /// <summary>
        /// Собирает относительный путь на FTP, учитывая базовый путь из конфигурации
        /// </summary>
        private static string CombineRemotePath(AppConfig.FtpSection ftpSettings, params string[] segments)
        {
            var parts = new List<string>();

            if (!string.IsNullOrWhiteSpace(ftpSettings.RemotePath))
            {
                parts.Add(ftpSettings.RemotePath);
            }

            if (segments != null)
            {
                foreach (var segment in segments)
                {
                    if (!string.IsNullOrWhiteSpace(segment))
                    {
                        parts.Add(segment);
                    }
                }
            }

            return string.Join("/", parts.Select(p => p.Replace("\\", "/").Trim('/'))
                                          .Where(p => !string.IsNullOrWhiteSpace(p)));
        }

        /// <summary>
        /// Формирует полный FTP URL для указанного относительного пути
        /// </summary>
        private static string BuildFtpUrl(AppConfig.FtpSection ftpSettings, string? relativePath = null)
        {
            string normalized = relativePath?.Replace("\\", "/").Trim('/') ?? string.Empty;

            if (string.IsNullOrWhiteSpace(normalized))
            {
                return $"ftp://{ftpSettings.Host}/";
            }

            var encodedSegments = normalized.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                                             .Select(segment => Uri.EscapeDataString(segment));
            return $"ftp://{ftpSettings.Host}/{string.Join("/", encodedSegments)}";
        }

        private static bool TryReadIntProperty(JsonElement element, string targetName, out int value)
        {
            value = 0;

            if (element.TryGetProperty(targetName, out var property))
            {
                return TryParseIntElement(property, out value);
            }

            foreach (var jsonProperty in element.EnumerateObject())
            {
                string normalizedName = jsonProperty.Name.Replace(" ", string.Empty)
                                                         .TrimEnd(':')
                                                         .Trim();
                if (normalizedName.Equals(targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return TryParseIntElement(jsonProperty.Value, out value);
                }
            }

            return false;
        }

        private static bool TryParseIntElement(JsonElement property, out int value)
        {
            value = 0;
            switch (property.ValueKind)
            {
                case JsonValueKind.Number:
                    if (property.TryGetInt32(out int number))
                    {
                        value = number;
                        return true;
                    }
                    break;
                case JsonValueKind.String:
                    var str = property.GetString();
                    if (!string.IsNullOrWhiteSpace(str))
                    {
                        str = str.Trim();
                        if (int.TryParse(str, out int parsed))
                        {
                            value = parsed;
                            return true;
                        }
                    }
                    break;
            }

            return false;
        }

        /// <summary>
        /// Отправляет накладные на FTP сервер в папку fagot2
        /// </summary>
        public static async Task<bool> UploadInvoicesAsync(List<SortStatusRecord> invoices)
        {
            if (invoices == null || invoices.Count == 0)
            {
                return true; // Нет данных для отправки, считаем успешным
            }

            try
            {
                var ftpSettings = GetFtpSettings();
                
                // Сериализуем данные в JSON
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string json = JsonSerializer.Serialize(invoices, options);
                
                // Имя файла с временной меткой
                string fileName = $"invoices_{DateTime.Now:yyyyMMdd_HHmmss}.json";
                
                // Всегда сохраняем в папку fagot2
                string targetFolder = CombineRemotePath(ftpSettings, "fagot2");
                string remoteFilePath = string.IsNullOrWhiteSpace(targetFolder)
                    ? fileName
                    : $"{targetFolder}/{fileName}";
                
                // Пытаемся создать директорию fagot2, если её нет
                await EnsureFtpDirectoryExistsAsync(ftpSettings, targetFolder);

                // Пробуем загрузить файл
                bool uploaded = false;
                Exception? lastException = null;
                
                try
                {
                    uploaded = await TryUploadFileAsync(ftpSettings, remoteFilePath, json);
                }
                catch (Exception ex)
                {
                    lastException = ex;
                    System.Diagnostics.Debug.WriteLine($"[FtpService] Failed to upload to {remoteFilePath}: {ex.Message}");
                    
                    // Если не удалось загрузить в папку fagot2, пробуем загрузить в домашнюю директорию
                    System.Diagnostics.Debug.WriteLine($"[FtpService] Trying to upload to home directory as fallback");
                    try
                    {
                        uploaded = await TryUploadFileAsync(ftpSettings, fileName, json);
                        if (uploaded)
                        {
                            System.Diagnostics.Debug.WriteLine($"[FtpService] Successfully uploaded to home directory instead of {targetFolder}");
                        }
                    }
                    catch (Exception fallbackEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[FtpService] Fallback upload also failed: {fallbackEx.Message}");
                        lastException = fallbackEx;
                    }
                }
                
                if (!uploaded && lastException != null)
                {
                    throw new Exception($"Не удалось загрузить файл на FTP в папку '{targetFolder}'. Возможно, нет прав на создание директории или загрузку файлов. Ошибка: {lastException.Message}", lastException);
                }
                
                return uploaded;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FtpService] Error uploading invoices: {ex.Message}");
                throw;
            }
        }
        
        /// <summary>
        /// Загружает накладные со статусом "Отгружен" с FTP сервера из указанной папки
        /// </summary>
        /// <param name="folderName">Имя папки на FTP (например, "fagot1" или "fagot2")</param>
        public static async Task<List<SortStatusRecord>> DownloadShippedInvoicesAsync(string folderName = "fagot2")
        {
            try
            {
                var ftpSettings = GetFtpSettings();
                var allInvoices = new List<SortStatusRecord>();

                string folderPath = CombineRemotePath(ftpSettings, folderName);

                // Получаем список файлов из указанной папки на FTP
                List<string> fileNames = await ListFtpFilesAsync(ftpSettings, folderPath, throwOnError: true);

                if (fileNames == null || fileNames.Count == 0)
                {
                    return allInvoices;
                }

                // Загружаем каждый JSON файл
                foreach (string fileName in fileNames)
                {
                    if (!fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        // Используем путь к файлу в указанной папке
                        string remoteFilePath = string.IsNullOrWhiteSpace(folderPath)
                            ? fileName
                            : $"{folderPath}/{fileName}";
                        
                        // Создаем FTP запрос для скачивания
                        string url = BuildFtpUrl(ftpSettings, remoteFilePath);
                        FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
                        request.Method = WebRequestMethods.Ftp.DownloadFile;
                        request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
                        request.UseBinary = true;
                        request.UsePassive = true;

                        // Скачиваем файл
                        using (FtpWebResponse response = (FtpWebResponse)await request.GetResponseAsync())
                        using (Stream responseStream = response.GetResponseStream())
                        using (MemoryStream memoryStream = new MemoryStream())
                        {
                            await responseStream.CopyToAsync(memoryStream);
                            byte[] fileData = memoryStream.ToArray();
                            string json = Encoding.UTF8.GetString(fileData);

                            // Десериализуем JSON
                            var jsonOptions = new JsonSerializerOptions
                            {
                                PropertyNameCaseInsensitive = true
                            };

                            var invoices = JsonSerializer.Deserialize<List<SortStatusRecord>>(json, jsonOptions);

                            if (invoices != null)
                            {
                                try
                                {
                                    using var doc = JsonDocument.Parse(json);
                                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                                    {
                                        int index = 0;
                                        foreach (var element in doc.RootElement.EnumerateArray())
                                        {
                                            if (index >= invoices.Count)
                                            {
                                                break;
                                            }

                                            if (TryReadIntProperty(element, "TotalLabels", out int totalLabels))
                                            {
                                                invoices[index].TotalLabels = totalLabels;
                                            }
                                            if (TryReadIntProperty(element, "ColdLabels", out int coldLabels))
                                            {
                                                invoices[index].ColdLabels = coldLabels;
                                            }

                                            invoices[index].RemoteFilePath = remoteFilePath;

                                            index++;
                                        }
                                    }
                                }
                                catch (Exception parseEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"[FtpService] JsonDocument parse warning for {fileName}: {parseEx.Message}");
                                    foreach (var invoice in invoices)
                                    {
                                        invoice.RemoteFilePath = remoteFilePath;
                                    }
                                }

                                foreach (var invoice in invoices)
                                {
                                    if (invoice.Status != 2)
                                    {
                                        invoice.Status = 2;
                                    }

                                    if (string.IsNullOrWhiteSpace(invoice.RemoteFilePath))
                                    {
                                        invoice.RemoteFilePath = remoteFilePath;
                                    }
                                }

                                allInvoices.AddRange(invoices);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[FtpService] Error downloading file {fileName} from {folderName}: {ex.Message}");
                        // Продолжаем загрузку других файлов
                        continue;
                    }
                }

                return allInvoices;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FtpService] Error downloading invoices from {folderName}: {ex.Message}");
                throw;
            }
        }

        public static async Task RemoveInvoiceFromFtpAsync(SortStatusRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            var remoteFilePath = record.RemoteFilePath;
            if (string.IsNullOrWhiteSpace(remoteFilePath))
            {
                throw new InvalidOperationException("Неизвестен путь к файлу на FTP для выбранной накладной.");
            }

            var ftpSettings = GetFtpSettings();
            string json = await DownloadFileContentAsync(ftpSettings, remoteFilePath);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            var invoices = JsonSerializer.Deserialize<List<SortStatusRecord>>(json, options) ?? new List<SortStatusRecord>();

            int removed = invoices.RemoveAll(inv =>
                string.Equals(inv.ClientCode, record.ClientCode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(inv.SourcePath, record.SourcePath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(inv.SourceFile, record.SourceFile, StringComparison.OrdinalIgnoreCase));

            if (removed == 0)
            {
                throw new InvalidOperationException("В файле на FTP не найдена соответствующая накладная.");
            }

            if (invoices.Count == 0)
            {
                await DeleteFtpFileAsync(ftpSettings, remoteFilePath);
            }
            else
            {
                string updatedJson = JsonSerializer.Serialize(invoices, options);
                await UploadContentAsync(ftpSettings, remoteFilePath, updatedJson);
            }
        }

        private static async Task<string> DownloadFileContentAsync(AppConfig.FtpSection ftpSettings, string remoteFilePath)
        {
            string url = BuildFtpUrl(ftpSettings, remoteFilePath);
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.DownloadFile;
            request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
            request.UseBinary = true;
            request.UsePassive = true;

            using var response = (FtpWebResponse)await request.GetResponseAsync();
            using var responseStream = response.GetResponseStream();
            using var reader = new StreamReader(responseStream ?? Stream.Null, Encoding.UTF8);
            return await reader.ReadToEndAsync();
        }

        private static async Task UploadContentAsync(AppConfig.FtpSection ftpSettings, string remoteFilePath, string content)
        {
            string url = BuildFtpUrl(ftpSettings, remoteFilePath);
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.UploadFile;
            request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
            request.UseBinary = true;
            request.UsePassive = true;

            byte[] data = Encoding.UTF8.GetBytes(content);
            request.ContentLength = data.Length;

            using (var stream = await request.GetRequestStreamAsync())
            {
                await stream.WriteAsync(data, 0, data.Length);
            }

            using var response = (FtpWebResponse)await request.GetResponseAsync();
            System.Diagnostics.Debug.WriteLine($"[FtpService] Upload status for {remoteFilePath}: {response.StatusDescription}");
        }

        private static async Task DeleteFtpFileAsync(AppConfig.FtpSection ftpSettings, string remoteFilePath)
        {
            string url = BuildFtpUrl(ftpSettings, remoteFilePath);
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.DeleteFile;
            request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
            request.UseBinary = true;
            request.UsePassive = true;

            using var response = (FtpWebResponse)await request.GetResponseAsync();
            System.Diagnostics.Debug.WriteLine($"[FtpService] Delete status for {remoteFilePath}: {response.StatusDescription}");
        }

        /// <summary>
        /// Пытается загрузить файл на FTP сервер
        /// </summary>
        private static async Task<bool> TryUploadFileAsync(AppConfig.FtpSection ftpSettings, string remoteFilePath, string fileContent)
        {
            // Создаем FTP запрос
            string url = BuildFtpUrl(ftpSettings, remoteFilePath);
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.UploadFile;
            request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
            request.UseBinary = true;
            request.UsePassive = true;

            // Конвертируем JSON в байты
            byte[] fileContents = Encoding.UTF8.GetBytes(fileContent);
            request.ContentLength = fileContents.Length;

            // Записываем данные
            using (Stream requestStream = await request.GetRequestStreamAsync())
            {
                await requestStream.WriteAsync(fileContents, 0, fileContents.Length);
            }

            // Получаем ответ
            using (FtpWebResponse response = (FtpWebResponse)await request.GetResponseAsync())
            {
                System.Diagnostics.Debug.WriteLine($"[FtpService] Upload status for {remoteFilePath}: {response.StatusDescription}");
                return response.StatusCode == FtpStatusCode.FileActionOK || 
                       response.StatusCode == FtpStatusCode.ClosingData;
            }
        }

        /// <summary>
        /// Загружает список файлов в указанной директории FTP
        /// </summary>
        private static async Task<List<string>> ListFtpFilesAsync(AppConfig.FtpSection ftpSettings, string? folderPath, bool throwOnError)
        {
            string url = BuildFtpUrl(ftpSettings, folderPath);
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.ListDirectory;
            request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
            request.UseBinary = true;
            request.UsePassive = true;

            try
            {
                using FtpWebResponse response = (FtpWebResponse)await request.GetResponseAsync();
                using Stream responseStream = response.GetResponseStream();
                using StreamReader reader = new StreamReader(responseStream ?? Stream.Null);

                var result = new List<string>();
                while (!reader.EndOfStream)
                {
                    string? line = await reader.ReadLineAsync();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        result.Add(line.Trim());
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FtpService] Error listing directory {folderPath}: {ex.Message}");
                if (throwOnError)
                {
                    throw;
                }

                return new List<string>();
            }
        }

        /// <summary>
        /// Проверяет существование директории на FTP и создаёт её при необходимости
        /// </summary>
        private static async Task EnsureFtpDirectoryExistsAsync(AppConfig.FtpSection ftpSettings, string? folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return;
            }

            var segments = folderPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
            {
                return;
            }

            string currentPath = string.Empty;
            foreach (var segment in segments)
            {
                currentPath = string.IsNullOrEmpty(currentPath) ? segment : $"{currentPath}/{segment}";
                string url = BuildFtpUrl(ftpSettings, currentPath);

                try
                {
                    FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
                    request.Method = WebRequestMethods.Ftp.MakeDirectory;
                    request.Credentials = new NetworkCredential(ftpSettings.Username, ftpSettings.Password);
                    request.UseBinary = true;
                    request.UsePassive = true;

                    using var response = (FtpWebResponse)await request.GetResponseAsync();
                    System.Diagnostics.Debug.WriteLine($"[FtpService] Created directory {currentPath}: {response.StatusDescription}");
                }
                catch (WebException ex)
                {
                    if (ex.Response is FtpWebResponse ftpResponse && ftpResponse.StatusCode == FtpStatusCode.ActionNotTakenFileUnavailable)
                    {
                        // Директория уже существует - это нормально
                        continue;
                    }

                    System.Diagnostics.Debug.WriteLine($"[FtpService] Error creating directory {currentPath}: {ex.Message}");
                }
            }
        }
    }
}


