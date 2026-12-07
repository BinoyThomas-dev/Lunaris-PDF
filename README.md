# Lunaris PDF

<p align="center">
  <img src="src/LunarisPDF/Assets/lunaris-logo.png" alt="Lunaris PDF Logo" width="128" />
</p>

**Lightweight, secure, open-source PDF reader & toolkit for Windows — published by Blue Moon Foundation.**

Lunaris PDF pairs a clean, Adobe-grade Windows 11 interface with instant offline PDFium rendering, PDF file size optimization, Print-to-PDF, page organization, signing, and security hardening—without subscriptions, accounts, or telemetry.

## Highlights (v1.1.0)

- **Clean Professional Interface:** Menu bar, tabbed documents, collapsible Thumbnail & Search sidebar, and an Adobe-style Quick Tools panel with Windows 11 Mica/Dark chrome.
- **Smart Reading Modes:** Daylight, Sepia, Smart Dark Mode, and Ink-Saver grayscale preview.
- **Complete PDF Toolkit:** Merge, Split/Extract, Rotate, Delete, Watermark & Page Numbers, Transparent PNG Signature Stamp, Masked Password Protection, and Images-to-PDF.
- **PDF File Size Optimizer:** Lossless structural optimization plus 96 / 150 / 300 DPI compression presets using native Windows JPEG encoding with exact before/after savings.
- **Print & Print-to-PDF:** Native Windows printing and one-click Print-to-PDF with optional Ink-Saver mode.
- **Auto-Update & First-Boot Changelog:** Optional HTTPS GitHub Releases update checker plus an automatic "What's New" dialog whenever you update to a new version.
- **Hardened Security:** Static bitmap rendering (no PDF JavaScript, XFA, or external link auto-fetching), PDF magic-byte validation, atomic private temp files, and masked password handling. See [SECURITY.md](SECURITY.md).

## Publisher & Credits

- **Publisher:** Blue Moon Foundation
- **Lead Developer:** Binoy Thomas ([@BinoyThomas-dev](https://github.com/BinoyThomas-dev))
- **License:** MIT License

## Build Locally on Windows

Requires Windows 10/11 (x64) and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```bat
build_windows.bat
```

To eliminate the Windows SmartScreen "Unknown publisher" warning on public releases, see [docs/WINDOWS_SIGNING.md](docs/WINDOWS_SIGNING.md).
