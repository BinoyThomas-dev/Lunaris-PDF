# Security Policy — Lunaris PDF (Blue Moon Foundation)

1. **Static Bitmap Rendering:** Embedded PDF JavaScript, XFA scripts, ActiveX objects, and external URI auto-fetches are never executed.
2. **True Permanent Redaction:** Redacted pages are re-rendered as clean raster images with solid black redaction masks baked into the pixels, permanently destroying underlying text streams.
3. **Header & Path Validation:** Verifies `%PDF-` magic bytes, canonical paths, and large-file safeguards before native rendering.
4. **Private Atomic Temp Files & Masked Passwords:** Uses `%LOCALAPPDATA%\LunarisPDF\tmp` with `finally` cleanup and WPF `PasswordBox` masking.
5. **HTTPS Allowlist & Zero Telemetry:** Only optional network call is the GitHub Releases update check.
