param(
    [string]$VersionOverride = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$versionFile = Join-Path $repoRoot "VERSION"
if (-not [string]::IsNullOrWhiteSpace($VersionOverride)) {
    $ver = $VersionOverride.Trim().TrimStart('v','V')
} elseif (Test-Path $versionFile) {
    $ver = (Get-Content $versionFile -Raw).Trim().TrimStart('v','V')
} else {
    throw "VERSION file not found at $versionFile"
}

Write-Host "=== Building IranClock&DesktopWidget v$ver ===" -ForegroundColor Cyan

$releaseDir = Join-Path $repoRoot ("release\v" + $ver)
$payloadDir = Join-Path $releaseDir "payload"
$resDir = Join-Path $repoRoot "Installer\Resources"
$payloadZip = Join-Path $resDir "payload.zip"
$portableZip = Join-Path $releaseDir ("IranClockDesktopWidget-Portable-v" + $ver + ".zip")
$setupGeneric = Join-Path $releaseDir "IranClockDesktopWidgetSetup.exe"
$setupVersioned = Join-Path $releaseDir ("IranClockDesktopWidgetSetup-v" + $ver + ".exe")
$sumsFile = Join-Path $releaseDir "SHA256SUMS.txt"

if (Test-Path $releaseDir) { Remove-Item $releaseDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $payloadDir, $resDir | Out-Null

# 1. Publish main WPF application
& dotnet publish (Join-Path $repoRoot "TehranWidget.csproj") -c Release -p:DebugType=none -o $payloadDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# 2. Package payload.zip and portable zip
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Compress-Archive -Path (Join-Path $payloadDir "*") -DestinationPath $payloadZip -CompressionLevel Optimal
Copy-Item $payloadZip $portableZip -Force

# 3. Compile single-file Obsidian Glass Installer with embedded payload.zip
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw ".NET Framework 4.x csc.exe not found at $csc"
}

$asmInfoPath = Join-Path $resDir "InstallerVersionInfo.cs"
@"
using System.Reflection;
[assembly: AssemblyTitle("IranClock&DesktopWidget Setup")]
[assembly: AssemblyProduct("IranClock&DesktopWidget")]
[assembly: AssemblyCompany("morezaGeek")]
[assembly: AssemblyVersion("$ver.0")]
[assembly: AssemblyFileVersion("$ver.0")]
[assembly: AssemblyInformationalVersion("$ver")]
"@ | Set-Content -Path $asmInfoPath -Encoding UTF8

$fwDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$icoPath = Join-Path $repoRoot "Assets\app.ico"
$setupSrc = Join-Path $repoRoot "Installer\SetupApp.cs"

& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
    "/win32icon:$icoPath" `
    "/out:$setupGeneric" `
    "/resource:$payloadZip,IranClockDesktopWidget.payload.zip" `
    "/r:$fwDir\System.Windows.Forms.dll" `
    "/r:$fwDir\System.Drawing.dll" `
    "/r:$fwDir\System.IO.Compression.dll" `
    "/r:$fwDir\System.IO.Compression.FileSystem.dll" `
    $setupSrc $asmInfoPath

if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed." }

Copy-Item $setupGeneric $setupVersioned -Force

# Clean temporary build artifacts inside Installer\Resources
Remove-Item $asmInfoPath, $payloadZip -Force -ErrorAction SilentlyContinue

# 4. Generate SHA256SUMS.txt
$hashLines = @()
foreach ($artifact in @($setupGeneric, $setupVersioned, $portableZip)) {
    $h = (Get-FileHash -Path $artifact -Algorithm SHA256).Hash.ToLowerInvariant()
    $name = Split-Path -Leaf $artifact
    $hashLines += "$h  $name"
}
$hashLines | Set-Content -Path $sumsFile -Encoding ASCII

Write-Host "=== Release artifacts ready in $releaseDir ===" -ForegroundColor Green
Get-ChildItem $releaseDir -File | Select-Object Name, Length | Format-Table -AutoSize
