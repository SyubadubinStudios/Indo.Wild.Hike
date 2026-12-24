; Inno Setup 6. Run it through:  python packaging/package.py win-x64
#ifndef Version
  #define Version "0.1.0"
#endif
#define Name "Indo Wild Hike"

[Setup]
AppId={{B7C2E1D4-5A93-4F0B-8E56-2D1F7A94C3E8}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=Syubadubin Studios
AppPublisherURL=https://github.com/SyubadubinStudios/Indo.Wild.Hike
AppCopyright=Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios
VersionInfoVersion={#Version}
DefaultDirName={autopf}\{#Name}
DefaultGroupName={#Name}
DisableProgramGroupPage=yes
; For the current user unless the player chooses otherwise, so no administrator is needed.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#Output}
OutputBaseFilename=IndoWildHike-{#Version}-windows-x64-setup
SetupIconFile=..\..\src\IndoWildHike.Desktop.WPF\app.ico
UninstallDisplayIcon={app}\IndoWildHike.exe
UninstallDisplayName={#Name}
LicenseFile=..\..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto

[Languages]
Name: "id"; MessagesFile: "compiler:Default.isl,Indonesian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
en.WebView=Downloading Microsoft WebView2, which draws the game...
id.WebView=Mengunduh Microsoft WebView2, yang menampilkan game...
en.WebViewFailed=Microsoft WebView2 could not be installed. The game needs it. Get it from https://developer.microsoft.com/microsoft-edge/webview2 and start the game again.
id.WebViewFailed=Microsoft WebView2 tidak bisa dipasang, padahal dibutuhkan game. Unduh dari https://developer.microsoft.com/microsoft-edge/webview2 lalu buka game lagi.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; An update must not leave files of the old version behind.
Type: filesandordirs; Name: "{app}\wwwroot"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#Name}"; Filename: "{app}\IndoWildHike.exe"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\IndoWildHike.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\IndoWildHike.exe"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; The browser cache goes. Saves and settings beside it stay.
Type: filesandordirs; Name: "{localappdata}\Syubadubin Studios\{#Name}\WebView2"

[Code]
const
  Client = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasWebView: Boolean;
var
  Found: String;
begin
  Result := (RegQueryStringValue(HKLM32, 'SOFTWARE\' + Client, 'pv', Found) or RegQueryStringValue(HKCU, 'Software\' + Client, 'pv', Found))
    and (Found <> '') and (Found <> '0.0.0.0');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Ready: Boolean;
begin
  { Windows 11 has WebView2. Some copies of Windows 10 do not. }
  if (CurStep <> ssPostInstall) or HasWebView then exit;
  WizardForm.StatusLabel.Caption := CustomMessage('WebView');
  Ready := False;
  try
    DownloadTemporaryFile('https://go.microsoft.com/fwlink/p/?LinkId=2124703', 'webview2.exe', '', nil);
    Ready := Exec(ExpandConstant('{tmp}\webview2.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, Code) and HasWebView;
  except
    Log(GetExceptionMessage);
  end;
  if not Ready then SuppressibleMsgBox(CustomMessage('WebViewFailed'), mbInformation, MB_OK, IDOK);
end;
