# Lunaris PDF

<p align="center">
  <img src="src/LunarisPDF/Assets/lunaris-logo.png" alt="Lunaris PDF Logo" width="128" />
</p>

**Lightweight, secure, open-source PDF reader & editing suite for Windows — published by Blue Moon Foundation.**

Lunaris PDF brings the familiar, productive desktop layout of classic PDF readers together with offline PDF editing, commenting, compression, conversion, and Print-to-PDF—with zero subscriptions, zero accounts, and zero telemetry.

## Highlights (v1.2.0)

- **Adobe-Style Desktop Layout:** Dedicated **Home** tab with recent files & quick launchers, complete `File / Edit / View / Tools / Window / Help` menu bar, collapsible left **Pages / Search / Info** rail, and right **All Tools** drawer.
- **Flexible Reading & Viewing:** Single-page and **Two-Page Facing Spread**, Fit Width, Fit Page, Full Screen (`F11`), Daylight / Sepia / Smart Dark / Ink-Saver modes, and instant session restore.
- **Open-Source Comment & Markup Toolkit:** Add Text / Typewriter annotations, translucent Highlight bands, Sticky Note callouts, and transparent PNG signatures directly onto pages.
- **Page Organizer & Optimizer:** Merge, Split/Extract, Rotate CW/CCW, Delete, Watermark & Page Numbers, Password Protection, and native lossless/96/150/300 DPI PDF size optimization.
- **Convert & Export:** Export PDF pages to PNG images, extract full document text to `.txt`, copy current page text to clipboard, convert images to PDF, and Print to PDF.
- **Security & Auto-Updates:** Hardened static rendering (zero PDF JavaScript/XFA execution), `%PDF-` header validation, masked password encryption, atomic private temp files, optional HTTPS GitHub Releases update checker, and first-boot changelog. See [SECURITY.md](SECURITY.md).

## Publisher & Credits

- **Publisher:** Blue Moon Foundation
- **Lead Developer:** Binoy Thomas ([@BinoyThomas-dev](https://github.com/BinoyThomas-dev))
- **License:** MIT License

## Build Locally on Windows

Requires Windows 10/11 (x64) and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```bat
build_windows.bat
```

See [docs/WINDOWS_SIGNING.md](docs/WINDOWS_SIGNING.md) for Authenticode code-signing setup.
