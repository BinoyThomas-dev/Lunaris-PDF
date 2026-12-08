# Solving Windows SmartScreen ("Unknown Publisher")

Windows Defender SmartScreen shows **"Windows protected your PC / Unknown publisher"** on unsigned executables until they carry a trusted Authenticode digital signature.

## 1. Free Open-Source Code Signing: SignPath Foundation
[SignPath Foundation](https://signpath.org/) provides free, publicly trusted Authenticode signing for qualifying MIT open-source projects on GitHub directly inside GitHub Actions.

## 2. Microsoft Azure Trusted Signing
[Azure Trusted Signing](https://azure.microsoft.com/en-us/products/trusted-signing/) provides instant SmartScreen reputation for verified organizations (**Blue Moon Foundation**) or individual developers.

## 3. Automatic PFX Signing in GitHub Actions
`.github/workflows/release.yml` automatically signs both `LunarisPDF.exe` and `LunarisPDF-Setup-1.3.0-x64.exe` when `CODESIGN_PFX_BASE64` and `CODESIGN_PASSWORD` repository secrets are configured.
