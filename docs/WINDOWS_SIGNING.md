# Solving Windows SmartScreen ("Unknown Publisher")

Windows Defender SmartScreen shows **"Windows protected your PC / Unknown publisher"** on any newly published `.exe` or installer that does not carry a trusted Authenticode digital signature. Because this check is enforced by Windows itself, code alone cannot bypass it—you solve it cleanly through **code signing** and **reputation building**.

## 1. Free Open-Source Code Signing (Recommended): SignPath Foundation
[SignPath Foundation](https://signpath.org/) provides **100% free, publicly trusted Authenticode code signing** for qualifying MIT/open-source projects on GitHub, signed directly from GitHub Actions.

## 2. Microsoft Azure Trusted Signing (~$10/month)
[Azure Trusted Signing](https://azure.microsoft.com/en-us/products/trusted-signing/) provides instant SmartScreen reputation for verified organizations (such as **Blue Moon Foundation**) or individual developers—no physical USB hardware token required.

## 3. Using Your Own PFX Certificate (Already Wired into GitHub Actions!)
`.github/workflows/release.yml` already includes automatic `signtool.exe` signing for both **`LunarisPDF.exe`** and **`LunarisPDF-Setup-1.1.0-x64.exe`**. Simply add two GitHub Repository Secrets under **Settings → Secrets and variables → Actions**:

- `CODESIGN_PFX_BASE64`: Base64-encoded `.pfx` code-signing certificate
- `CODESIGN_PASSWORD`: Certificate password

When those secrets are present, every tagged release is automatically Authenticode-signed and RFC-3161 timestamped via DigiCert.

## 4. Fast Reputation Boost (Free)
After publishing each release:
1. Submit `LunarisPDF-Setup-1.1.0-x64.exe` to [Microsoft Security Intelligence (Software Developer Submission)](https://www.microsoft.com/en-us/wdsi/filesubmission) to clear false positives quickly.
2. Publish the release manifest to **winget** (`microsoft/winget-pkgs`) so users can install via `winget install BlueMoonFoundation.LunarisPDF`.
