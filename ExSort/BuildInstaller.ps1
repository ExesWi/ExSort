param(
    [string]$InnoCompilerPath = ""
)

Write-Host "=== Сборка установщика ExSort ===" -ForegroundColor Cyan
Write-Host ""

$projectRoot = Split-Path -Parent $PSScriptRoot
$releasePath = Join-Path $projectRoot "ExSort\bin\Release\net8.0-windows"
$issPath = Join-Path $projectRoot "ExSort\Setup.iss"

if ([string]::IsNullOrWhiteSpace($InnoCompilerPath)) {
    $possiblePaths = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        "C:\Program Files (x86)\Inno Setup 5\ISCC.exe",
        "C:\Program Files\Inno Setup 5\ISCC.exe"
    )
    
    foreach ($path in $possiblePaths) {
        if (Test-Path $path) {
            $InnoCompilerPath = $path
            break
        }
    }
}

if ([string]::IsNullOrWhiteSpace($InnoCompilerPath) -or -not (Test-Path $InnoCompilerPath)) {
    Write-Host "❌ Inno Setup Compiler не найден!" -ForegroundColor Red
    Write-Host ""
    Write-Host "Установите Inno Setup:" -ForegroundColor Yellow
    Write-Host "  https://jrsoftware.org/isdl.php" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Или укажите путь вручную:" -ForegroundColor Yellow
    Write-Host "  .\BuildInstaller.ps1 -InnoCompilerPath 'C:\Program Files\Inno Setup 6\ISCC.exe'" -ForegroundColor Cyan
    exit 1
}

Write-Host "✅ Inno Setup найден: $InnoCompilerPath" -ForegroundColor Green

# Проверка наличия Release сборки
if (-not (Test-Path $releasePath)) {
    Write-Host "❌ Release сборка не найдена: $releasePath" -ForegroundColor Red
    Write-Host ""
    Write-Host "Сначала скомпилируйте проект в режиме Release!" -ForegroundColor Yellow
    Write-Host "  В Visual Studio: Build → Configuration Manager → Release" -ForegroundColor Cyan
    Write-Host "  Затем: Build → Build Solution (или Ctrl+Shift+B)" -ForegroundColor Cyan
    exit 1
}

# Проверка обязательных файлов
Write-Host ""
Write-Host "🔍 Проверка файлов..." -ForegroundColor Yellow

$requiredFiles = @("ExSort.exe", "ExSort.dll", "config.json")
$allFound = $true

foreach ($file in $requiredFiles) {
    $filePath = Join-Path $releasePath $file
    if (Test-Path $filePath) {
        Write-Host "  ✅ $file" -ForegroundColor Green
    } else {
        Write-Host "  ❌ $file - НЕ НАЙДЕН!" -ForegroundColor Red
        $allFound = $false
    }
}

if (-not $allFound) {
    Write-Host ""
    Write-Host "❌ Не все необходимые файлы найдены!" -ForegroundColor Red
    exit 1
}

# Проверка наличия скрипта установщика
if (-not (Test-Path $issPath)) {
    Write-Host "❌ Скрипт установщика не найден: $issPath" -ForegroundColor Red
    exit 1
}

# Создание папки для установщика
$installerDir = Join-Path $projectRoot "ExSort\Installer"
if (-not (Test-Path $installerDir)) {
    New-Item -ItemType Directory -Path $installerDir -Force | Out-Null
}

# Компиляция установщика
Write-Host ""
Write-Host "🔨 Компиляция установщика..." -ForegroundColor Cyan
Write-Host "  Скрипт: $issPath" -ForegroundColor Gray
Write-Host ""

try {
    & $InnoCompilerPath $issPath
    
    if ($LASTEXITCODE -eq 0) {
        Write-Host ""
        Write-Host "✅ Установщик успешно создан!" -ForegroundColor Green
        
        $installerPath = Join-Path $installerDir "ExSort-Setup.exe"
        if (Test-Path $installerPath) {
            $fileInfo = Get-Item $installerPath
            $sizeMB = [math]::Round($fileInfo.Length / 1MB, 2)
            
            Write-Host ""
            Write-Host "📦 Информация об установщике:" -ForegroundColor Cyan
            Write-Host "  Путь: $installerPath" -ForegroundColor White
            Write-Host "  Размер: $sizeMB MB" -ForegroundColor White
            Write-Host ""
            Write-Host "🎉 Готово! Установщик можно распространять." -ForegroundColor Green
        } else {
            Write-Host "⚠️  Установщик не найден по ожидаемому пути" -ForegroundColor Yellow
        }
    } else {
        Write-Host ""
        Write-Host "❌ Ошибка при компиляции установщика" -ForegroundColor Red
        Write-Host "  Код ошибки: $LASTEXITCODE" -ForegroundColor Red
        exit 1
    }
}
catch {
    Write-Host ""
    Write-Host "❌ Ошибка при запуске Inno Setup Compiler" -ForegroundColor Red
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

