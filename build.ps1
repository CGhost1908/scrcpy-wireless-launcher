$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$outExe = Join-Path $PSScriptRoot "NothingPhoneLauncher.exe"
$srcCs  = Join-Path $PSScriptRoot "NothingPhoneLauncher.cs"
$ico    = Join-Path $PSScriptRoot "nothing-phone-1.ico"

$args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/out:$outExe"
)
if (Test-Path $ico) {
    $args += "/win32icon:$ico"
}
$args += $srcCs

& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built: $outExe" -ForegroundColor Green
