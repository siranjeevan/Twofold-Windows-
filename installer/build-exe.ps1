param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { "dotnet" } else { "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
$root = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $root "src\Twofold.App\Twofold.App.csproj"
$publishDir = Join-Path $PSScriptRoot "publish-x64"
$issPath = Join-Path $PSScriptRoot "Twofold.iss"

$isccCandidates = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) }

if (-not $isccCandidates) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install via: winget install JRSoftware.InnoSetup --scope user"
}
$iscc = @($isccCandidates)[0]

Write-Host "Publishing self-contained win-x64 build..."
& $dotnet publish $appProj `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:Platform=x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Host "Building .exe installer with Inno Setup ($iscc)..."
& $iscc $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed with exit code $LASTEXITCODE"
}

$exeFile = Get-ChildItem -Path (Join-Path $PSScriptRoot "output") -Filter "Twofold-Setup-*-x64.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($exeFile) {
    $hash = (Get-FileHash -Path $exeFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($exeFile.Name)" | Out-File -FilePath "$($exeFile.FullName).sha256" -Encoding ascii
    Write-Host "Installer: $($exeFile.FullName)"
    Write-Host "SHA-256:   $hash"
}
