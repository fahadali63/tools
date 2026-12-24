param([string]$Setup, [string]$Version)
$ErrorActionPreference = 'Stop'
$failed = 0
function Check($name, $pass) { if ($pass) { "ok   $name" } else { "FAIL $name"; $script:failed++ } }

# What the old app left on a PC.
$old = "$env:LOCALAPPDATA\Programs\HaloConvert"
New-Item -ItemType Directory -Force $old, "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\HaloConvert" | Out-Null
Set-Content "$old\HaloConvert.exe" 'old'
reg add 'HKCU\Software\Classes\*\shell\HaloConvert\command' /ve /d "$old\HaloConvert.exe" /f | Out-Null

$log = Join-Path $env:RUNNER_TEMP 'setup.log'
$p = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content $log | Select-Object -Last 40; throw "Setup ended with $($p.ExitCode)" }

$app = "$env:LOCALAPPDATA\Programs\Recast"
Check 'app is installed' (Test-Path "$app\Recast.exe")
Check 'version' ((Get-Item "$app\Recast.exe").VersionInfo.FileVersion -like "$Version*")
Check 'interface is installed' (Test-Path "$app\web\app\index.html")
Check 'page engines are installed' ((Get-ChildItem "$app\web\vendor" -Recurse -File | Measure-Object).Count -gt 3)
Check 'Start menu' (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Recast.lnk")
$command = (Get-ItemProperty -LiteralPath 'Registry::HKEY_CURRENT_USER\Software\Classes\*\shell\Recast\command').'(default)'
Check "right-click menu: $command" ($command -eq "`"$app\Recast.exe`" `"%1`"")
$entry = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6A1C2E4B-9E5F-4C51-9B7A-3F0C9D6E8A21}_is1'
Check "Installed apps shows $($entry.DisplayName) $($entry.DisplayVersion)" ($entry.DisplayName -eq 'Recast' -and $entry.DisplayVersion -eq $Version)
Check 'old app folder is gone' (-not (Test-Path $old))
Check 'old Start menu folder is gone' (-not (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\HaloConvert"))
Check 'old right-click entry is gone' (-not (Test-Path -LiteralPath 'Registry::HKEY_CURRENT_USER\Software\Classes\*\shell\HaloConvert'))
if ($failed) { exit 1 }
