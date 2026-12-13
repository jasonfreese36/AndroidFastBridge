$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $scriptDir "src"
$outExe = Join-Path $scriptDir "AndroidFastBridge.exe"
$manifest = Join-Path $scriptDir "app.manifest"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | ForEach-Object { $_.FullName }
if (-not $csFiles -or $csFiles.Count -eq 0) {
    throw "No .cs files found in $srcDir"
}

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/warn:4",
    "/utf8output",
    "/win32manifest:$manifest",
    "/out:$outExe",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Web.Extensions.dll",
    "/r:Microsoft.VisualBasic.dll"
) + $csFiles

Write-Host "Compiling $($csFiles.Count) source files into $outExe ..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Host ("Build succeeded: {0} ({1:N0} bytes)" -f $info.FullName, $info.Length)
