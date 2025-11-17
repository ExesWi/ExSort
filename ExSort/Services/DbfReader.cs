using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ExSort.Services
{
    /// <summary>
    /// Простой парсер для чтения DBF файлов
    /// </summary>
    public sealed class DbfReader : IDisposable
    {
        private readonly Stream _stream;
        private readonly BinaryReader _reader;
        private readonly DbfHeader _header;
        private readonly List<DbfField> _fields;
        private bool _disposed = false;

        public DbfReader(string filePath)
        {
            try
            {
                _stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                _reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: false);

                if (_stream.Length < 32) // Минимальный размер DBF файла
                {
                    throw new InvalidDataException($"Файл слишком мал для DBF формата ({_stream.Length} байт). Файл может быть пустым или поврежденным.");
                }

                byte signature = _reader.ReadByte();
                
                // Проверяем поддерживаемые форматы DBF
                // 0x03 = dBASE III, 0x83 = dBASE III with memo, 0x8B = dBASE IV with memo
                // 0x7D = Visual FoxPro with database container, 0x30 = Visual FoxPro, 0x31 = Visual FoxPro with AutoIncrement
                // Также могут быть другие значения, поэтому делаем более мягкую проверку

                bool isVisualFoxPro = (signature == 0x30 || signature == 0x31 || signature == 0x7D);

                // Пропускаем дату обновления (3 байта)
                if (_stream.Position + 3 > _stream.Length)
                {
                    throw new InvalidDataException("Недостаточно данных для чтения заголовка DBF (дата обновления).");
                }
                _reader.ReadBytes(3);

                // Количество записей (4 байта, little-endian)
                if (_stream.Position + 4 > _stream.Length)
                {
                    throw new InvalidDataException("Недостаточно данных для чтения заголовка DBF (количество записей).");
                }
                uint recordCount = _reader.ReadUInt32();

                if (_stream.Position + 2 > _stream.Length)
                {
                    throw new InvalidDataException("Недостаточно данных для чтения заголовка DBF (размер заголовка).");
                }
                ushort headerLength = _reader.ReadUInt16();
                
                if (headerLength < 32 || headerLength > _stream.Length)
                {
                    throw new InvalidDataException($"Некорректный размер заголовка DBF ({headerLength} байт). Файл может быть поврежден.");
                }

                if (_stream.Position + 2 > _stream.Length)
                {
                    throw new InvalidDataException("Недостаточно данных для чтения заголовка DBF (размер записи).");
                }
                ushort recordLength = _reader.ReadUInt16();

                _header = new DbfHeader
                {
                    Signature = signature,
                    RecordCount = recordCount,
                    HeaderLength = headerLength,
                    RecordLength = recordLength
                };

                // Пропускаем резервные байты и ищем начало полей
                long fieldsStartPos = _stream.Position;
                
                if (isVisualFoxPro)
                {
                    // Visual FoxPro имеет дополнительные байты в заголовке
                    // Пропускаем 2 байта резервных
                    if (_stream.Position + 2 <= _stream.Length)
                    {
                        _reader.ReadBytes(2);
                    }
                    // Для VFP 0x7D могут быть дополнительные байты перед полями
                    fieldsStartPos = _stream.Position;
                }
                else
                {
                    // Стандартный dBASE - пропускаем 2 байта резервных
                    if (_stream.Position + 2 <= _stream.Length)
                    {
                        _reader.ReadBytes(2);
                    }
                    fieldsStartPos = _stream.Position; 
                }

                // Читаем поля
                _fields = new List<DbfField>();
                int fieldsEnd = headerLength - 1;
                uint currentOffset = 1; // Первый байт записи - это флаг удаления
                
                // Для некоторых форматов DBF (особенно 0x03) после базового заголовка могут быть дополнительные байты
                // Ищем начало полей по характерным признакам - сканируем первые 512 байт после базового заголовка
                long searchStartPos = fieldsStartPos;
                
                // Ищем начало полей - сканируем первые 64 байта
                _stream.Position = searchStartPos;
                
                bool fieldsFound = false;
                for (int scanOffset = 0; scanOffset < 64 && searchStartPos + scanOffset < fieldsEnd; scanOffset++)
                {
                    _stream.Position = searchStartPos + scanOffset;
                    byte[] testBytes = _reader.ReadBytes(32);
                    
                    // Проверяем стандартный формат: имя начинается с буквы
                    if ((testBytes[0] >= 0x41 && testBytes[0] <= 0x5A) || (testBytes[0] >= 0x61 && testBytes[0] <= 0x7A))
                    {
                        char testType = (char)testBytes[11];
                        byte testLength = testBytes[16];
                        if ("CNFLDTBIYGM".Contains(testType) && testLength > 0 && testLength <= 255)
                        {
                            searchStartPos += scanOffset;
                            fieldsFound = true;
                            break;
                        }
                    }
                }
                
                if (!fieldsFound)
                {
                    // Если не нашли - используем исходную позицию (без предупреждений по неиспользуемым переменным)
                    _stream.Position = fieldsStartPos;
                    byte[] first32Bytes = _reader.ReadBytes(32);
                    // Проверка формата первых 32 байт, результат не сохраняем
                    if ((first32Bytes[0] >= 0x41 && first32Bytes[0] <= 0x5A) || (first32Bytes[0] >= 0x61 && first32Bytes[0] <= 0x7A))
                    {
                        char testType = (char)first32Bytes[11];
                        byte testLength = first32Bytes[16];
                        _ = ("CNFLDTBIYGM".Contains(testType) && testLength > 0 && testLength <= 255);
                    }
                }
                
                // СТАРАЯ ЛОГИКА ПОИСКА СО СМЕЩЕНИЕМ - ОТКЛЮЧЕНА
                /*
                // Пробуем найти начало полей, проверяя каждый возможный смещение
                // Поля выровнены по 32 байта, но могут начинаться не сразу
                // Также проверяем случай, когда перед каждым полем есть 2 нулевых байта (00 00)
                for (int offset = 0; offset < Math.Min(512, fieldsEnd - (int)searchStartPos); offset++)
                {
                    long testPos = searchStartPos + offset;
                    if (testPos + 32 > _stream.Length || testPos >= fieldsEnd)
                        break;
                        
                    _stream.Position = testPos;
                    byte[] testBytes = _reader.ReadBytes(32);
                    
                    // Вариант 1: Имя поля начинается сразу с буквы (стандартный случай)
                    if ((testBytes[0] >= 0x41 && testBytes[0] <= 0x5A) || (testBytes[0] >= 0x61 && testBytes[0] <= 0x7A))
                    {
                        // Проверяем тип поля (позиция 11) и длину (позиция 16)
                        char testType = (char)testBytes[11];
                        byte testLength = testBytes[16];
                        
                        // Тип должен быть валидным символом (C, N, D, L, F, и т.д.)
                        if ("CNFLDTBIYGM".Contains(testType) && testLength > 0 && testLength <= 255)
                        {
                            // Проверяем имя поля
                            bool validName = true;
                            int nameEnd = 0;
                            for (int i = 0; i < 11 && i < testBytes.Length; i++)
                            {
                                byte b = testBytes[i];
                                if (b == 0x00)
                                {
                                    nameEnd = i;
                                    break;
                                }
                                if (!((b >= 0x41 && b <= 0x5A) || (b >= 0x61 && b <= 0x7A) || (b >= 0x30 && b <= 0x39) || b == 0x5F))
                                {
                                    if (i == 0)
                                    {
                                        validName = false;
                                        break;
                                    }
                                    nameEnd = i;
                                    break;
                                }
                            }
                            
                            if (validName && nameEnd > 0)
                            {
                                // Нашли начало полей!
                                fieldsStartPos = testPos;
                                break;
                            }
                        }
                    }
                    
                    // Вариант 2: Поле начинается с 00 00, затем имя (как в ваших файлах)
                    // Проверяем паттерн: 00 00 [буква]...
                    if (testBytes[0] == 0x00 && testBytes[1] == 0x00)
                    {
                        // Ищем начало имени поля (должно быть с позиции 2)
                        int nameOffset = -1;
                        for (int i = 2; i < 11; i++)
                        {
                            byte b = testBytes[i];
                            if ((b >= 0x41 && b <= 0x5A) || (b >= 0x61 && b <= 0x7A))
                            {
                                nameOffset = i;
                                break;
                            }
                        }
                        
                        if (nameOffset >= 2 && nameOffset < 11)
                        {
                            // Читаем потенциальное имя для проверки
                            List<byte> testNameBytes = new List<byte>();
                            for (int i = nameOffset; i < 11; i++)
                            {
                                byte b = testBytes[i];
                                if (b == 0x00) break;
                                if ((b >= 0x20 && b < 0x7F) || (b >= 0xA0 && b <= 0xFF))
                                {
                                    testNameBytes.Add(b);
                                }
                                else if (testNameBytes.Count > 0)
                                {
                                    break;
                                }
                            }
                            
                            // Имя должно быть не короче 2 символов (минимум для валидного имени)
                            if (testNameBytes.Count >= 2)
                            {
                                // Имя найдено, теперь проверяем тип поля
                                // Тип должен быть на стандартной позиции 11 (в структуре DBF)
                                // Но так как имя смещено на 2 байта, тип может быть на 13
                                bool foundType = false;
                                char testType = '\0';
                                byte testLength = 0;
                                
                                // Пробуем найти тип на позициях 11-15 (с учетом возможного смещения)
                                for (int to = 11; to <= 15 && to < 32; to++)
                                {
                                    char t = (char)testBytes[to];
                                    if ("CNFLDTBIYGM".Contains(t))
                                    {
                                        testType = t;
                                        // Длина поля обычно на позиции 16, но может быть смещена
                                        // Проверяем диапазон 14-20
                                        for (int lo = 14; lo <= 20 && lo < 32; lo++)
                                        {
                                            byte len = testBytes[lo];
                                            if (len > 0 && len <= 255)
                                            {
                                                testLength = len;
                                                foundType = true;
                                                break;
                                            }
                                        }
                                        if (foundType) break;
                                    }
                                }
                                
                                if (foundType && testLength > 0)
                                {
                                    // Нашли начало полей со смещением!
                                    fieldsStartPos = testPos;
                                    break;
                                }
                            }
                        }
                    }
                }
                */
                
                // Всегда читаем с позиции searchStartPos (стандартный DBF формат)
                _stream.Position = searchStartPos;
                
                // Теперь читаем поля
                int attempts = 0;
                int maxAttempts = (fieldsEnd - (int)_stream.Position) / 32 + 10; // Максимальное количество попыток
                
                while (_stream.Position < fieldsEnd && _stream.Position + 32 <= _stream.Length && attempts < maxAttempts)
                {
                    attempts++;
                    long posBefore = _stream.Position;
                    byte[] fieldData = _reader.ReadBytes(32);
                    
                    // Проверяем маркер конца полей
                    if (fieldData[0] == 0x0D || fieldData[0] == 0x00)
                    {
                        // Это может быть маркер конца, но проверим, не пустой ли блок
                        bool isEmpty = true;
                        for (int i = 1; i < 32; i++)
                        {
                            if (fieldData[i] != 0x00 && fieldData[i] != 0x20)
                            {
                                isEmpty = false;
                                break;
                            }
                        }
                        if (isEmpty)
                        {
                            break; // Действительно конец полей
                        }
                    }

                    // Ищем начало имени поля в первых 11 байтах
                    // Имя может начинаться не с позиции 0, а со смещения (например, после 00 00)
                    int nameStartOffset = -1;
                    
                    // Упрощенная логика: ищем ПЕРВЫЙ печатный символ (не нуль и не пробел)
                    // который может быть началом имени поля
                    for (int i = 0; i < 11; i++)
                    {
                        byte b = fieldData[i];
                        
                        // Пропускаем нулевые байты и пробелы в начале
                        if (b == 0x00 || b == 0x20)
                        {
                            continue;
                        }
                        
                        // Нашли первый печатный символ - это начало имени
                        // В DBF имена полей обычно начинаются с буквы, но могут быть и цифры/подчеркивание
                        if (b >= 0x20 && b <= 0x7E)
                        {
                            // Проверяем, что это валидный символ для начала имени (буква, цифра, подчеркивание)
                            if ((b >= 0x41 && b <= 0x5A) || (b >= 0x61 && b <= 0x7A) || // A-Z, a-z
                                (b >= 0x30 && b <= 0x39) || // 0-9
                                b == 0x5F) // underscore
                            {
                                nameStartOffset = i;
                                break; // Нашли начало имени
                            }
                            // Если это другой печатный символ - может быть это начало (нестандартный формат)
                            else if (nameStartOffset == -1)
                            {
                                nameStartOffset = i;
                                break;
                            }
                        }
                    }
                    
                    // Если не нашли начало имени, пропускаем этот блок
                    if (nameStartOffset == -1)
                    {
                        continue;
                    }
                    
                    // Вычисляем смещение типа и длины поля
                    // Тип поля должен быть на позиции nameStartOffset + 11 - nameStartOffset = 11 от начала блока
                    // Но если имя смещено, тип может быть смещен тоже
                    // В стандартном DBF: имя 0-10, тип 11, резерв 12-15, длина 16, decimals 17
                    // Если имя смещено на N байт, то тип может быть на 11+N
                    int typeOffset = 11; // Стандартная позиция типа
                    int lengthOffset = 16; // Стандартная позиция длины
                    
                    // Если имя смещено, пробуем найти тип на стандартной позиции 11 или на позиции с учетом смещения
                    char fieldType = (char)fieldData[typeOffset];
                    byte fieldLength = fieldData[lengthOffset];
                    byte fieldDecimals = fieldData[17];
                    
                    // Если тип на стандартной позиции невалиден, но имя найдено - возможно смещение влияет
                    // Пробуем найти тип в диапазоне 11-13
                    if (!"CNFLDTBIYGM".Contains(fieldType))
                    {
                        for (int to = 11; to <= 13 && to < 32; to++)
                        {
                            char testType = (char)fieldData[to];
                            if ("CNFLDTBIYGM".Contains(testType))
                            {
                                fieldType = testType;
                                typeOffset = to;
                                // Корректируем offset для длины
                                lengthOffset = typeOffset + 5; // Длина обычно через 5 байт после типа
                                if (lengthOffset < 32)
                                {
                                    fieldLength = fieldData[lengthOffset];
                                }
                                break;
                            }
                        }
                    }
                    
                    // Проверка корректности данных поля - это ключевой критерий
                    if (fieldLength == 0 || fieldLength > 255)
                    {
                        // Пробуем найти длину в диапазоне 14-18
                        for (int lo = 14; lo <= 18 && lo < 32; lo++)
                        {
                            byte testLength = fieldData[lo];
                            if (testLength > 0 && testLength <= 255)
                            {
                                fieldLength = testLength;
                                lengthOffset = lo;
                                fieldDecimals = (lo + 1 < 32) ? fieldData[lo + 1] : (byte)0;
                                break;
                            }
                        }
                    }
                    
                    // Если все еще невалидны тип или длина - пропускаем
                    if (fieldLength == 0 || fieldLength > 255 || !"CNFLDTBIYGM".Contains(fieldType))
                    {
                        continue;
                    }
                    
                    // Читаем имя поля с учетом смещения
                    string fieldName = string.Empty;
                    
                    // Читаем имя с найденного смещения
                    // Имя может занимать до 11 байт, но обычно заканчивается нулевым символом или пробелом
                    if (nameStartOffset >= 0 && nameStartOffset < 11)
                    {
                        // Читаем имя поля напрямую из байтов, обрезая по нулевому символу или пробелу
                        List<byte> nameBytes = new List<byte>();
                        int maxNameLen = 11 - nameStartOffset; // Максимальная длина от смещения до конца блока имени
                        
                        // Читаем имя поля полностью до первого нулевого байта
                        // Имя поля в DBF может быть до 11 байт, но обычно заканчивается нулевым байтом
                        // Читаем все символы подряд от начала имени до нулевого байта или до позиции 11
                        for (int i = nameStartOffset; i < 11 && i < fieldData.Length; i++)
                        {
                            byte b = fieldData[i];
                            
                            // Если встретили нулевой байт - это конец имени
                            if (b == 0x00)
                            {
                                break;
                            }
                            
                            // Добавляем ВСЕ печатные символы (не только буквы и цифры)
                            // В некоторых DBF файлах имена могут содержать различные символы
                            // Читаем все символы от 0x20 (пробел) до 0x7E (~)
                            if (b >= 0x20 && b <= 0x7E)
                            {
                                nameBytes.Add(b);
                            }
                            // Если встретили символ вне диапазона печатных символов
                            else if (nameBytes.Count > 0)
                            {
                                // Уже читали символы - это конец имени
                                break;
                            }
                            // Если невалидный символ в начале - пропускаем (это не должно происходить после nameStartOffset)
                        }
                        
                        if (nameBytes.Count > 0)
                        {
                            // Обрезаем пробелы в конце
                            while (nameBytes.Count > 0 && nameBytes[nameBytes.Count - 1] == 0x20)
                            {
                                nameBytes.RemoveAt(nameBytes.Count - 1);
                            }
                            
                            if (nameBytes.Count > 0)
                            {
                                // Пробуем ASCII сначала (для английских имен)
                                try
                                {
                                    fieldName = Encoding.ASCII.GetString(nameBytes.ToArray()).Trim();
                                    // Проверяем, что имя содержит хотя бы одну букву
                                    if (string.IsNullOrEmpty(fieldName) || !fieldName.Any(c => char.IsLetter(c)))
                                    {
                                        throw new Exception("Invalid ASCII name");
                                    }
                                }
                                catch
                                {
                                    // Пробуем CP866 (для русских имен)
                                    try
                                    {
                                        fieldName = Encoding.GetEncoding(866).GetString(nameBytes.ToArray()).Trim();
                                        if (string.IsNullOrEmpty(fieldName))
                                        {
                                            throw new Exception("Invalid CP866 name");
                                        }
                                    }
                                    catch
                                    {
                                        // Последний вариант - UTF8
                                        try
                                        {
                                            fieldName = Encoding.UTF8.GetString(nameBytes.ToArray()).Trim();
                                        }
                                        catch
                                        {
                                            fieldName = string.Empty;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    
                    // Обрезаем пробелы и нулевые символы
                    fieldName = fieldName.Trim('\0', ' ', '\t', '\r', '\n');
                    
                    // Если имя пустое - пропускаем
                    if (string.IsNullOrEmpty(fieldName))
                    {
                        continue;
                    }
                    
                    // Очищаем имя от недопустимых символов (оставляем только буквы, цифры, подчеркивания)
                    // Но принимаем поле, если хотя бы первые символы валидны
                    if (!string.IsNullOrEmpty(fieldName))
                    {
                        // Находим валидную часть имени
                        int validLength = 0;
                        for (int i = 0; i < fieldName.Length; i++)
                        {
                            if (char.IsLetterOrDigit(fieldName[i]) || fieldName[i] == '_')
                            {
                                validLength = i + 1;
                            }
                            else if (i > 0 && validLength > 0)
                            {
                                // Останавливаемся на первом недопустимом символе после валидных
                                break;
                            }
                        }
                        
                        if (validLength > 0)
                        {
                            fieldName = fieldName.Substring(0, validLength);
                        }
                        else if (fieldName.Length > 0)
                        {
                            // Если имя не валидно, но тип и длина валидны - создаем имя на основе типа и позиции
                            fieldName = $"FIELD_{_fields.Count + 1}";
                        }
                        else
                        {
                            continue;
                        }
                    }
                    else
                    {
                        // Если имя не удалось прочитать, но тип валиден - пропускаем
                        continue;
                    }

                    _fields.Add(new DbfField
                    {
                        Name = fieldName,
                        Type = fieldType,
                        Offset = currentOffset,
                        Length = fieldLength,
                        Decimals = fieldDecimals
                    });

                    currentOffset += fieldLength;
                    
                    // Если нашли хотя бы одно поле, продолжаем читать до конца заголовка
                }
                
                if (_fields.Count == 0)
                {
                    // Попробуем прочитать заголовок заново с отладкой
                    _stream.Position = 0;
                    byte sig = _reader.ReadByte();
                    byte[] dateBytes = _reader.ReadBytes(3);
                    uint recCount = _reader.ReadUInt32();
                    ushort hdrLen = _reader.ReadUInt16();
                    ushort recLen = _reader.ReadUInt16();
                    byte[] reserved = _reader.ReadBytes(2);
                    
                    long startPos = _stream.Position;
                    
                    System.Diagnostics.Debug.WriteLine($"DBF Debug: sig=0x{sig:X2}, hdrLen={hdrLen}, startPos={startPos}, fileLen={_stream.Length}");
                    
                    string debugInfo = $"Позиция начала полей: {startPos}, размер заголовка: {hdrLen}\n";
                    debugInfo += $"Первые 64 байта после базового заголовка:\n";
                    long savePos = _stream.Position;
                    byte[] previewBytes = _reader.ReadBytes(Math.Min(64, (int)(_stream.Length - _stream.Position)));
                    for (int i = 0; i < previewBytes.Length; i += 16)
                    {
                        debugInfo += $"  {savePos + i:X4}: ";
                        for (int j = 0; j < Math.Min(16, previewBytes.Length - i); j++)
                        {
                            debugInfo += $"{previewBytes[i + j]:X2} ";
                        }
                        debugInfo += " | ";
                        for (int j = 0; j < Math.Min(16, previewBytes.Length - i); j++)
                        {
                            byte b = previewBytes[i + j];
                            debugInfo += (b >= 0x20 && b < 0x7F) ? $"{(char)b}" : ".";
                        }
                        debugInfo += "\n";
                    }
                    _stream.Position = savePos;
                    
                    debugInfo += "\nПопытка чтения полей:\n";

                    for (int i = 0; i < Math.Min(10, (hdrLen - startPos) / 32); i++)
                    {
                        if (_stream.Position + 32 > _stream.Length)
                            break;
                            
                        long fieldPos = _stream.Position;
                        byte[] testField = _reader.ReadBytes(32);
                        string testNameASCII = Encoding.ASCII.GetString(testField, 0, 11).TrimEnd('\0').TrimEnd(' ');
                        string testName866 = Encoding.GetEncoding(866).GetString(testField, 0, 11).TrimEnd('\0').TrimEnd(' ');
                        char testType = (char)testField[11];
                        byte testLen = testField[16];
                        string hexPreview = string.Join(" ", testField.Take(11).Select(b => $"{b:X2}"));
                        debugInfo += $"  Поле {i}: pos={fieldPos}, hex={hexPreview}, ASCII='{testNameASCII}', CP866='{testName866}', type='{testType}' (0x{(byte)testType:X2}), len={testLen}, decimals={testField[17]}\n";
                    }
                    _stream.Position = savePos;
                    
                    System.Diagnostics.Debug.WriteLine(debugInfo);
                    
                    throw new InvalidDataException($"В DBF файле не найдено полей. Заголовок: сигнатура=0x{sig:X2}, размер заголовка={hdrLen}, позиция после базового заголовка={startPos}.\n{debugInfo}Файл может быть поврежденным или иметь неподдерживаемый формат.");
                }

                // Пропускаем оставшиеся байты до начала данных
                _stream.Position = headerLength;
            }
            catch (Exception ex) when (!(ex is InvalidDataException))
            {
                // Обёртываем другие исключения для более понятного сообщения
                throw new InvalidDataException($"Ошибка при чтении структуры DBF файла: {ex.Message}", ex);
            }
        }

        public DbfHeader Header => _header;
        
        public IReadOnlyList<DbfField> Fields => _fields;

        public IEnumerable<Dictionary<string, object?>> ReadRecords()
        {
            // Собираем все записи в список внутри try-catch, затем возвращаем через yield
            List<Dictionary<string, object?>> records = new List<Dictionary<string, object?>>();
            
            try
            {
                for (uint i = 0; i < _header.RecordCount; i++)
                {
                    // Проверяем, не достигли ли конца файла
                    if (_stream.Position >= _stream.Length)
                    {
                        break;
                    }

                    // Проверяем, есть ли еще данные для чтения
                    if (_stream.Position + 1 > _stream.Length)
                    {
                        break;
                    }

                    // Проверяем флаг удаления записи
                    byte deleteFlag = _reader.ReadByte();
                    if (deleteFlag == 0x2A) // Запись помечена как удаленная
                    {
                        // Пропускаем запись
                        if (_stream.Position + _header.RecordLength - 1 <= _stream.Length)
                        {
                            _stream.Seek(_header.RecordLength - 1, SeekOrigin.Current);
                        }
                        else
                        {
                            break; // Достигли конца файла
                        }
                        continue;
                    }

                    var record = new Dictionary<string, object?>();

                    foreach (var field in _fields)
                    {
                        if (_stream.Position + field.Length > _stream.Length)
                        {
                            break; // Достигли конца файла
                        }

                        try
                        {
                            byte[] fieldData = _reader.ReadBytes(field.Length);
                            string fieldName = field.Name.ToUpperInvariant();
                            object? value = ParseFieldValue(field, fieldData);
                            record[fieldName] = value;
                        }
                        catch
                        {
                            // Если не удалось прочитать поле - пропускаем его, но продолжаем чтение
                            record[field.Name.ToUpperInvariant()] = null;
                        }
                    }

                    // Пропускаем оставшиеся байты записи, если есть
                    long bytesRead = 1 + _fields.Sum(f => f.Length);
                    if (bytesRead < _header.RecordLength)
                    {
                        long remaining = _header.RecordLength - bytesRead;
                        if (_stream.Position + remaining <= _stream.Length)
                        {
                            _stream.Seek(remaining, SeekOrigin.Current);
                        }
                        else
                        {
                            // Достигли конца файла - выходим
                            break;
                        }
                    }

                    records.Add(record);
                }
            }
            catch (Exception ex)
            {
                // Если возникла ошибка при чтении записей - логируем, но возвращаем то, что удалось прочитать
                System.Diagnostics.Debug.WriteLine($"Ошибка при чтении записей DBF: {ex.Message}");
            }

            // Возвращаем записи через yield вне блока try-catch
            foreach (var record in records)
            {
                yield return record;
            }
        }

        /// <summary>
        /// Пытается декодировать имя поля с использованием разных кодировок
        /// </summary>
        private string TryDecodeFieldName(byte[] data, int offset, int length)
        {
            byte[] nameBytes = new byte[length];
            Array.Copy(data, offset, nameBytes, 0, length);
            
            // Список кодировок для попытки (в порядке приоритета)
            Encoding[] encodings = new[]
            {
                Encoding.ASCII,      // Стандартная для имен полей
                Encoding.GetEncoding(866), // DOS/Russian
                Encoding.UTF8,
                Encoding.GetEncoding(1251) // Windows-1251
            };
            
            foreach (var encoding in encodings)
            {
                try
                {
                    string name = encoding.GetString(nameBytes).TrimEnd('\0').TrimEnd(' ');
                    // Проверяем, что имя содержит только допустимые символы
                    if (!string.IsNullOrEmpty(name) && name.Length > 0)
                    {
                        bool isValid = true;
                        foreach (char c in name)
                        {
                            if (char.IsControl(c) && c != '\0')
                            {
                                isValid = false;
                                break;
                            }
                        }
                        if (isValid)
                        {
                            return name;
                        }
                    }
                }
                catch
                {
                    // Пробуем следующую кодировку
                    continue;
                }
            }
            
            // Если ничего не подошло, используем ASCII как последний вариант
            return Encoding.ASCII.GetString(nameBytes).TrimEnd('\0').TrimEnd(' ');
        }
        
        /// <summary>
        /// Пытается декодировать данные поля с использованием разных кодировок
        /// Автоматически определяет наиболее подходящую кодировку
        /// </summary>
        private string TryDecodeFieldData(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return string.Empty;
            }
            
            // Обрезаем нулевые байты в конце (в DBF поля могут быть дополнены нулями)
            int dataLength = data.Length;
            while (dataLength > 0 && data[dataLength - 1] == 0)
            {
                dataLength--;
            }
            
            if (dataLength == 0)
            {
                return string.Empty;
            }
            
            // Создаем массив без нулевых байтов в конце
            byte[] cleanData = new byte[dataLength];
            Array.Copy(data, 0, cleanData, 0, dataLength);
            
            // Список кодировок для попытки (в порядке приоритета для русских данных)
            Encoding[] encodings = new[]
            {
                Encoding.GetEncoding(866),  // DOS/Russian (CP866) - приоритет для старых DBF файлов
                Encoding.GetEncoding(1251),  // Windows-1251 - для более новых файлов
                Encoding.UTF8,               // UTF-8
                Encoding.ASCII               // ASCII как последний вариант
            };
            
            string bestText = string.Empty;
            int bestScore = -1;
            bool hasRussianInBest = false;
            
            foreach (var encoding in encodings)
            {
                try
                {
                    string text = encoding.GetString(cleanData);

                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    // Оцениваем качество декодирования
                    int score = 0;
                    int russianCharsCount = 0;
                    int latinCharsCount = 0;
                    bool hasValidChars = false;
                    bool hasRussian = false;
                    bool hasInvalidChars = false;
                    bool hasKrakozyabry = false; // Кракозябры - признак неправильной кодировки

                    foreach (char c in text)
                    {
                        // Проверяем на русские буквы (кириллицу) в диапазоне 0x0410-0x044F (А-я)
                        if ((c >= 0x0410 && c <= 0x044F))
                        {
                            hasRussian = true;
                            russianCharsCount++;
                            score += 10; // Большой бонус за русские буквы
                            hasValidChars = true;
                        }
                        // Расширенная кириллица
                        else if ((c >= 0x0400 && c <= 0x04FF) || (c >= 0x0500 && c <= 0x052F))
                        {
                            hasRussian = true;
                            russianCharsCount++;
                            score += 8;
                            hasValidChars = true;
                        }
                        // Проверяем на латинские буквы и цифры
                        else if (char.IsLetterOrDigit(c) && (c >= 0x0020 && c <= 0x007F))
                        {
                            latinCharsCount++;
                            score += 2;
                            hasValidChars = true;
                        }
                        // Пунктуация и пробелы (ASCII)
                        else if ((char.IsPunctuation(c) || char.IsWhiteSpace(c)) && c < 0x0080)
                        {
                            score += 1;
                            hasValidChars = true;
                        }
                        // Проверяем на кракозябры - символы из диапазона 0x0080-0x00FF, которые не являются русскими
                        // Это признак того, что Windows-1251 был прочитан как CP866 или наоборот
                        else if (c >= 0x0080 && c <= 0x00FF && !((c >= 0x0410 && c <= 0x044F) || (c >= 0x0400 && c <= 0x04FF)))
                        {
                            hasKrakozyabry = true;
                            score -= 20; // Большой штраф за кракозябры
                        }
                        // Проверяем на невалидные символы (иероглифы, контрольные символы)
                        else if (char.IsControl(c) && c != '\0' && c != '\r' && c != '\n' && c != '\t')
                        {
                            hasInvalidChars = true;
                            score -= 5; // Штраф за контрольные символы
                        }
                        // Проверяем на подозрительные символы (могут быть из-за неправильной кодировки)
                        else if ((c >= 0x2000 && c <= 0x206F) || // Разные пробелы
                                 (c >= 0x2070 && c <= 0x209F))    // Надстрочные/подстрочные
                        {
                            score -= 2; // Небольшой штраф
                        }
                    }
                    if (hasKrakozyabry && russianCharsCount > 0)
                    {
                        // Кракозябры в присутствии русских - признак неправильной кодировки
                        score -= 50;
                    }

                    // Если найдена кодировка с русскими буквами без кракозябр - она имеет приоритет
                    if (hasRussian && !hasInvalidChars && !hasKrakozyabry && score > bestScore)
                    {
                        bestScore = score;
                        bestText = text;
                        hasRussianInBest = true;
                    }
                    // Если еще не нашли вариант с русскими - берем любой валидный без кракозябр
                    else if (!hasRussianInBest && hasValidChars && !hasInvalidChars && !hasKrakozyabry && score > bestScore)
                    {
                        bestScore = score;
                        bestText = text;
                    }
                }
                catch
                {
                    continue;
                }
            }
            
            if (string.IsNullOrEmpty(bestText))
            {
                try
                {
                    bestText = Encoding.GetEncoding(866).GetString(cleanData).Trim();
                }
                catch
                {
                    try
                    {
                        bestText = Encoding.GetEncoding(1251).GetString(cleanData).Trim();
                    }
                    catch
                    {
                        try
                        {
                            bestText = Encoding.UTF8.GetString(cleanData).Trim();
                        }
                        catch
                        {
                            bestText = Encoding.ASCII.GetString(cleanData).Trim();
                        }
                    }
                }
            }
            
            return bestText;
        }

        private object? ParseFieldValue(DbfField field, byte[] data)
        {
            // Пробуем разные кодировки для чтения данных
            string text = TryDecodeFieldData(data);
            
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            switch (field.Type)
            {
                case 'C': // Character
                    return text.TrimEnd('\0', ' ', '\r', '\n');

                case 'N': // Numeric
                    if (field.Decimals > 0)
                    {
                        if (decimal.TryParse(text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal decValue))
                        {
                            return decValue;
                        }
                    }
                    else
                    {
                        if (int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int intValue))
                        {
                            return intValue;
                        }
                    }
                    return text.Trim();

                case 'D': // Date (YYYYMMDD)
                    if (field.Length > 8)
                    {
                        return text.TrimEnd('\0').TrimEnd('\r', '\n');
                    }
                    
                    // Стандарт дат - 8 байт
                    if (text.Length >= 8 && DateTime.TryParseExact(text.Substring(0, 8), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out DateTime dateValue))
                    {
                        return dateValue;
                    }
                    return text.Trim();

                case 'L': // Logical
                    string trimmedText = text.Trim();
                    if (trimmedText.Length == 1)
                    {
                        char ch = trimmedText[0];
                        if (ch == 'T' || ch == 't' || ch == 'Y' || ch == 'y')
                        {
                            return true;
                        }
                        if (ch == 'F' || ch == 'f' || ch == 'N' || ch == 'n')
                        {
                            return false;
                        }
                    }
                    return text.Trim();

                case 'F': // Float
                    if (double.TryParse(text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double doubleValue))
                    {
                        return doubleValue;
                    }
                    return text.Trim();

                case 'I': // Integer (4-byte integer) или может содержать текст в некоторых форматах
                case 'M': // Memo - может содержать текст
                    if (int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int intVal))
                    {
                        return intVal;
                    }
                    return text.Trim();

                default:
                    return text.Trim();
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _reader?.Dispose();
                _stream?.Dispose();
                _disposed = true;
            }
        }
    }

    public sealed class DbfHeader
    {
        public byte Signature { get; set; }
        public uint RecordCount { get; set; }
        public ushort HeaderLength { get; set; }
        public ushort RecordLength { get; set; }
    }

    public sealed class DbfField
    {
        public string Name { get; set; } = string.Empty;
        public char Type { get; set; }
        public uint Offset { get; set; }
        public byte Length { get; set; }
        public byte Decimals { get; set; }
    }
}
