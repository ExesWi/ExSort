# Скрипт для подготовки портативной версии ExSort
# Запуск: .\PreparePortable.ps1

Write-Host "=== Подготовка портативной версии ExSort ===" -ForegroundColor Cyan
Write-Host ""

# Путь к папке проекта
$projectRoot = Split-Path -Parent $PSScriptRoot
$sourcePath = Join-Path $projectRoot "ExSort\bin\Release\net8.0-windows"
$targetPath = Join-Path $projectRoot "ExSort_Portable"

# Проверка существования исходной папки
if (-not (Test-Path $sourcePath)) {
    Write-Host "❌ Ошибка: Папка Release не найдена: $sourcePath" -ForegroundColor Red
    Write-Host "   Сначала скомпилируйте проект в режиме Release!" -ForegroundColor Yellow
    exit 1
}

Write-Host "📁 Исходная папка: $sourcePath" -ForegroundColor Green
Write-Host "📁 Целевая папка: $targetPath" -ForegroundColor Green
Write-Host ""

# Удаление старой портативной версии
if (Test-Path $targetPath) {
    Write-Host "🗑️  Удаление старой портативной версии..." -ForegroundColor Yellow
    Remove-Item -Path $targetPath -Recurse -Force
}

# Копирование файлов
Write-Host "📋 Копирование файлов..." -ForegroundColor Yellow
Copy-Item -Path $sourcePath -Destination $targetPath -Recurse -Force

# Проверка обязательных файлов
Write-Host ""
Write-Host "🔍 Проверка обязательных файлов..." -ForegroundColor Yellow

$requiredFiles = @(
    "ExSort.exe",
    "ExSort.dll",
    "config.json"
)

$allFound = $true
foreach ($file in $requiredFiles) {
    $filePath = Join-Path $targetPath $file
    if (Test-Path $filePath) {
        Write-Host "  ✅ $file" -ForegroundColor Green
    } else {
        Write-Host "  ❌ $file - НЕ НАЙДЕН!" -ForegroundColor Red
        $allFound = $false
    }
}

# Проверка config.json
$configPath = Join-Path $targetPath "config.json"
if (Test-Path $configPath) {
    $configContent = Get-Content $configPath -Raw | ConvertFrom-Json
    
    # Проверка путей
    if ($configContent.Users.JsonPath -match "^[A-Z]:\\") {
        Write-Host "  ⚠️  Внимание: JsonPath в config.json содержит абсолютный путь!" -ForegroundColor Yellow
        Write-Host "     Рекомендуется использовать относительный путь: users.json" -ForegroundColor Yellow
    }
    
    if ($configContent.SortStatus.ConfigPath -match "^[A-Z]:\\") {
        Write-Host "  ⚠️  Внимание: ConfigPath в config.json содержит абсолютный путь!" -ForegroundColor Yellow
        Write-Host "     Рекомендуется использовать относительный путь: sortstatus.config" -ForegroundColor Yellow
    }
}

Write-Host ""
if ($allFound) {
    Write-Host "✅ Портативная версия успешно подготовлена!" -ForegroundColor Green
    Write-Host ""
    Write-Host "📦 Папка готова к переносу: $targetPath" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "📝 Следующие шаги:" -ForegroundColor Cyan
    Write-Host "   1. Скопируйте папку ExSort_Portable на целевой компьютер" -ForegroundColor White
    Write-Host "   2. Убедитесь, что установлен .NET 8.0 Desktop Runtime" -ForegroundColor White
    Write-Host "   3. Запустите ExSort.exe" -ForegroundColor White
} else {
    Write-Host "❌ Ошибка: Не все обязательные файлы найдены!" -ForegroundColor Red
    exit 1
}

