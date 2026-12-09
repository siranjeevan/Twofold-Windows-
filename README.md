# Twofold — Windows Edition

A native Windows 11 2FA authenticator built with **C# 14**, **.NET 10 LTS**, **WinUI 3**, and the **Windows App SDK**, ported from the original macOS [Twofold](https://github.com/siranjeevan/Twofold) repository.

## Features
- **TOTP (RFC 6238)** & **HOTP (RFC 4226)** with **SHA-1**, **SHA-256**, **SHA-512**, 6/7/8 digits, and configurable periods.
- **Base32 (RFC 4648)**, `otpauth://` URI parser, and **Google Authenticator** `otpauth-migration://offline?data=` protobuf batch import.
- **QR Image Import** (PNG, JPEG, BMP, WebP) with import preview and per-account status.
- **DPAPI + SQLite** split storage with restrictive NTFS ACLs and **AES-256-GCM** encrypted backups.
- **Optional Windows Hello** application lock.
- **System Tray & Compact Popup** for fast one-click OTP copying, single-instance enforcement, and launch at login.
- **Smart Clipboard Auto-Clear** that never overwrites newer clipboard contents.
- **Fluent Design UI** with Mica backdrop and System/Light/Dark themes.

## Project Structure
```
Twofold.Windows/
  src/
    Twofold.Core/            # Pure .NET 10 OTP engine, Base32, URI & protobuf parsers
    Twofold.Infrastructure/  # DPAPI, SQLite, AES-GCM backup, QR decoder, Hello, Clipboard, Startup
    Twofold.App/             # WinUI 3 Fluent UI, MVVM ViewModels, Tray & Single-Instance
  tests/
    Twofold.Core.Tests/      # RFC 4226, RFC 6238, RFC 4648, URI & Google migration tests
    Twofold.Security.Tests/  # DPAPI recovery, backup tamper/passphrase, clipboard, malformed QR
    Twofold.Integration.Tests/ # SQLite + DPAPI + HOTP + batch import + QR round-trip
  installer/                 # MSIX packaging & SHA-256 checksum script
  docs/                      # Installation & Security documentation
  .github/workflows/         # Automated CI tests, x64/ARM64 builds, and MSIX release
```

See [docs/INSTALLATION.md](docs/INSTALLATION.md) and [docs/SECURITY.md](docs/SECURITY.md) for details.
