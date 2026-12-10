# Privacy Policy — Lunaris PDF

**Effective Date:** December 8, 2026  
**Publisher:** Blue Moon Foundation  
**Maintainer:** Binoy Thomas  
**Repository:** https://github.com/BinoyThomas-dev/LunarisPDF

## 1. Overview
Lunaris PDF is an open-source, offline-first PDF reader and document toolkit for Windows. We are committed to protecting your privacy: **Lunaris PDF does not collect, store, transmit, sell, or share any personal data, usage analytics, or document contents.**

## 2. 100% Local Document Processing
All PDF viewing, editing, merging, splitting, compression, comparison, signature stamping, password encryption, permanent redaction, OCR, and printing operations run entirely on your local Windows device. Your documents and their contents never leave your computer and are never uploaded to any cloud server.

## 3. Data Stored Locally on Your Device
To provide core application features, Lunaris PDF saves the following information strictly on your local computer (inside the portable app folder or `%APPDATA%\LunarisPDF` / `%LOCALAPPDATA%\LunarisPDF`):
- Application preferences (reading mode, panel layout, update check preference)
- Recent file paths and open tab session state (can be cleared anytime under **Edit → Preferences**)
- Local e-signature tracker entries and user-drawn signature images you choose to save
- Temporary working files during page rotation or deletion, which are automatically deleted after completion

We have no access to any of this locally stored data.

## 4. Optional Network Activity (Update Checks)
Lunaris PDF includes an optional update checker (which can be disabled anytime under **Help → Auto-Check for Updates** or **Edit → Preferences**). When enabled, the app sends a standard HTTPS request to the public GitHub Releases API (`https://api.github.com/repos/BinoyThomas-dev/LunarisPDF/releases/latest`) solely to compare the latest release version number. No user accounts, device identifiers, telemetry, or document information are transmitted. Standard network request metadata (such as your IP address) is processed by GitHub in accordance with GitHub's Privacy Statement.

## 5. Third-Party Services & Links
- **Microsoft Store:** If you install Lunaris PDF through the Microsoft Store, Microsoft may collect aggregate download and crash diagnostics according to the Microsoft Privacy Statement.
- **External Links & Email Drafts:** Clicking links to our GitHub repository or generating a `mailto:` draft in the local Signature Tracker opens your system's default web browser or email client.

## 6. Children's Privacy
Lunaris PDF does not knowingly collect personal information from anyone, including children under 13.

## 7. Changes to This Policy
If we update this Privacy Policy, the revised version will be posted in our public GitHub repository with an updated effective date.

## 8. Contact
For privacy questions or security reports, please open an issue or security advisory at https://github.com/BinoyThomas-dev/LunarisPDF or contact us at [your-contact-email@example.com].
