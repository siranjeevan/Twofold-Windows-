param(
    [ValidateSet("x64", "ARM64")]
    [string]$Platform = "x64",
    [string]$Configuration = "Release",
    [string]$OutputDir = "$PSScriptRoot\output",
    [string]$CertPath = "",
    [string]$CertPassword = ""
)

$ErrorActionPreference = "Stop"
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { "dotnet" } else { "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
$appProj = Join-Path $PSScriptRoot "..\src\Twofold.App\Twofold.App.csproj"

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$signArgs = @()
if (-not [string]::IsNullOrWhiteSpace($CertPath)) {
    if (-not (Test-Path $CertPath)) {
        throw "Signing certificate not found: $CertPath"
    }
    $signArgs += "-p:AppxPackageSigningEnabled=true"
    $signArgs += "-p:PackageCertificateKeyFile=$CertPath"
    if (-not [string]::IsNullOrWhiteSpace($CertPassword)) {
        $signArgs += "-p:PackageCertificatePassword=$CertPassword"
    }
} else {
    Write-Warning "No signing certificate provided. Building an UNSIGNED MSIX package."
    $signArgs += "-p:AppxPackageSigningEnabled=false"
}

$rid = if ($Platform -eq "ARM64") { "win-arm64" } else { "win-x64" }

& $dotnet publish $appProj `
    -c $Configuration `
    -r $rid `
    -p:Platform=$Platform `
    -p:WindowsPackageType=MSIX `
    -p:GenerateAppxPackageOnBuild=true `
    -p:AppxPackageDir="$OutputDir\" `
    @signArgs

if ($LASTEXITCODE -ne 0) {
    throw "MSIX build failed with exit code $LASTEXITCODE"
}

$msixFiles = Get-ChildItem -Path $OutputDir -Recurse -Filter "*.msix"
foreach ($file in $msixFiles) {
    $hash = (Get-FileHash -Path $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($file.Name)" | Out-File -FilePath "$($file.FullName).sha256" -Encoding ascii
    Write-Host "Artifact: $($file.FullName)"
    Write-Host "SHA-256:  $hash"
}
