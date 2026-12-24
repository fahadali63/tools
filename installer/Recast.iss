; Recast for Windows. Built by CI with Inno Setup 6:
;   iscc /DAppVersion=1.0.0 /DSourceDir=..\publish\win-x64 installer\Recast.iss
; Installs for the current user (no admin prompt), adds "Convert with Recast" to Explorer, replaces HaloConvert (the
; app's old name) and can download the optional engines on first launch.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif

[Setup]
; The same id as HaloConvert had, so Windows sees one app.
AppId={{6A1C2E4B-9E5F-4C51-9B7A-3F0C9D6E8A21}
AppName=Recast
AppVersion={#AppVersion}
AppVerName=Recast {#AppVersion}
AppPublisher=Recast
DefaultDirName={localappdata}\Programs\Recast
UsePreviousAppDir=no
UsePreviousGroup=no
UsePreviousTasks=yes
DefaultGroupName=Recast
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=Recast-{#AppVersion}-Setup
SetupIconFile=..\src\Recast.Windows\Recast.ico
UninstallDisplayIcon={app}\Recast.exe
UninstallDisplayName=Recast
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
WizardSmallImageFile=..\brand\icon-64.png,..\brand\icon-128.png
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
ChangesAssociations=yes
CloseApplications=no

[Tasks]
Name: "contextmenu"; Description: "Add ""Convert with Recast"" to Explorer's right-click menu"; GroupDescription: "Explorer:"
Name: "engines"; Description: "Download the optional engines on first launch (FFmpeg, Pandoc, LibreOffice, Tesseract)"; GroupDescription: "Engines:"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
Type: filesandordirs; Name: "{app}\web"
Type: filesandordirs; Name: "{localappdata}\Programs\HaloConvert"
Type: filesandordirs; Name: "{userprograms}\HaloConvert"
Type: files; Name: "{userdesktop}\HaloConvert.lnk"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Recast"; Filename: "{app}\Recast.exe"
Name: "{userdesktop}\Recast"; Filename: "{app}\Recast.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\*\shell\HaloConvert"; Flags: deletekey
Root: HKCU; Subkey: "Software\Classes\*\shell\Recast"; ValueType: string; ValueName: ""; ValueData: "Convert with Recast"; Tasks: contextmenu; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\*\shell\Recast"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\Recast.exe"",0"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\Recast"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\Recast\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Recast.exe"" ""%1"""; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\Recast"; ValueType: string; ValueName: ""; ValueData: "Convert with Recast"; Tasks: contextmenu; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Directory\shell\Recast"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\Recast.exe"",0"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\Recast\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Recast.exe"" ""%1"""; Tasks: contextmenu

[Run]
Filename: "{app}\Recast.exe"; Description: "{cm:LaunchProgram,Recast}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Recast.exe"; Parameters: "--quit"; RunOnceId: "Quit"; Flags: runhidden

[UninstallDelete]
Type: files; Name: "{app}\engines-on-first-run.txt"
Type: filesandordirs; Name: "{localappdata}\Recast"
Type: dirifempty; Name: "{app}"

[Code]
const
  WebViewClient = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebViewSetup = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';

function HasWebView: Boolean;
var
  Version: String;
begin
  Result := (RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\' + WebViewClient, 'pv', Version) or
             RegQueryStringValue(HKLM, 'SOFTWARE\' + WebViewClient, 'pv', Version) or
             RegQueryStringValue(HKCU, 'Software\' + WebViewClient, 'pv', Version))
            and (Version <> '') and (Version <> '0.0.0.0');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\Recast.exe')) then
  begin
    Exec(ExpandConstant('{app}\Recast.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
    Exec('taskkill.exe', '/f /im Recast.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
  if DirExists(ExpandConstant('{localappdata}\Programs\HaloConvert')) then
    Exec('taskkill.exe', '/f /im HaloConvert.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);

  // Windows 11 and current Windows 10 have WebView2; older PCs get it here, from Microsoft.
  if not HasWebView then
  try
    DownloadTemporaryFile(WebViewSetup, 'WebView2Setup.exe', '', nil);
    Exec(ExpandConstant('{tmp}\WebView2Setup.exe'), '/silent /install', '', SW_SHOW, ewWaitUntilTerminated, Code);
    if not HasWebView then
      Result := 'Recast needs the Microsoft Edge WebView2 Runtime, and it could not be installed. Install it from microsoft.com and run this again.';
  except
    Result := 'Recast needs the Microsoft Edge WebView2 Runtime. Connect to the internet and run this again.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('engines') then
      SaveStringToFile(ExpandConstant('{app}\engines-on-first-run.txt'), 'ffmpeg' + #13#10 + 'pandoc' + #13#10 + 'libreoffice' + #13#10 + 'tesseract' + #13#10, False)
    else
      DeleteFile(ExpandConstant('{app}\engines-on-first-run.txt'));
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
    Sleep(1200);
  if Step = usPostUninstall then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Recast');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\*\shell\Recast');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\shell\Recast');
    if (not UninstallSilent) and DirExists(ExpandConstant('{userappdata}\Tools')) then
      if MsgBox('Also remove the downloaded engines, the watched folders and the settings?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{userappdata}\Tools'), True, True, True);
  end;
end;
