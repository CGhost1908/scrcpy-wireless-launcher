$ErrorActionPreference = "Stop"

$installDir = Join-Path $env:LOCALAPPDATA "Programs\scrcpy"
$repoRaw    = "https://raw.githubusercontent.com/CGhost1908/scrcpy-wireless-launcher/master"
$csc        = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $csc)) {
    throw ".NET Framework C# compiler not found at $csc"
}

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# 1. Download latest scrcpy for Windows if not already present
$scrcpyExe = Join-Path $installDir "scrcpy.exe"
$adbExe    = Join-Path $installDir "adb.exe"
if (-not (Test-Path $scrcpyExe) -or -not (Test-Path $adbExe)) {
    Write-Host "Downloading latest scrcpy..." -ForegroundColor Cyan
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/Genymobile/scrcpy/releases/latest" -Headers @{ "User-Agent" = "scrcpy-wireless-launcher" }
    $asset = $release.assets | Where-Object { $_.name -match "^scrcpy-win64-.*\.zip$" } | Select-Object -First 1
    if (-not $asset) {
        throw "Could not find scrcpy-win64 zip in latest release."
    }

    $zipPath = Join-Path $env:TEMP $asset.name
    $extDir  = Join-Path $env:TEMP "scrcpy-extract"
    if (Test-Path $extDir) { Remove-Item $extDir -Recurse -Force }

    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zipPath -UseBasicParsing
    Expand-Archive -Path $zipPath -DestinationPath $extDir -Force

    $inner = Get-ChildItem $extDir -Directory | Select-Object -First 1
    $srcRoot = if ($inner) { $inner.FullName } else { $extDir }
    Copy-Item "$srcRoot\*" $installDir -Recurse -Force

    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
    Remove-Item $extDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "scrcpy installed to $installDir" -ForegroundColor Green
} else {
    Write-Host "Found existing scrcpy in $installDir" -ForegroundColor DarkGray
}

# 2. Download launcher source and icon
Write-Host "Downloading scrcpy Wireless Launcher..." -ForegroundColor Cyan
$csPath  = Join-Path $installDir "ScrcpyLauncher.cs"
$icoPath = Join-Path $installDir "nothing-phone-1.ico"
$pngPath = Join-Path $installDir "icon.png"
$exePath = Join-Path $installDir "ScrcpyLauncher.exe"

Invoke-WebRequest -Uri "$repoRaw/ScrcpyLauncher.cs" -OutFile $csPath -UseBasicParsing
Invoke-WebRequest -Uri "$repoRaw/nothing-phone-1.ico" -OutFile $icoPath -UseBasicParsing
Invoke-WebRequest -Uri "$repoRaw/icon.png" -OutFile $pngPath -UseBasicParsing

# 3. Stop running instances if any, then compile
Get-Process ScrcpyLauncher, NothingPhoneLauncher -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250

Write-Host "Building ScrcpyLauncher.exe..." -ForegroundColor Cyan
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icoPath" "/out:$exePath" "$csPath"
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

# 4. Create Start Menu shortcuts
Write-Host "Creating Start Menu shortcuts..." -ForegroundColor Cyan
$smDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shell = New-Object -ComObject WScript.Shell

$sc1 = $shell.CreateShortcut((Join-Path $smDir "scrcpy Wireless.lnk"))
$sc1.TargetPath       = $exePath
$sc1.Arguments        = ""
$sc1.WorkingDirectory = $installDir
$sc1.IconLocation     = "$icoPath,0"
$sc1.Description      = "scrcpy Wireless Launcher"
$sc1.Save()

$sc2 = $shell.CreateShortcut((Join-Path $smDir "scrcpy Wireless Settings.lnk"))
$sc2.TargetPath       = $exePath
$sc2.Arguments        = "--ui"
$sc2.WorkingDirectory = $installDir
$sc2.IconLocation     = "$icoPath,0"
$sc2.Description      = "scrcpy Wireless Connection Settings"
$sc2.Save()

$sc3Menu = $shell.CreateShortcut((Join-Path $smDir "scrcpy Wireless Tray.lnk"))
$sc3Menu.TargetPath       = $exePath
$sc3Menu.Arguments        = "--tray"
$sc3Menu.WorkingDirectory = $installDir
$sc3Menu.IconLocation     = "$icoPath,0"
$sc3Menu.Description      = "scrcpy Wireless Tray Monitor"
$sc3Menu.Save()

$startupDir = Join-Path $smDir "Startup"
if (Test-Path $startupDir) {
    $sc3 = $shell.CreateShortcut((Join-Path $startupDir "scrcpy Wireless Tray.lnk"))
    $sc3.TargetPath       = $exePath
    $sc3.Arguments        = "--tray"
    $sc3.WorkingDirectory = $installDir
    $sc3.IconLocation     = "$icoPath,0"
    $sc3.Description      = "scrcpy Wireless Tray Monitor"
    $sc3.Save()
}

Start-Process $exePath -ArgumentList "--tray"

Write-Host ""
Write-Host "Done! Open 'scrcpy Wireless' from the Start Menu (tray icon is now running)." -ForegroundColor Green
