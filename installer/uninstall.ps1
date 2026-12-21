# Removes DropTune's program files, shortcuts and Installed apps entry.
# Tweaks you applied stay as they are; revert them in DropTune first if you want them undone.
# DropTune's saved originals (%LOCALAPPDATA%\DropTune) are kept, so a reinstall can still revert.
param([string]$Desktop = [Environment]::GetFolderPath('Desktop'))
$ErrorActionPreference = 'Continue'

$installDir = Join-Path $env:ProgramFiles 'DropTune'
$exe = Join-Path $installDir 'DropTune.exe'

Get-Process DropTune -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Remove-Item (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\DropTune.lnk') -ErrorAction SilentlyContinue
Remove-Item (Join-Path $Desktop 'DropTune.lnk') -ErrorAction SilentlyContinue
Remove-Item 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DropTune' -Recurse -ErrorAction SilentlyContinue
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
