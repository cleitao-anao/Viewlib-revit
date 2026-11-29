#define MyAppName "ViewLIB"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppPublisher "ViewLIB"
#define MyAppURL "https://github.com/cleitao-anao/Viewlib-revit"
#define MyAppExeName "ViewLIB.exe"
#define MyAppId "{8F0B86F7-41DB-43EA-8C45-A672DAF49DBE}"

[Setup]
AppId={{#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
OutputBaseFilename=ViewLIB-Setup-{#MyAppVersion}
OutputDir=Output
SetupIconFile=..\ViewLIB\Resources\viewlib.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableReadyPage=yes
DisableFinishedPage=yes

[Languages]
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "publish\ViewLIB\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "publish\ViewLIB.RevitAddin\*"; DestDir: "{app}\RevitAddin"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Code]
const
  AddinContent1 = '<?xml version="1.0" encoding="utf-8"?>' + #13#10 + '<RevitAddIns>' + #13#10 + '  <AddIn Type="Application">' + #13#10 + '    <Name>ViewLIB Exporter</Name>' + #13#10 + '    <Assembly>';
  AddinContent2 = '\RevitAddin\ViewLIB.RevitAddin.dll</Assembly>' + #13#10 + '    <AddInId>8F0B86F7-41DB-43EA-8C45-A672DAF49DBE</AddInId>' + #13#10 + '    <FullClassName>ViewLIB.RevitAddin.App</FullClassName>' + #13#10 + '    <VendorId>ViewLIB</VendorId>' + #13#10 + '    <VendorDescription>ViewLIB - Visualizador de Componentes</VendorDescription>' + #13#10 + '  </AddIn>' + #13#10 + '</RevitAddIns>';

function GetAddinContent(AppPath: string): string;
begin
  Result := AddinContent1 + AppPath + AddinContent2;
end;

procedure CreateAddinFile(RevitYear: string);
var
  AddinDir: string;
  AddinPath: string;
  Content: string;
begin
  AddinDir := ExpandConstant('{userappdata}\Autodesk\Revit\Addins\') + RevitYear;
  if DirExists(AddinDir) then
  begin
    AddinPath := AddinDir + '\ViewLIB.addin';
    Content := GetAddinContent(ExpandConstant('{app}'));
    SaveStringToFile(AddinPath, Content, False);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    CreateAddinFile('2024');
    CreateAddinFile('2025');
    CreateAddinFile('2026');
    CreateAddinFile('2027');
  end;
end;

procedure DeleteAddinFile(RevitYear: string);
var
  AddinPath: string;
begin
  AddinPath := ExpandConstant('{userappdata}\Autodesk\Revit\Addins\') + RevitYear + '\ViewLIB.addin';
  if FileExists(AddinPath) then
  begin
    DeleteFile(AddinPath);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    DeleteAddinFile('2024');
    DeleteAddinFile('2025');
    DeleteAddinFile('2026');
    DeleteAddinFile('2027');
  end;
end;
