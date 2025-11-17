using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExSort.Models;

namespace ExSort.Services
{
    public sealed class AuthService
    {
        private readonly string _usersFilePath;

        public AuthService(string? usersFilePath = null)
        {
            _usersFilePath = usersFilePath ?? ConfigService.GetUsersJsonPath();
        }

        /// <summary>
        /// Проверяет учетные данные (логин и пароль)
        /// </summary>
        public bool ValidateCredentials(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            IReadOnlyList<UserRecord> users = LoadUsers();
            UserRecord? matchedUser = users.FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
            if (matchedUser is null)
            {
                return false;
            }

            return string.Equals(matchedUser.Password, password, StringComparison.Ordinal);
        }

        /// <summary>
        /// Проверяет QR-код и возвращает пользователя, если найден
        /// </summary>
        public QrUser? ValidateQrCode(string qrCode)
        {
            if (string.IsNullOrWhiteSpace(qrCode))
            {
                return null;
            }

            try
            {
                // Загружаем всех пользователей QR
                var qrUsers = QrUserService.LoadAll();
                
                // Ищем пользователя по штрих-коду (QR-коду)
                var qrUser = qrUsers.FirstOrDefault(u => 
                    string.Equals(u.Barcode, qrCode, StringComparison.OrdinalIgnoreCase));
                
                return qrUser;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AuthService] Error validating QR code: {ex.Message}");
                return null;
            }
        }

        private IReadOnlyList<UserRecord> LoadUsers()
        {
            if (!File.Exists(_usersFilePath))
            {
                return Array.Empty<UserRecord>();
            }

            try
            {
                string json = File.ReadAllText(_usersFilePath);
                List<UserRecord>? users = JsonSerializer.Deserialize<List<UserRecord>>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return users ?? new List<UserRecord>();
            }
            catch
            {
                return Array.Empty<UserRecord>();
            }
        }
    }

    public sealed class UserRecord
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}


