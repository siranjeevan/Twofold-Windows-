# Installing & Uninstalling Twofold (Windows Edition)

## System Requirements
- **Operating System:** Windows 11 (version 22H2 or later recommended; minimum Windows 10 version 19041)
- **Architecture:** x64 (or ARM64)
- **Optional:** Windows Hello (PIN, fingerprint, or facial recognition) for application unlock

---

## Option 1: Installing from MSIX Package

1. Download `Twofold.Windows_<version>_x64.msix` and its `.msix.sha256` checksum file from the GitHub Releases page.
2. **Verify the SHA-256 checksum** in PowerShell:
   ```powershell
   Get-FileHash .\Twofold.Windows_1.0.0.0_x64.msix -Algorithm SHA256
   Get-Content .\Twofold.Windows_1.0.0.0_x64.msix.sha256
   ```
   Confirm the hashes match before proceeding.
3. **Signed vs. Unsigned Packages:**
   - If the release was built with a trusted code-signing certificate, double-click the `.msix` file and click **Install**.
   - If the release is **unsigned** (for example, a local or CI build without signing credentials), Windows will not trust it by default. You can either sign it with your own trusted certificate or run the unpackaged build directly from source. Never bypass Windows SmartScreen or install untrusted certificates from unknown sources.

---

## Option 2: Building & Running from Source

Requires the **.NET 10 SDK** (`10.0.x`) on Windows:

```powershell
cd Twofold.Windows
dotnet test Twofold.Windows.slnx
dotnet run --project src/Twofold.App/Twofold.App.csproj -p:Platform=x64
```

To build an MSIX package locally:
```powershell
./installer/build-msix.ps1 -Platform x64 -Configuration Release
```
Pass `-CertPath` and `-CertPassword` to sign the package with your code-signing certificate.

---

## Uninstallation

### MSIX Package
1. Open **Settings → Apps → Installed apps**.
2. Search for **Twofold Authenticator**.
3. Click the **⋯** menu and select **Uninstall**.

### Removing Local Vault Data (Optional)
Uninstalling the application binary does not automatically delete your local 2FA vault so you do not accidentally lose access to your accounts. If you wish to permanently remove all local data after backing up:
```powershell
Remove-Item "$env:LOCALAPPDATA\Twofold" -Recurse -Force
```
If you enabled **Launch at Windows login** in an unpackaged build, also remove the Run registry entry:
```powershell
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "Twofold" -ErrorAction SilentlyContinue
```
