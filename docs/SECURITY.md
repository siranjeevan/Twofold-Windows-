# Twofold Windows Edition — Security Architecture

## 1. Separation of Secrets & Metadata
Twofold separates sensitive cryptographic key material from non-sensitive account metadata:
- **Secrets (`%LocalAppData%\Twofold\secrets\<secretRef>.bin`):** Each account's raw secret key bytes are encrypted individually using **Windows DPAPI** (`ProtectedData.Protect` with `DataProtectionScope.CurrentUser` and application-specific entropy). Raw secrets are never written to SQLite, JSON, or logs.
- **Metadata (`%LocalAppData%\Twofold\twofold.db`):** Issuer, label, algorithm, digit count, period, OTP type, HOTP counter, and timestamps are stored in SQLite with schema migrations.
- **File Permissions:** Both the data directory and individual files are configured with restrictive NTFS ACLs granting access only to the current Windows user SID and `SYSTEM`.

## 2. Failure Isolation & Recovery
- If a single DPAPI secret file is corrupted or unreadable (for example, after a Windows user profile migration without DPAPI key roaming), Twofold isolates the error to that specific account card and continues operating normally for all other accounts.
- Batch imports (Google Authenticator `otpauth-migration://` and `.twofold` restores) validate each entry independently so one malformed entry does not discard valid accounts.

## 3. Encrypted Backups
- Explicit exports use **AES-256-GCM** with a 12-byte random nonce and a 256-bit key derived from the user's passphrase via **PBKDF2-SHA256 (600,000 iterations)** and a 16-byte random salt.
- The backup passphrase is never stored or cached.

## 4. Clipboard Protection & Limitations
- When copying an OTP code, Twofold schedules an automatic clipboard clear after the configured delay (default: 30 seconds).
- Before clearing, Twofold inspects the current clipboard text; if the user copied different data in the meantime, Twofold **does not** overwrite or clear it.
- **Limitation:** Clearing the active Windows clipboard cannot guarantee that a copied OTP code is removed from Windows Clipboard History (`Win+V`), cloud clipboard sync, or third-party clipboard managers.

## 5. Optional Windows Hello Unlock
- Twofold integrates with `Windows.Security.Credentials.UI.UserConsentVerifier` to require Windows Hello verification before displaying OTP codes on launch or after manual lock.
