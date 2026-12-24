$failed = 0
function Check($name, $pass) { if ($pass) { "ok   $name" } else { "FAIL $name"; $script:failed++ } }
$app = "$env:LOCALAPPDATA\Programs\Recast"
Check 'app is running before' ([bool](Get-Process Recast -ErrorAction SilentlyContinue))
Start-Process "$app\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
for ($i = 0; $i -lt 30 -and (Test-Path $app); $i++) { Start-Sleep 1 }
Check 'app was closed' (-not (Get-Process Recast -ErrorAction SilentlyContinue))
Check 'app folder is gone' (-not (Test-Path $app))
if (Test-Path $app) { Get-ChildItem $app -Recurse | Select-Object -First 20 -ExpandProperty FullName }
Check 'Start menu entry is gone' (-not (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Recast.lnk"))
Check 'right-click entry is gone' (-not (Test-Path -LiteralPath 'Registry::HKEY_CURRENT_USER\Software\Classes\*\shell\Recast'))
Check 'folder right-click entry is gone' (-not (Test-Path 'Registry::HKEY_CURRENT_USER\Software\Classes\Directory\shell\Recast'))
Check 'browser data is gone' (-not (Test-Path "$env:LOCALAPPDATA\Recast"))
Check 'Installed apps entry is gone' (-not (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6A1C2E4B-9E5F-4C51-9B7A-3F0C9D6E8A21}_is1'))
if ($failed) { exit 1 }
