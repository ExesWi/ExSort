# Скрипт автоматической установки ExSort
# Этот скрипт устанавливает .NET Runtime (если нужно) и приложение ExSort
# Использование: Запустите от имени администратора

# Установка кодировки для корректного отображения русских символов
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

function Write-Step {
    param([string]$Message, [string]$Status = "INFO")
    
    $colors = @{
        "INFO" = "Cyan"
        "SUCCESS" = "Green"
        "ERROR" = "Red"
        "WARNING" = "Yellow"
    }
    
    $color = $colors[$Status]
    Write-Host $Message -ForegroundColor $color
}

function Test-AdminRights {
    $currentPrincipal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-DotNetInstalled {
    $paths = @(
        "HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost",
        "HKLM:\SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedhost"
    )
    
    foreach ($path in $paths) {
        if (Test-Path $path) {
            $version = (Get-ItemProperty $path -ErrorAction SilentlyContinue).Version
            if ($version -and $version -like "8.*") {
                return $true
            }
        }
    }
    
    return $false
}

function Install-DotNetRuntime {
    Write-Step "[2/3] Установка .NET 8.0 Desktop Runtime..." "INFO"
    
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $localDotNet = Join-Path $scriptDir "dotnet-desktop-runtime-8.0.x64.exe"
    $dotnetInstaller = $null
    
    # Проверяем, есть ли локальный файл на флешке
    if (Test-Path $localDotNet) {
        Write-Step "[✓] Найден локальный установщик .NET Runtime на флешке" "SUCCESS"
        $dotnetInstaller = $localDotNet
    }
    else {
        # Скачиваем .NET Runtime
        Write-Step "Скачивание .NET Runtime..." "INFO"
        
        $tempDir = Join-Path $env:TEMP "ExSortSetup"
        if (-not (Test-Path $tempDir)) {
            New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
        }
        
        # URL для скачивания .NET 8.0 Desktop Runtime x64
        # ВНИМАНИЕ: Если URL не работает, обновите его на актуальный с https://dotnet.microsoft.com/download/dotnet/8.0
        $dotnetUrl = "https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe"
        $dotnetInstaller = Join-Path $tempDir "dotnet-runtime.exe"
        
        # Если файл еще не скачан, скачиваем
        if (-not (Test-Path $dotnetInstaller)) {
            Write-Step "Скачивание установщика .NET Runtime..." "INFO"
            Write-Step "Попытка получить актуальную ссылку..." "INFO"
            
            try {
                [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
                
                # Пробуем несколько вариантов URL
                $urls = @(
                    $dotnetUrl,
                    "https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe",
                    "https://dotnetcli.azureedge.net/dotnet/WindowsDesktop/8.0.0/dotnet-desktop-runtime-8.0.0-win-x64.exe"
                )
                
                $downloaded = $false
                foreach ($url in $urls) {
                    try {
                        Write-Step "Попытка: $url" "INFO"
                        Invoke-WebRequest -Uri $url -OutFile $dotnetInstaller -UseBasicParsing -ErrorAction Stop
                        Write-Step "[✓] .NET Runtime скачан" "SUCCESS"
                        $downloaded = $true
                        break
                    }
                    catch {
                        Write-Step "Не удалось: $($_.Exception.Message)" "WARNING"
                        continue
                    }
                }
                
                if (-not $downloaded) {
                    throw "Не удалось скачать ни по одному из URL"
                }
            }
            catch {
                Write-Step "[✗] Ошибка при скачивании .NET Runtime" "ERROR"
                Write-Step "Пожалуйста, скачайте и установите вручную:" "WARNING"
                Write-Step "https://dotnet.microsoft.com/download/dotnet/8.0" "INFO"
                Write-Step "ИЛИ поместите файл dotnet-desktop-runtime-8.0.x64.exe в папку с этим скриптом" "WARNING"
                
                # Открываем страницу загрузки
                Start-Process "https://dotnet.microsoft.com/download/dotnet/8.0"
                return $false
            }
        }
    }
    
    # Проверяем, что файл существует
    if (-not (Test-Path $dotnetInstaller)) {
        Write-Step "[✗] Файл установщика не найден: $dotnetInstaller" "ERROR"
        return $false
    }
    
    # Устанавливаем .NET Runtime
    Write-Step "Установка .NET Runtime (это может занять несколько минут)..." "INFO"
    Write-Step "Файл: $dotnetInstaller" "INFO"
    
    try {
        $process = Start-Process -FilePath $dotnetInstaller -ArgumentList "/quiet", "/norestart" -Wait -PassThru -NoNewWindow
        
        if ($process.ExitCode -eq 0) {
            Write-Step "[✓] .NET Runtime установлен успешно" "SUCCESS"
            return $true
        }
        elseif ($process.ExitCode -eq 3010) {
            Write-Step "[✓] .NET Runtime установлен (требуется перезагрузка)" "SUCCESS"
            Write-Step "ВНИМАНИЕ: Для завершения установки может потребоваться перезагрузка" "WARNING"
            $reboot = Read-Host "Перезагрузить компьютер сейчас? (Y/N)"
            if ($reboot -eq "Y" -or $reboot -eq "y") {
                Restart-Computer -Force
                return $true
            }
            Write-Step "Продолжаем установку приложения..." "INFO"
            return $true
        }
        else {
            Write-Step "[✗] Ошибка при установке .NET Runtime (код: $($process.ExitCode))" "ERROR"
            Write-Step "Попробуйте установить вручную:" "WARNING"
            Write-Step "https://dotnet.microsoft.com/download/dotnet/8.0" "INFO"
            return $false
        }
    }
    catch {
        Write-Step "[✗] Ошибка при установке .NET Runtime" "ERROR"
        Write-Step $_.Exception.Message "ERROR"
        return $false
    }
}

function Install-ExSort {
    Write-Step "[3/3] Установка ExSort..." "INFO"
    
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $sourceDir = Join-Path $scriptDir "bin\Release\net8.0-windows"
    $installDir = Join-Path ${env:ProgramFiles} "ExSort"
    
    # Проверяем наличие файлов приложения
    if (-not (Test-Path (Join-Path $sourceDir "ExSort.exe"))) {
        Write-Step "[✗] Файлы приложения не найдены!" "ERROR"
        Write-Step "Ожидаемая папка: $sourceDir" "WARNING"
        Write-Step "Сначала скомпилируйте проект в режиме Release." "WARNING"
        return $false
    }
    
    # Создаем папку установки
    if (-not (Test-Path $installDir)) {
        New-Item -ItemType Directory -Path $installDir -Force | Out-Null
    }
    
    # Копируем файлы
    Write-Step "Копирование файлов..." "INFO"
    try {
        Copy-Item -Path "$sourceDir\*" -Destination $installDir -Recurse -Force
        Write-Step "[✓] Файлы скопированы" "SUCCESS"
    }
    catch {
        Write-Step "[✗] Ошибка при копировании файлов" "ERROR"
        Write-Step $_.Exception.Message "ERROR"
        return $false
    }
    
    # Создаем ярлык в меню Пуск
    Write-Step "Создание ярлыков..." "INFO"
    $startMenu = Join-Path ${env:ProgramData} "Microsoft\Windows\Start Menu\Programs\ExSort"
    if (-not (Test-Path $startMenu)) {
        New-Item -ItemType Directory -Path $startMenu -Force | Out-Null
    }
    
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $startMenu "ExSort.lnk"))
    $shortcut.TargetPath = Join-Path $installDir "ExSort.exe"
    $shortcut.WorkingDirectory = $installDir
    $shortcut.Save()
    Write-Step "[✓] Ярлык в меню Пуск создан" "SUCCESS"
    
    # Предлагаем создать ярлык на рабочем столе
    $createDesktop = Read-Host "Создать ярлык на рабочем столе? (Y/N)"
    if ($createDesktop -eq "Y" -or $createDesktop -eq "y") {
        $desktop = [Environment]::GetFolderPath("CommonDesktopDirectory")
        $desktopShortcut = $shell.CreateShortcut((Join-Path $desktop "ExSort.lnk"))
        $desktopShortcut.TargetPath = Join-Path $installDir "ExSort.exe"
        $desktopShortcut.WorkingDirectory = $installDir
        $desktopShortcut.Save()
        Write-Step "[✓] Ярлык на рабочем столе создан" "SUCCESS"
    }
    
    return $installDir
}

# ========================================
# Основной скрипт
# ========================================

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "   Установка ExSort" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Проверка прав администратора
if (-not (Test-AdminRights)) {
    Write-Step "[✗] Требуются права администратора!" "ERROR"
    Write-Step "Запустите этот скрипт от имени администратора." "WARNING"
    Write-Host ""
    Read-Host "Нажмите Enter для выхода"
    exit 1
}

# Проверка наличия .NET 8.0 Desktop Runtime
Write-Step "[1/3] Проверка .NET 8.0 Desktop Runtime..." "INFO"
Write-Host ""

if (Test-DotNetInstalled) {
    Write-Step "[✓] .NET Runtime найден" "SUCCESS"
    Write-Host ""
}
else {
    Write-Step "[!] .NET 8.0 Desktop Runtime не найден" "WARNING"
    Write-Host ""
    
    if (-not (Install-DotNetRuntime)) {
        Write-Host ""
        Read-Host "Нажмите Enter для выхода"
        exit 1
    }
    Write-Host ""
}

# Установка приложения
$installDir = Install-ExSort

if (-not $installDir) {
    Write-Host ""
    Read-Host "Нажмите Enter для выхода"
    exit 1
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Green
Write-Host "   Установка завершена!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host ""
Write-Step "Приложение установлено в: $installDir" "INFO"
Write-Host ""

$runNow = Read-Host "Запустить ExSort сейчас? (Y/N)"
if ($runNow -eq "Y" -or $runNow -eq "y") {
    Start-Process (Join-Path $installDir "ExSort.exe")
}

Write-Host ""
Write-Step "Готово!" "SUCCESS"
Write-Host ""
Read-Host "Нажмите Enter для выхода"

