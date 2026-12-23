# Run in Windows PowerShell. Use -Destination to preview outside the desktop.
param([string]$Destination = [Environment]::GetFolderPath('DesktopDirectory'))
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'CodexWatcher.exe'
if (!(Test-Path -LiteralPath $exe)) { $exe = Join-Path $PSScriptRoot 'bin\CodexWatcher.exe' }
if (!(Test-Path -LiteralPath $exe)) { throw 'Build CodexWatcher.exe first.' }
$homeDir = Split-Path -Parent $exe
$link = Join-Path $Destination 'Codex + Skydive.lnk'
if (Test-Path -LiteralPath $link) { throw "Shortcut already exists: $link" }
$package = Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1
if (!$package) { throw 'OpenAI.Codex MSIX package not found.' }
$icon = Join-Path $package.InstallLocation 'app\resources\icon-chatgpt.ico'
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $homeDir
if (Test-Path -LiteralPath $icon) {
    $localIcon = Join-Path $homeDir 'CodexWatcher.local.ico'
    Copy-Item -LiteralPath $icon -Destination $localIcon
    $shortcut.IconLocation = "$localIcon,0"
}
$shortcut.Save()
Write-Output $link
