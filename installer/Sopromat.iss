; Установщик Sopromat для Windows (Inno Setup 6).
; Сборка: сначала программа одним файлом —
;   dotnet publish src/Sopromat.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
; затем — "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Sopromat.iss
; Результат: installer\Output\Sopromat-setup.exe. Версию можно задать: ISCC /DAppVersion=1.2.3 ...

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef ExeSource
  #define ExeSource "..\publish\Sopromat.exe"
#endif

[Setup]
AppId={{6E1C2A4B-5D3F-4B8E-9A71-0C2D3E4F5A61}
AppName=Sopromat
AppVersion={#AppVersion}
AppPublisher=Sopromat
AppComments=Расчёт стержневых систем, валов и деталей машин
DefaultDirName={autopf}\Sopromat
DefaultGroupName=Sopromat
DisableProgramGroupPage=yes
OutputBaseFilename=Sopromat-setup
SetupIconFile=..\src\Sopromat.App\Assets\sopromat.ico
UninstallDisplayIcon={app}\Sopromat.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Можно ставить без прав администратора — только для текущего пользователя.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ChangesAssociations=yes

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "openwith"; Description: "Добавить Sopromat в «Открыть с помощью» для файлов проектов (.json)"; GroupDescription: "Файлы:"

[Files]
Source: "{#ExeSource}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\examples\*"; DestDir: "{app}\examples"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Sopromat"; Filename: "{app}\Sopromat.exe"
Name: "{group}\Примеры"; Filename: "{app}\examples"
Name: "{group}\{cm:UninstallProgram,Sopromat}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Sopromat"; Filename: "{app}\Sopromat.exe"; Tasks: desktopicon

[Registry]
; Тип файла «Проект Sopromat» и пункт «Открыть с помощью» для .json — без перехвата всех JSON-файлов.
Root: HKA; Subkey: "Software\Classes\Sopromat.Project"; ValueType: string; ValueName: ""; ValueData: "Проект Sopromat"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\Sopromat.Project\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Sopromat.exe,0"; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\Sopromat.Project\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Sopromat.exe"" ""%1"""; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.json\OpenWithProgids"; ValueType: string; ValueName: "Sopromat.Project"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith

[Run]
Filename: "{app}\Sopromat.exe"; Description: "{cm:LaunchProgram,Sopromat}"; Flags: nowait postinstall skipifsilent
