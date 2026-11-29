param(
    [string]$NewVersion = ""
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

if (-not [string]::IsNullOrWhiteSpace($NewVersion)) {
    $clean = $NewVersion.Trim().TrimStart('v','V')
    Set-Content -Path (Join-Path $repoRoot "VERSION") -Value $clean -Encoding ASCII
}

$ver = (Get-Content (Join-Path $repoRoot "VERSION") -Raw).Trim().TrimStart('v','V')
$tag = "v$ver"

powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "build-release.ps1") -VersionOverride $ver
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

git add -A
$pending = git status --porcelain
if ($pending) {
    git commit -m "chore: release $tag"
}
git push origin main

git tag -a $tag -m "Release $tag"
git push origin $tag

$relDir = Join-Path $repoRoot ("release\v" + $ver)
gh release create $tag `
    (Join-Path $relDir "IranClockDesktopWidgetSetup.exe") `
    (Join-Path $relDir ("IranClockDesktopWidgetSetup-v" + $ver + ".exe")) `
    (Join-Path $relDir ("IranClockDesktopWidget-Portable-v" + $ver + ".zip")) `
    (Join-Path $relDir "SHA256SUMS.txt") `
    --title "IranClock&DesktopWidget $tag" `
    --generate-notes

Write-Host "Published GitHub Release $tag successfully!" -ForegroundColor Green
