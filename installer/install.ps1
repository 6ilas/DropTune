# Installs DropTune for all users: Program Files, Start menu + desktop shortcuts,
# and an entry in Settings > Apps > Installed apps so it can be uninstalled normally.
# Run as administrator:  powershell -ExecutionPolicy Bypass -File installer\install.ps1
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\publish\DropTune.exe'),
    [string]$Desktop = [Environment]::GetFolderPath('Desktop')
)
$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this installer as administrator.'
}
if (-not (Test-Path $Source)) { throw "Build output not found: $Source (run dotnet publish first)." }

$installDir = Join-Path $env:ProgramFiles 'DropTune'
$exe = Join-Path $installDir 'DropTune.exe'
$startMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\DropTune.lnk'
$desktopLink = Join-Path $Desktop 'DropTune.lnk'
$uninstallKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DropTune'

# Close a running copy so the exe can be replaced.
Get-Process DropTune -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force

New-Item -ItemType Directory -Force $installDir | Out-Null
Copy-Item $Source $exe -Force
Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') (Join-Path $installDir 'uninstall.ps1') -Force

$shell = New-Object -ComObject WScript.Shell
foreach ($link in @($startMenu, $desktopLink)) {
    $s = $shell.CreateShortcut($link)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $installDir
    $s.IconLocation = "$exe,0"
    $s.Description = 'DropTune - Fortnite PC Tweaker'
    $s.Save()
}

$version = (Get-Item $exe).VersionInfo.ProductVersion -replace '\+.*$', ''
New-Item -Force $uninstallKey | Out-Null
$values = @{
    DisplayName     = 'DropTune'
    DisplayVersion  = $version
    Publisher       = 'DropTune'
    DisplayIcon     = "$exe,0"
    InstallLocation = $installDir
    UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$installDir\uninstall.ps1`" -Desktop `"$Desktop`""
}
foreach ($name in $values.Keys) { Set-ItemProperty $uninstallKey -Name $name -Value $values[$name] }
Set-ItemProperty $uninstallKey -Name NoModify -Value 1 -Type DWord
Set-ItemProperty $uninstallKey -Name NoRepair -Value 1 -Type DWord
Set-ItemProperty $uninstallKey -Name EstimatedSize -Value ([int]((Get-Item $exe).Length / 1KB)) -Type DWord

"Installed DropTune $version to $installDir"
