# Security Policy — Lunaris PDF (Blue Moon Foundation)

Lunaris PDF is engineered as a **local-first, minimal-attack-surface PDF reader and toolkit**.

## Built-In Security Controls (v1.1.0)

1. **Zero Active PDF Execution:** Pages are rendered strictly as static bitmaps via PDFium (`Docnet.Core`). Embedded PDF JavaScript, XFA scripts, ActiveX/Flash objects, and automatic external URI fetches are never executed.
2. **Input & Header Validation:** Every file opened or dropped is checked for canonical path safety, `%PDF-` header magic bytes, and oversized-file limits (>250 MB confirmation) before reaching native rendering code.
3. **Private Temp Workspace & Atomic Saves:** Page mutations (Rotate, Delete) write to an isolated per-user temp directory (`%LOCALAPPDATA%\LunarisPDF\tmp`), replace target files atomically, and clean up temporary artifacts in `finally` blocks.
4. **Masked Credential Handling:** PDF encryption uses WPF `PasswordBox` (masked input, confirmation check, immediate buffer clearing) rather than plain-text boxes.
5. **Strict HTTPS Endpoint Allowlist:** The only optional outbound network call is the GitHub Releases update check (`https://api.github.com/repos/BinoyThomas-dev/LunarisPDF/releases/latest`), which can be disabled at any time under **Help → Auto-Check for Updates**. External browser launches enforce an explicit HTTPS GitHub allowlist.
6. **Zero Telemetry & Least Privilege:** Runs strictly as `asInvoker` (no UAC elevation required) with zero analytics, accounts, or background services.

## Reporting a Vulnerability

Please report security issues privately via GitHub Security Advisories on `https://github.com/BinoyThomas-dev/LunarisPDF/security/advisories` so Blue Moon Foundation can patch and release an advisory promptly.
