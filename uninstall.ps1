$ErrorActionPreference = "SilentlyContinue"

Write-Host "Stopping running processes..." -ForegroundColor Cyan
Stop-Process -Name ScrcpyLauncher, NothingPhoneLauncher, scrcpy, adb -Force
Start-Sleep -Milliseconds 400

$installDir = Join-Path $env:LOCALAPPDATA "Programs\scrcpy"
if (Test-Path $installDir) {
    Write-Host "Removing $installDir..." -ForegroundColor Cyan
    Remove-Item $installDir -Recurse -Force
}

$smDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$targets = @()
if (Test-Path $smDir) {
    $targets += Get-ChildItem $smDir -Filter "*.lnk" | Where-Object { $_.Name -match 'scrcpy|Nothing Phone' }
    $startupDir = Join-Path $smDir "Startup"
    if (Test-Path $startupDir) {
        $targets += Get-ChildItem $startupDir -Filter "*.lnk" | Where-Object { $_.Name -match 'scrcpy|Nothing Phone' }
        $targets += Get-ChildItem $startupDir -Filter "*.vbs" | Where-Object { $_.Name -match 'scrcpy' }
    }
}

foreach ($item in $targets) {
    Remove-Item $item.FullName -Force
}

Write-Host "Uninstalled scrcpy Wireless Launcher cleanly." -ForegroundColor Green
