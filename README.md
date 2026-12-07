# Lunaris PDF

**Lightweight, open-source, 100% offline PDF reader & toolkit for Windows.**

Lunaris PDF brings together instant cold-start reading, a clean Windows 11 Fluent aesthetic, and the practical editing, compression, and Print-to-PDF tools normally locked behind paid subscriptions—with zero accounts, zero telemetry, and zero background services.

## Features (v1.0)

- **Fast Tabbed Reader:** Native PDFium rendering (`Docnet.Core`) with smooth zoom, thumbnail sidebar, keyboard navigation, and automatic session restore.
- **Smart Reading Modes:** Daylight, Sepia, Smart Dark Mode (dark paper with soft contrast), and Ink-Saver preview.
- **Page Organizer:** Merge multiple PDFs, split/extract page ranges (`1-3, 5, 8-10`), rotate, delete, and convert images to PDF.
- **PDF File Size Optimizer:** Lossless structural optimization plus image downsampling presets (*Screen 96 DPI*, *Balanced 150 DPI*, *Print 300 DPI*) with exact before/after file size reporting.
- **Editing & Security:** Stamp transparent PNG signatures, add text watermarks and `Page X of Y` footers, and encrypt PDFs with Open/Owner passwords.
- **Print & Print-to-PDF:** Native Windows printing plus one-click *Print to PDF* with page range selection and grayscale ink-saver mode.
- **Full-Text Search:** Offline text indexing and page jump via `PdfPig`.
- **Portable & Clean Deployment:** Runs from a single folder with zero registry clutter, plus optional user-level Explorer right-click integration and an Inno Setup installer.

## Quick Build on Windows

### Prerequisites
- Windows 10 or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### One-Click Build
```bat
build_windows.bat
```
This publishes a self-contained portable build to `dist\LunarisPDF-Portable\`.

### Optional Explorer Context Menu (No Admin Required)
```bat
install_context_menu.bat
```
Adds **"Open with Lunaris PDF"** to `.pdf` right-click menus in Windows Explorer under `HKCU`. Remove anytime with `uninstall_context_menu.bat`.

## Automated GitHub Releases

Push a version tag (e.g., `git tag v1.0.0 && git push origin v1.0.0`) to trigger `.github/workflows/release.yml`, which automatically builds on `windows-latest`, generates SHA-256 checksums, and publishes `LunarisPDF-Windows-x64-Portable.zip`.

## Open-Source Core (100% Permissive Licenses)

| Component | Library | License |
| :--- | :--- | :--- |
| PDF Rendering | `Docnet.Core` (PDFium) | MIT / Apache 2.0 |
| PDF Manipulation & Writing | `PdfSharpCore` | MIT |
| Text Extraction & Search | `UglyToad.PdfPig` | Apache 2.0 |
| Image Compression & Conversion | `SixLabors.ImageSharp` | Apache 2.0 |

## License

MIT License — see [LICENSE](LICENSE).
