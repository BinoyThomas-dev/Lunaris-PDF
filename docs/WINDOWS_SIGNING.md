# Solving Windows SmartScreen ("Unknown Publisher")

Windows Defender SmartScreen shows **"Windows protected your PC / Unknown publisher"** on any unsigned `.exe` or installer until it carries a trusted Authenticode digital signature.

## 1. Free Open-Source Code Signing: SignPath Foundation
[SignPath Foundation](https://signpath.org/) provides free, publicly trusted Authenticode signing for qualifying MIT open-source projects on GitHub directly inside GitHub Actions.

## 2. Microsoft Azure Trusted Signing (~$10/month)
[Azure Trusted Signing](https://azure.microsoft.com/en-us/products/trusted-signing/) provides instant SmartScreen reputation for verified organizations (such as **Blue Moon Foundation**) or individual developers.

## 3. Automatic PFX Signing in GitHub Actions
`.github/workflows/release.yml` automatically runs `signtool.exe` on both `LunarisPDF.exe` and `LunarisPDF-Setup-1.2.0-x64.exe` when these repository secrets are set:
- `CODESIGN_PFX_BASE64`: Base64-encoded `.pfx` code-signing certificate
- `CODESIGN_PASSWORD`: Certificate password
