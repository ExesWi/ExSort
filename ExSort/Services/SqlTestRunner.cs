using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace ExSort.Services
{
    public sealed class ContractorRecord
    {
        public long ID_CONTRACTOR { get; set; }
        public string NAME { get; set; } = string.Empty;
        public string FULL_NAME { get; set; } = string.Empty;
        public string ADDRESS { get; set; } = string.Empty;
        public string PHONE { get; set; } = string.Empty;
        public string CODE { get; set; } = string.Empty;
    }

    public static class SqlTestRunner
    {
        private static string ConnectionString => ConfigService.BuildSqlConnectionString();

        private const string Query = @"SELECT TOP (2000)
    [ID_CONTRACTOR],
    [NAME],
    [FULL_NAME],
    [ADDRESS],
    [PHONE],
    [CODE]
FROM [Afarma2].[dbo].[CONTRACTOR];";

        public static async Task<List<ContractorRecord>> RunAsync()
        {
            var results = new List<ContractorRecord>();

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync().ConfigureAwait(false);

            await using var command = new SqlCommand(Query, connection)
            {
                CommandTimeout = 30
            };

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                var rec = new ContractorRecord
                {
                    ID_CONTRACTOR = reader.IsDBNull(reader.GetOrdinal("ID_CONTRACTOR")) ? 0L : Convert.ToInt64(reader["ID_CONTRACTOR"]),
                    NAME = reader.IsDBNull(reader.GetOrdinal("NAME")) ? string.Empty : reader["NAME"].ToString()!,
                    FULL_NAME = reader.IsDBNull(reader.GetOrdinal("FULL_NAME")) ? string.Empty : reader["FULL_NAME"].ToString()!,
                    ADDRESS = reader.IsDBNull(reader.GetOrdinal("ADDRESS")) ? string.Empty : reader["ADDRESS"].ToString()!,
                    PHONE = reader.IsDBNull(reader.GetOrdinal("PHONE")) ? string.Empty : reader["PHONE"].ToString()!,
                    CODE = reader.IsDBNull(reader.GetOrdinal("CODE")) ? string.Empty : reader["CODE"].ToString()!
                };
                results.Add(rec);
            }

            // Simple console-style log for quick verification
            int count = 0;
            foreach (var r in results)
            {
                if (count++ >= 10) break; // preview first 10
                System.Diagnostics.Debug.WriteLine($"{r.ID_CONTRACTOR} | {r.NAME} | {r.CODE} | {r.ADDRESS}");
            }

            return results;
        }

        /// <summary>
        /// Ищет конкретного контрагента по коду. Всегда выполняет свежий запрос к базе данных.
        /// </summary>
        public static async Task<ContractorRecord?> FindByCodeAsync(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            const string findQuery = @"SELECT TOP (1)
    [ID_CONTRACTOR],
    [NAME],
    [FULL_NAME],
    [ADDRESS],
    [PHONE],
    [CODE]
FROM [Afarma2].[dbo].[CONTRACTOR]
WHERE LTRIM(RTRIM([CODE])) = @Code;";

            // Создаем новое подключение для каждого запроса, чтобы гарантировать свежие данные
            // Кеш DBF файлов не влияет на данные контрагентов - они всегда загружаются из SQL базы
            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync().ConfigureAwait(false);

            await using var command = new SqlCommand(findQuery, connection)
            {
                CommandTimeout = 30
            };
            // Используем параметризованный запрос для предотвращения кеширования на уровне SQL Server
            command.Parameters.AddWithValue("@Code", code.Trim());

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            if (await reader.ReadAsync().ConfigureAwait(false))
            {
                return new ContractorRecord
                {
                    ID_CONTRACTOR = reader.IsDBNull(reader.GetOrdinal("ID_CONTRACTOR")) ? 0L : Convert.ToInt64(reader["ID_CONTRACTOR"]),
                    NAME = reader.IsDBNull(reader.GetOrdinal("NAME")) ? string.Empty : reader["NAME"].ToString()!,
                    FULL_NAME = reader.IsDBNull(reader.GetOrdinal("FULL_NAME")) ? string.Empty : reader["FULL_NAME"].ToString()!,
                    ADDRESS = reader.IsDBNull(reader.GetOrdinal("ADDRESS")) ? string.Empty : reader["ADDRESS"].ToString()!,
                    PHONE = reader.IsDBNull(reader.GetOrdinal("PHONE")) ? string.Empty : reader["PHONE"].ToString()!,
                    CODE = reader.IsDBNull(reader.GetOrdinal("CODE")) ? string.Empty : reader["CODE"].ToString()!
                };
            }

            return null;
        }
    }
}


