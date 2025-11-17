; Скрипт установщика для ExSort
; Требуется: Inno Setup 6 или выше (https://jrsoftware.org/isdl.php)
; Компиляция: Запустите Inno Setup Compiler и откройте этот файл

#define MyAppName "ExSort"
#define MyAppVersion "1.0"
#define MyAppPublisher "ExSort"
#define MyAppExeName "ExSort.exe"
#define MyAppId "{{A1B2C3D4-E5F6-7890-ABCD-123456789012}"

[Setup]
; Уникальный идентификатор приложения (сгенерируйте новый GUID)
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=
InfoBeforeFile=
OutputDir=Installer
OutputBaseFilename=ExSort-Setup
SetupIconFile=
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "quicklaunchicon"; Description: "{cm:CreateQuickLaunchIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked; OnlyBelowVersion: 0,6.1

[Files]
; Основные файлы приложения
; Путь должен быть относительно папки, где находится Setup.iss (то есть папка ExSort)
Source: "bin\Release\net8.0-windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Файлы конфигурации (не перезаписываются при обновлении, чтобы сохранить пользовательские настройки)
Source: "bin\Release\net8.0-windows\config.json"; DestDir: "{app}"; Flags: ignoreversion onlyifdoesntexist
Source: "bin\Release\net8.0-windows\users.json"; DestDir: "{app}"; Flags: ignoreversion onlyifdoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userappdata}\Microsoft\Internet Explorer\Quick Launch\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: quicklaunchicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
// Функция проверки наличия .NET 8.0 Desktop Runtime
function IsDotNetInstalled(): Boolean;
var
  Version: String;
begin
  Result := False;
  
  // Проверяем основное расположение
  if RegQueryStringValue(HKEY_LOCAL_MACHINE,
    'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost',
    'Version', Version) then
  begin
    // Проверяем, что версия начинается с 8.
    if (Length(Version) >= 1) and (Version[1] = '8') then
    begin
      Result := True;
      Exit;
    end;
  end;
  
  // Проверяем альтернативное расположение
  if RegQueryStringValue(HKEY_LOCAL_MACHINE,
    'SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedhost',
    'Version', Version) then
  begin
    if (Length(Version) >= 1) and (Version[1] = '8') then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

// Функция скачивания и установки .NET Runtime
function DownloadAndInstallDotNet(): Boolean;
var
  DotNetUrl: String;
  DotNetInstaller: String;
  ErrorCode: Integer;
  TempDir: String;
begin
  Result := False;
  
  // URL для скачивания .NET 8.0 Desktop Runtime x64
  // ВНИМАНИЕ: Замените на актуальный URL с официального сайта Microsoft
  DotNetUrl := 'https://download.visualstudio.microsoft.com/download/pr/81514289-c8b0-4c6b-9c3b-8c3c3c3c3c3c/dotnet-desktop-runtime-8.0.x64.exe';
  
  TempDir := ExpandConstant('{tmp}');
  DotNetInstaller := TempDir + '\dotnet-runtime.exe';
  
  // Скачиваем установщик .NET
  if not DownloadTemporaryFile(DotNetUrl, 'dotnet-runtime.exe', '', @OnDownloadProgress) then
  begin
    // Если не удалось скачать, предлагаем скачать вручную
    if MsgBox('.NET 8.0 Desktop Runtime не установлен и не удалось его скачать автоматически.' + #13#10 +
      'Приложение требует .NET 8.0 Desktop Runtime для работы.' + #13#10#13#10 +
      'Хотите открыть страницу загрузки для установки вручную?',
      mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open',
        'https://dotnet.microsoft.com/download/dotnet/8.0',
        '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    end;
    Result := False;
    Exit;
  end;
  
  // Устанавливаем .NET Runtime
  if Exec(DotNetInstaller, '/quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode) then
  begin
    if (ErrorCode = 0) or (ErrorCode = 3010) then
    begin
      Result := True;
    end
    else
    begin
      MsgBox('Ошибка при установке .NET Runtime. Код ошибки: ' + IntToStr(ErrorCode), mbError, MB_OK);
      Result := False;
    end;
  end
  else
  begin
    MsgBox('Не удалось запустить установщик .NET Runtime.', mbError, MB_OK);
    Result := False;
  end;
end;

// Обработчик прогресса загрузки
procedure OnDownloadProgress(const Url, Filename: String; const Progress, ProgressMax: Int64);
begin
  if ProgressMax <> 0 then
  begin
    // Можно добавить индикатор прогресса
  end;
end;

// Инициализация установки
function InitializeSetup(): Boolean;
begin
  Result := True;
  
  // Проверяем наличие .NET 8.0 Desktop Runtime
  if not IsDotNetInstalled() then
  begin
    if MsgBox('.NET 8.0 Desktop Runtime не установлен.' + #13#10 +
      'Приложение требует .NET 8.0 Desktop Runtime для работы.' + #13#10#13#10 +
      'Установить .NET 8.0 Desktop Runtime автоматически?' + #13#10 +
      '(Это может занять несколько минут и потребует перезагрузки компьютера)',
      mbConfirmation, MB_YESNO) = IDYES then
    begin
      Result := DownloadAndInstallDotNet();
      if Result then
      begin
        MsgBox('.NET 8.0 Desktop Runtime успешно установлен.' + #13#10 +
          'Установка приложения будет продолжена.', mbInformation, MB_OK);
      end;
    end
    else
    begin
      Result := False;
    end;
  end;
end;

