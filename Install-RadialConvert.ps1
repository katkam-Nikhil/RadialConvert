$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$BuiltExe = Join-Path $Root "dist\RadialConvert.exe"
if (-not (Test-Path $BuiltExe)) {
    & (Join-Path $Root "build.ps1")
}

# Stop running instance if active
Get-Process -Name "RadialConvert" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$InstallDir = Join-Path $env:LOCALAPPDATA "RadialConvert"
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
$InstalledExe = Join-Path $InstallDir "RadialConvert.exe"
Copy-Item -Path $BuiltExe -Destination $InstalledExe -Force

# 1. Register File Explorer right-click menu (current user, no admin required)
$FileShell = "HKCU:\Software\Classes\*\shell\RadialConvert"
New-Item -Path "$FileShell\command" -Force | Out-Null
Set-ItemProperty -Path $FileShell -Name "(default)" -Value "Convert with RadialConvert"
Set-ItemProperty -Path $FileShell -Name "Icon" -Value "$InstalledExe,0"
Set-ItemProperty -Path "$FileShell\command" -Name "(default)" -Value "`"$InstalledExe`" --file `"%1`""

$DirShell = "HKCU:\Software\Classes\Directory\shell\RadialConvert"
New-Item -Path "$DirShell\command" -Force | Out-Null
Set-ItemProperty -Path $DirShell -Name "(default)" -Value "Convert with RadialConvert"
Set-ItemProperty -Path $DirShell -Name "Icon" -Value "$InstalledExe,0"
Set-ItemProperty -Path "$DirShell\command" -Name "(default)" -Value "`"$InstalledExe`" --file `"%1`""

# 2. Enable automatic startup with Windows
$RunKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Set-ItemProperty -Path $RunKey -Name "RadialConvert" -Value "`"$InstalledExe`" --tray"

# 3. Create Start Menu and Desktop shortcuts
$WshShell = New-Object -ComObject WScript.Shell
$StartMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$Desktop = [Environment]::GetFolderPath("Desktop")

foreach ($ShortcutPath in @(
    (Join-Path $StartMenu "RadialConvert.lnk"),
    (Join-Path $Desktop "RadialConvert.lnk")
)) {
    $Shortcut = $WshShell.CreateShortcut($ShortcutPath)
    $Shortcut.TargetPath = $InstalledExe
    $Shortcut.WorkingDirectory = $InstallDir
    $Shortcut.IconLocation = "$InstalledExe,0"
    $Shortcut.Description = "Radial File Converter for Windows File Explorer"
    $Shortcut.Save()
}

# 4. Launch via Windows Explorer so it persists independently in the user tray session
Start-Process -FilePath "explorer.exe" -ArgumentList "`"$InstalledExe`""
Start-Sleep -Seconds 2

$Proc = Get-Process -Name "RadialConvert" -ErrorAction SilentlyContinue
if ($Proc) {
    Write-Host "Installed and running persistently: $InstalledExe (PID: $($Proc.Id))"
} else {
    Write-Host "Installed at $InstalledExe (shortcuts, Explorer menu, and Windows startup configured)."
}
