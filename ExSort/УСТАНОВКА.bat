@echo off
chcp 65001 >nul
title Установка ExSort
color 0A

echo ========================================
echo    Установка ExSort
echo ========================================
echo.

:: Проверка прав администратора
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo [ОШИБКА] Требуются права администратора!
    echo.
    echo Запустите этот файл от имени администратора.
    echo.
    pause
    exit /b 1
)

:: Проверка наличия .NET 8.0 Desktop Runtime
echo [1/3] Проверка .NET 8.0 Desktop Runtime...
echo.

reg query "HKLM\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost" /v Version >nul 2>&1
if %errorLevel% equ 0 (
    echo [✓] .NET Runtime найден
    goto :install_app
)

reg query "HKLM\SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedhost" /v Version >nul 2>&1
if %errorLevel% equ 0 (
    echo [✓] .NET Runtime найден
    goto :install_app
)

:: .NET не найден - проверяем локальный файл или скачиваем
echo [!] .NET 8.0 Desktop Runtime не найден
echo.

:: Проверяем, есть ли локальный файл .NET Runtime на флешке
set "SCRIPT_DIR=%~dp0"
set "LOCAL_DOTNET=%SCRIPT_DIR%dotnet-desktop-runtime-8.0.x64.exe"
set "DOTNET_INSTALLER="

if exist "%LOCAL_DOTNET%" (
    echo [✓] Найден локальный установщик .NET Runtime на флешке
    set "DOTNET_INSTALLER=%LOCAL_DOTNET%"
    goto :install_dotnet
)

:: Скачиваем .NET Runtime
echo [2/3] Скачивание .NET 8.0 Desktop Runtime...
echo.

:: Создаем временную папку
set "TEMP_DIR=%TEMP%\ExSortSetup"
if not exist "%TEMP_DIR%" mkdir "%TEMP_DIR%"

:: URL для скачивания .NET 8.0 Desktop Runtime x64
:: ВНИМАНИЕ: Если URL не работает, обновите его на актуальный с https://dotnet.microsoft.com/download/dotnet/8.0
set "DOTNET_URL=https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe"
set "DOTNET_INSTALLER=%TEMP_DIR%\dotnet-runtime.exe"

:: Проверяем, есть ли уже скачанный файл
if not exist "%DOTNET_INSTALLER%" (
    echo Скачивание установщика .NET Runtime...
    echo Это может занять несколько минут...
    echo.
    echo ВНИМАНИЕ: Автоматическое скачивание может не работать из-за изменения URL.
    echo Используется PowerShell для получения актуальной ссылки...
    echo.
    
    :: Используем PowerShell для получения актуальной ссылки через API или прямую ссылку
    powershell -Command "& {[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; try { $url = 'https://dotnet.microsoft.com/download/dotnet/thank-you/runtime-desktop-8.0.16-windows-x64-installer'; $response = Invoke-WebRequest -Uri 'https://dotnet.microsoft.com/download/dotnet/8.0' -UseBasicParsing; $link = ($response.Links | Where-Object { $_.href -like '*desktop-runtime*' -and $_.href -like '*x64*' -and $_.href -like '*.exe' } | Select-Object -First 1).href; if (-not $link) { $link = 'https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe' }; Write-Host \"Попытка скачать с: $link\"; Invoke-WebRequest -Uri $link -OutFile '%DOTNET_INSTALLER%' -UseBasicParsing -ErrorAction Stop; Write-Host 'Скачивание завершено' } catch { Write-Host \"Ошибка скачивания: $($_.Exception.Message)\"; Write-Host \"Попробуем альтернативный способ...\"; try { $altUrl = 'https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe'; Invoke-WebRequest -Uri $altUrl -OutFile '%DOTNET_INSTALLER%' -UseBasicParsing -ErrorAction Stop; Write-Host 'Скачивание завершено (альтернативный URL)' } catch { Write-Host \"Ошибка: $($_.Exception.Message)\"; exit 1 } }}"
    
    if %errorLevel% neq 0 (
        echo.
        echo [ОШИБКА] Не удалось скачать .NET Runtime автоматически
        echo.
        echo Открываю страницу загрузки в браузере...
        start https://dotnet.microsoft.com/download/dotnet/8.0
        echo.
        echo ==========================================
        echo   РЕШЕНИЕ:
        echo ==========================================
        echo.
        echo 1. Скачайте .NET 8.0 Desktop Runtime x64 вручную:
        echo    https://dotnet.microsoft.com/download/dotnet/8.0
        echo.
        echo 2. Поместите файл dotnet-desktop-runtime-8.0.x64.exe
        echo    в папку с этим скриптом (рядом с УСТАНОВКА.bat)
        echo.
        echo 3. Запустите этот скрипт снова.
        echo.
        pause
        exit /b 1
    )
)

:: Проверяем, что файл действительно существует перед установкой
if not exist "%DOTNET_INSTALLER%" (
    echo.
    echo [ОШИБКА] Файл установщика .NET Runtime не найден: %DOTNET_INSTALLER%
    echo.
    echo Пожалуйста, скачайте .NET 8.0 Desktop Runtime вручную
    echo и поместите файл dotnet-desktop-runtime-8.0.x64.exe
    echo в папку с этим скриптом.
    echo.
    pause
    exit /b 1
)

:install_dotnet

:: Устанавливаем .NET Runtime
echo.
echo [2/3] Установка .NET 8.0 Desktop Runtime...
echo Это может занять несколько минут...
echo.

:: Проверяем еще раз, что файл существует
if not exist "%DOTNET_INSTALLER%" (
    echo [ОШИБКА] Файл установщика не найден: %DOTNET_INSTALLER%
    pause
    exit /b 1
)

echo Запуск установщика: %DOTNET_INSTALLER%
"%DOTNET_INSTALLER%" /quiet /norestart

:: Код 3010 означает успешная установка, но требуется перезагрузка
if %errorLevel% equ 3010 (
    echo [✓] .NET Runtime установлен (требуется перезагрузка)
    echo.
    echo ВНИМАНИЕ: Для завершения установки может потребоваться перезагрузка компьютера.
    echo После перезагрузки запустите этот скрипт снова для установки приложения.
    echo.
    set /p REBOOT_NOW="Перезагрузить компьютер сейчас? (Y/N): "
    if /i "%REBOOT_NOW%"=="Y" (
        shutdown /r /t 10 /c "Перезагрузка для завершения установки .NET Runtime"
        echo.
        echo Компьютер будет перезагружен через 10 секунд...
        pause
        exit /b 0
    )
    echo.
    echo Продолжаем установку приложения...
    echo.
) else if %errorLevel% neq 0 (
    echo [ОШИБКА] Не удалось установить .NET Runtime (код ошибки: %errorLevel%)
    echo.
    echo Попробуйте установить вручную:
    echo https://dotnet.microsoft.com/download/dotnet/8.0
    echo.
    echo Или поместите файл dotnet-desktop-runtime-8.0.x64.exe в папку с этим скриптом
    echo и запустите скрипт снова.
    echo.
    pause
    exit /b 1
) else (
    echo [✓] .NET Runtime установлен успешно
)

echo.

:install_app
:: Установка приложения
echo [3/3] Установка ExSort...
echo.

:: Определяем папку установки
set "INSTALL_DIR=%ProgramFiles%\ExSort"
set "SOURCE_DIR=%~dp0bin\Release\net8.0-windows"

:: Проверяем наличие файлов приложения
if not exist "%SOURCE_DIR%\ExSort.exe" (
    echo [ОШИБКА] Файлы приложения не найдены!
    echo Ожидаемая папка: %SOURCE_DIR%
    echo.
    echo Сначала скомпилируйте проект в режиме Release.
    echo.
    pause
    exit /b 1
)

:: Создаем папку установки
if not exist "%INSTALL_DIR%" mkdir "%INSTALL_DIR%"

:: Копируем файлы
echo Копирование файлов...
xcopy /Y /E /I /Q "%SOURCE_DIR%\*" "%INSTALL_DIR%\" >nul

if %errorLevel% neq 0 (
    echo [ОШИБКА] Не удалось скопировать файлы
    pause
    exit /b 1
)

:: Создаем ярлык в меню Пуск
echo Создание ярлыков...
set "START_MENU=%ProgramData%\Microsoft\Windows\Start Menu\Programs\ExSort"
if not exist "%START_MENU%" mkdir "%START_MENU%"

powershell -Command "$WshShell = New-Object -ComObject WScript.Shell; $Shortcut = $WshShell.CreateShortcut('%START_MENU%\ExSort.lnk'); $Shortcut.TargetPath = '%INSTALL_DIR%\ExSort.exe'; $Shortcut.WorkingDirectory = '%INSTALL_DIR%'; $Shortcut.Save()"

:: Создаем ярлык на рабочем столе (опционально)
set /p CREATE_DESKTOP="Создать ярлык на рабочем столе? (Y/N): "
if /i "%CREATE_DESKTOP%"=="Y" (
    set "DESKTOP=%PUBLIC%\Desktop"
    powershell -Command "$WshShell = New-Object -ComObject WScript.Shell; $Shortcut = $WshShell.CreateShortcut('%DESKTOP%\ExSort.lnk'); $Shortcut.TargetPath = '%INSTALL_DIR%\ExSort.exe'; $Shortcut.WorkingDirectory = '%INSTALL_DIR%'; $Shortcut.Save()"
    echo [✓] Ярлык на рабочем столе создан
)

echo.
echo ========================================
echo    Установка завершена!
echo ========================================
echo.
echo Приложение установлено в: %INSTALL_DIR%
echo.

set /p RUN_NOW="Запустить ExSort сейчас? (Y/N): "
if /i "%RUN_NOW%"=="Y" (
    start "" "%INSTALL_DIR%\ExSort.exe"
)

echo.
echo Готово!
pause

