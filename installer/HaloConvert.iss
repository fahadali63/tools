; HaloConvert for Windows. Built by CI with Inno Setup 6:
;   iscc /DAppVersion=0.1.0 /DSourceDir=..\publish\win-x64 installer\HaloConvert.iss
; Installs for the current user (no admin prompt), adds Start menu and "Convert with HaloConvert" in Explorer,
; and can download the optional engines on first launch.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif

[Setup]
AppId={{6A1C2E4B-9E5F-4C51-9B7A-3F0C9D6E8A21}
AppName=HaloConvert
AppVersion={#AppVersion}
AppVerName=HaloConvert {#AppVersion}
AppPublisher=HaloConvert
DefaultDirName={localappdata}\Programs\HaloConvert
DefaultGroupName=HaloConvert
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=HaloConvert-{#AppVersion}-Setup
SetupIconFile=..\src\HaloConvert.Desktop\HaloConvert.ico
UninstallDisplayIcon={app}\HaloConvert.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesAssociations=yes

[Tasks]
Name: "engines"; Description: "Download the optional engines on first launch (FFmpeg, Pandoc, LibreOffice, Tesseract)"; GroupDescription: "Engines:"
Name: "contextmenu"; Description: "Add ""Convert with HaloConvert"" to Explorer's right-click menu"; GroupDescription: "Explorer:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\HaloConvert"; Filename: "{app}\HaloConvert.exe"
Name: "{group}\Uninstall HaloConvert"; Filename: "{uninstallexe}"
Name: "{autodesktop}\HaloConvert"; Filename: "{app}\HaloConvert.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\*\shell\HaloConvert"; ValueType: string; ValueName: ""; ValueData: "Convert with HaloConvert"; Tasks: contextmenu; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\*\shell\HaloConvert"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\HaloConvert.exe"",0"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\HaloConvert"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\HaloConvert\command"; ValueType: string; ValueName: ""; ValueData: """{app}\HaloConvert.exe"" ""%1"""; Tasks: contextmenu

[Run]
Filename: "{app}\HaloConvert.exe"; Description: "{cm:LaunchProgram,HaloConvert}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) then
  begin
    if WizardIsTaskSelected('engines') then
      SaveStringToFile(ExpandConstant('{app}\engines-on-first-run.txt'), 'ffmpeg' + #13#10 + 'pandoc' + #13#10 + 'libreoffice' + #13#10 + 'tesseract' + #13#10, False)
    else
      DeleteFile(ExpandConstant('{app}\engines-on-first-run.txt'));
  end;
end;
