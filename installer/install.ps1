$ErrorActionPreference = "Stop"

$repo = "siranjeevan/Twofold-Windows-"
$apiUrl = "https://api.github.com/repos/$repo/releases/latest"

Write-Host "Fetching latest Twofold Windows Edition release..." -ForegroundColor Cyan
$headers = @{ "User-Agent" = "Twofold-Installer" }
$release = Invoke-RestMethod -Uri $apiUrl -Headers $headers

$exeAsset = $release.assets | Where-Object { $_.name -like "Twofold-Setup-*-x64.exe" } | Select-Object -First 1
if (-not $exeAsset) {
    throw "No Twofold-Setup-*-x64.exe asset found in latest release ($($release.tag_name))."
}

$shaAsset = $release.assets | Where-Object { $_.name -eq "$($exeAsset.name).sha256" } | Select-Object -First 1

$tempDir = Join-Path $env:TEMP "TwofoldInstall"
New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
$exePath = Join-Path $tempDir $exeAsset.name

Write-Host "Downloading $($exeAsset.name) ($($release.tag_name))..." -ForegroundColor Cyan
Invoke-WebRequest -Uri $exeAsset.browser_download_url -OutFile $exePath -UseBasicParsing

if ($shaAsset) {
    $shaPath = Join-Path $tempDir $shaAsset.name
    Invoke-WebRequest -Uri $shaAsset.browser_download_url -OutFile $shaPath -UseBasicParsing
    $expected = ((Get-Content $shaPath -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
    $actual = (Get-FileHash -Path $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($expected -ne $actual) {
        Remove-Item $exePath -Force -ErrorAction SilentlyContinue
        throw "SHA-256 verification failed! Expected $expected, got $actual."
    }
    Write-Host "SHA-256 verified: $actual" -ForegroundColor Green
}

Get-Process Twofold -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

Write-Host "Installing Twofold Authenticator..." -ForegroundColor Cyan
Start-Process -FilePath $exePath -ArgumentList "/SILENT" -Wait

Write-Host "Twofold Authenticator installed successfully!" -ForegroundColor Green
