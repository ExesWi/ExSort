using System;
using System.IO;
using System.Text.Json;

namespace ExSort.Services
{
    public sealed class AppConfig
    {
        public SqlSection SqlServer { get; set; } = new SqlSection();
        public UsersSection Users { get; set; } = new UsersSection();
        public SortStatusSection SortStatus { get; set; } = new SortStatusSection();
        public ContractorAttributesSection ContractorAttributes { get; set; } = new ContractorAttributesSection();
        public FtpSection Ftp { get; set; } = new FtpSection();
        public NetworkSyncSection NetworkSync { get; set; } = new NetworkSyncSection();

        public sealed class SqlSection
        {
            public string Server { get; set; } = string.Empty;
            public string Database { get; set; } = string.Empty;
            public string User { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
            public bool Encrypt { get; set; }
            public bool TrustServerCertificate { get; set; } = true;
        }

        public sealed class UsersSection
        {
            public string JsonPath { get; set; } = string.Empty;
        }

        public sealed class SortStatusSection
        {
            public string ConfigPath { get; set; } = string.Empty;
            public string ArchivePath { get; set; } = string.Empty;
        }

        public sealed class ContractorAttributesSection
        {
            public string ConfigPath { get; set; } = string.Empty;
        }

        public sealed class FtpSection
        {
            public string Host { get; set; } = "192.168.79.32";
            public string Username { get; set; } = "ex";
            public string Password { get; set; } = "extech";
            public string RemotePath { get; set; } = "/invoices";
        }

        public sealed class NetworkSyncSection
        {
            /// <summary>
            /// Сетевой путь для синхронизации конфигурационных файлов (например, \\WIN-HBJHJHQ75FB\sort)
            /// </summary>
            public string NetworkPath { get; set; } = "WIN-HBJHJHQ75FB/sort";
            
            /// <summary>
            /// Включена ли автоматическая синхронизация
            /// </summary>
            public bool Enabled { get; set; } = true;
        }
    }

    public static class ConfigService
    {
        private static readonly Lazy<AppConfig> _config = new Lazy<AppConfig>(LoadConfig);

        public static AppConfig Current => _config.Value;

        public static string BuildSqlConnectionString()
        {
            var s = Current.SqlServer;
            return $"Server={s.Server};Database={s.Database};User Id={s.User};Password={s.Password};Encrypt={(s.Encrypt ? "True" : "False")};TrustServerCertificate={(s.TrustServerCertificate ? "True" : "False")};";
        }

        /// <summary>
        /// Получает путь к файлу users.json.
        /// Если путь пустой или относительный, используется путь относительно папки приложения.
        /// </summary>
        public static string GetUsersJsonPath()
        {
            string path = Current.Users.JsonPath;
            
            if (string.IsNullOrWhiteSpace(path))
            {
                return Path.Combine(AppContext.BaseDirectory, "users.json");
            }
            
            if (Path.IsPathRooted(path))
            {
                return path;
            }
            
            return Path.Combine(AppContext.BaseDirectory, path);
        }

        /// <summary>
        /// Получает путь к файлу sortstatus.config.
        /// Если путь пустой или относительный, используется путь относительно папки приложения.
        /// </summary>
        public static string GetSortStatusConfigPath()
        {
            string path = Current.SortStatus.ConfigPath;
            
            // Если путь пустой, используем путь по умолчанию
            if (string.IsNullOrWhiteSpace(path))
            {
                return Path.Combine(AppContext.BaseDirectory, "sortstatus.config");
            }
            
            // Если путь абсолютный, возвращаем как есть
            if (Path.IsPathRooted(path))
            {
                return path;
            }
            
            return Path.Combine(AppContext.BaseDirectory, path);
        }

        /// <summary>
        /// Получает путь к архивному файлу статусов.
        /// </summary>
        public static string? GetSortStatusArchivePath()
        {
            string path = Current.SortStatus.ArchivePath;

            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            if (Path.IsPathRooted(path))
            {
                return path;
            }

            return Path.Combine(AppContext.BaseDirectory, path);
        }

        /// <summary>
        /// Получает путь к файлу contractorattributes.config.
        /// </summary>
        public static string GetContractorAttributesConfigPath()
        {
            string path = Current.ContractorAttributes.ConfigPath;
            
            if (string.IsNullOrWhiteSpace(path))
            {
                return Path.Combine(AppContext.BaseDirectory, "contractorattributes.config");
            }
            
            if (Path.IsPathRooted(path))
            {
                return path;
            }
            
            return Path.Combine(AppContext.BaseDirectory, path);
        }

        private static AppConfig LoadConfig()
        {
            // Look for config.json in application directory
            string baseDir = AppContext.BaseDirectory;
            string configPath = Path.Combine(baseDir, "config.json");

            if (!File.Exists(configPath))
            {
                // Try parent directory (useful during development)
                string alt = Path.Combine(Directory.GetParent(baseDir)?.FullName ?? baseDir, "config.json");
                if (File.Exists(alt))
                {
                    configPath = alt;
                }
            }

            if (!File.Exists(configPath))
            {
                // Fallback to defaults to avoid crashes
                return new AppConfig();
            }

            string json = File.ReadAllText(configPath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            return cfg ?? new AppConfig();
        }
    }
}