; Optional Inno Setup 6 script for Controller (CodeSpecter)
#define MyAppName "Controller"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "CodeSpecter"
#define MyAppURL "https://codespecters.com"
#define MyAppExeName "Controller.exe"

[Setup]
AppId={{8D6E4A7B-7438-4E05-9E41-8B88001A1F91}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\CodeSpecter\Controller
DefaultGroupName=CodeSpecter\Controller
OutputBaseFilename=Controller-Setup-1.0.0
SetupIconFile=..\src\NexusController.Desktop\Assets\Controller.ico
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest

[Files]
Source: "..\publish\Controller\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Controller"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Controller"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Controller"; Flags: nowait postinstall skipifsilent
