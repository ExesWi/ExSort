# Скрипт для подготовки проекта ExSort для копирования на флешку
# Использование: .\PrepareForUSB.ps1 -OutputPath "E:\ExSort"

param(
    [Parameter(Mandatory=$false)]
    [string]$OutputPath = "",
    
    [Parameter(Mandatory=$false)]
    [switch]$Build = $true
)

$ErrorActionPreference = "Stop"

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "   Подготовка ExSort для флешки" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Определяем корневую папку проекта
$projectRoot = Split-Path -Parent $PSScriptRoot
$exSortDir = Join-Path $projectRoot "ExSort"
$releasePath = Join-Path $exSortDir "bin\Release\net8.0-windows"

# Если путь вывода не указан, используем папку на рабочем столе
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $desktop = [Environment]::GetFolderPath("Desktop")
    $OutputPath = Join-Path $desktop "ExSort_ForUSB"
    Write-Host "Путь вывода не указан, используем: $OutputPath" -ForegroundColor Yellow
    Write-Host ""
}

# Сборка проекта
if ($Build) {
    Write-Host "[1/3] Сборка проекта в режиме Release..." -ForegroundColor Cyan
    
    Push-Location $exSortDir
    
    try {
        dotnet build -c Release
        
        if ($LASTEXITCODE -ne 0) {
            Write-Host "❌ Ошибка при сборке проекта!" -ForegroundColor Red
            exit 1
        }
        
        Write-Host "✅ Проект успешно собран" -ForegroundColor Green
    }
    catch {
        Write-Host "❌ Ошибка при сборке: $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
    finally {
        Pop-Location
    }
    
    Write-Host ""
}

# Проверка наличия Release сборки
if (-not (Test-Path $releasePath)) {
    Write-Host "❌ Release сборка не найдена: $releasePath" -ForegroundColor Red
    Write-Host "Сначала скомпилируйте проект в режиме Release!" -ForegroundColor Yellow
    exit 1
}

if (-not (Test-Path (Join-Path $releasePath "ExSort.exe"))) {
    Write-Host "❌ ExSort.exe не найден в Release сборке!" -ForegroundColor Red
    exit 1
}

# Создание структуры папок
Write-Host "[2/3] Создание структуры папок..." -ForegroundColor Cyan

$outputBinPath = Join-Path $OutputPath "bin\Release\net8.0-windows"

if (Test-Path $OutputPath) {
    $overwrite = Read-Host "Папка уже существует. Перезаписать? (Y/N)"
    if ($overwrite -ne "Y" -and $overwrite -ne "y") {
        Write-Host "Отменено." -ForegroundColor Yellow
        exit 0
    }
    Remove-Item $OutputPath -Recurse -Force
}

New-Item -ItemType Directory -Path $outputBinPath -Force | Out-Null
Write-Host "✅ Структура папок создана" -ForegroundColor Green
Write-Host ""

# Копирование файлов
Write-Host "[3/3] Копирование файлов..." -ForegroundColor Cyan

Write-Host "  Копирование файлов приложения..." -ForegroundColor Gray
Copy-Item -Path "$releasePath\*" -Destination $outputBinPath -Recurse -Force

Write-Host "  Копирование скриптов установки..." -ForegroundColor Gray
Copy-Item -Path (Join-Path $exSortDir "УСТАНОВКА.bat") -Destination $OutputPath -Force -ErrorAction SilentlyContinue
Copy-Item -Path (Join-Path $exSortDir "УСТАНОВКА.ps1") -Destination $OutputPath -Force -ErrorAction SilentlyContinue

Write-Host "  Копирование документации..." -ForegroundColor Gray
Copy-Item -Path (Join-Path $exSortDir "ПОДГОТОВКА_ДЛЯ_ФЛЕШКИ.md") -Destination $OutputPath -Force -ErrorAction SilentlyContinue

Write-Host "✅ Файлы скопированы" -ForegroundColor Green
Write-Host ""

# Проверка структуры
Write-Host "Проверка структуры..." -ForegroundColor Cyan

$requiredFiles = @(
    (Join-Path $outputBinPath "ExSort.exe"),
    (Join-Path $outputBinPath "ExSort.dll"),
    (Join-Path $outputBinPath "config.json"),
    (Join-Path $OutputPath "УСТАНОВКА.bat")
)

$allFound = $true
foreach ($file in $requiredFiles) {
    if (Test-Path $file) {
        Write-Host "  ✅ $(Split-Path $file -Leaf)" -ForegroundColor Green
    } else {
        Write-Host "  ❌ $(Split-Path $file -Leaf) - НЕ НАЙДЕН!" -ForegroundColor Red
        $allFound = $false
    }
}

if (-not $allFound) {
    Write-Host ""
    Write-Host "❌ Не все необходимые файлы найдены!" -ForegroundColor Red
    exit 1
}

Write-Host ""

# Подсчет размера
$totalSize = (Get-ChildItem -Path $OutputPath -Recurse -File | Measure-Object -Property Length -Sum).Sum
$totalSizeMB = [math]::Round($totalSize / 1MB, 2)

Write-Host "========================================" -ForegroundColor Green
Write-Host "   Готово!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host ""
Write-Host "📦 Папка для флешки: $OutputPath" -ForegroundColor Cyan
Write-Host "📊 Размер: $totalSizeMB MB" -ForegroundColor Cyan
Write-Host ""
Write-Host "📋 Структура:" -ForegroundColor Yellow
Write-Host "  $OutputPath" -ForegroundColor White
Write-Host "  ├── bin\Release\net8.0-windows\" -ForegroundColor White
Write-Host "  │   └── (все файлы приложения)" -ForegroundColor Gray
Write-Host "  ├── УСТАНОВКА.bat" -ForegroundColor White
Write-Host "  └── УСТАНОВКА.ps1" -ForegroundColor White
Write-Host ""
Write-Host "🚀 Следующие шаги:" -ForegroundColor Yellow
Write-Host "  1. Скопируйте папку '$OutputPath' на флешку" -ForegroundColor White
Write-Host "  2. На целевом ПК запустите УСТАНОВКА.bat от имени администратора" -ForegroundColor White
Write-Host ""
Write-Host "✅ Готово!" -ForegroundColor Green
Write-Host ""

