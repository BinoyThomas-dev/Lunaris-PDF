# Security Policy — Lunaris PDF (Blue Moon Foundation)

Lunaris PDF is engineered as a **local-first, minimal-attack-surface PDF reader and toolkit**.

## Built-In Security Controls

1. **Zero Active PDF Execution:** Pages render strictly as static bitmaps via PDFium (`Docnet.Core`). Embedded PDF JavaScript, XFA scripts, ActiveX/Flash objects, and automatic external URI fetches are never executed.
2. **Input & Header Validation:** Every opened or dropped file is checked for canonical path safety, `%PDF-` magic header bytes, and oversized-file limits (>250 MB confirmation) before reaching native rendering code.
3. **Private Temp Workspace & Atomic Saves:** Page edits write to an isolated per-user temp directory (`%LOCALAPPDATA%\LunarisPDF\tmp`), replace target files atomically, and clean up temporary files in `finally` blocks.
4. **Masked Credential Handling:** PDF encryption uses WPF `PasswordBox` (masked entry, confirmation check, immediate clearing) rather than plain-text boxes.
5. **Strict HTTPS Endpoint Allowlist:** The only optional outbound network call is the GitHub Releases update check (`https://api.github.com/repos/BinoyThomas-dev/LunarisPDF/releases/latest`), toggleable under **Help → Auto-Check for Updates** or **Edit → Preferences**.
6. **Zero Telemetry & Least Privilege:** Runs strictly as `asInvoker` with zero analytics, accounts, or background services.

## Reporting a Vulnerability

Report security issues privately via GitHub Security Advisories at `https://github.com/BinoyThomas-dev/LunarisPDF/security/advisories`.
