name: Build & Release Lunaris PDF (Windows)

on:
  push:
    tags:
      - 'v*'
  workflow_dispatch:

permissions:
  contents: write

jobs:
  build-windows:
    runs-on: windows-latest
    steps:
      - name: Checkout repository
        uses: actions/checkout@v4

      - name: Setup .NET 8
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '8.0.x'

      - name: Resolve Version from Tag
        id: ver
        shell: pwsh
        run: |
          $v = if ("${{ github.ref }}" -like "refs/tags/v*") { "${{ github.ref_name }}".TrimStart('v') } else { "1.3.2" }
          "version=$v" | Out-File -FilePath $env:GITHUB_OUTPUT -Append

      - name: Publish Portable x64
        run: dotnet publish src/LunarisPDF/LunarisPDF.csproj -c Release -r win-x64 --self-contained true -p:Version=${{ steps.ver.outputs.version }} -p:AssemblyVersion=${{ steps.ver.outputs.version }}.0 -p:FileVersion=${{ steps.ver.outputs.version }}.0 -o dist/LunarisPDF-Portable

      - name: Optional Authenticode Sign (LunarisPDF.exe)
        shell: pwsh
        env:
          PFX_B64: ${{ secrets.CODESIGN_PFX_BASE64 }}
          PFX_PASS: ${{ secrets.CODESIGN_PASSWORD }}
        run: |
          if ([string]::IsNullOrWhiteSpace($env:PFX_B64)) {
            Write-Host "No code-signing secret set; skipping signing."
            exit 0
          }
          [IO.File]::WriteAllBytes("codesign.pfx", [Convert]::FromBase64String($env:PFX_B64))
          $signtool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" | Select-Object -Last 1 -ExpandProperty FullName
          & $signtool sign /f codesign.pfx /p $env:PFX_PASS /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 dist/LunarisPDF-Portable/LunarisPDF.exe

      - name: Stage Helper Scripts & License
        shell: pwsh
        run: |
          Copy-Item install_context_menu.bat dist/LunarisPDF-Portable/
          Copy-Item uninstall_context_menu.bat dist/LunarisPDF-Portable/
          Copy-Item LICENSE dist/LunarisPDF-Portable/

      - name: Build Windows Setup Installer (Inno Setup)
        shell: pwsh
        run: |
          $iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
          if (-not (Test-Path $iscc)) { choco install innosetup -y --no-progress }
          & $iscc "/DMyAppVersion=${{ steps.ver.outputs.version }}" installer/LunarisPDF.iss

      - name: Optional Authenticode Sign (Setup Installer)
        shell: pwsh
        env:
          PFX_B64: ${{ secrets.CODESIGN_PFX_BASE64 }}
          PFX_PASS: ${{ secrets.CODESIGN_PASSWORD }}
        run: |
          if ([string]::IsNullOrWhiteSpace($env:PFX_B64) -or -not (Test-Path "codesign.pfx")) { exit 0 }
          $signtool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" | Select-Object -Last 1 -ExpandProperty FullName
          $setupExe = Get-ChildItem dist/installer/LunarisPDF-Setup-*.exe | Select-Object -First 1 -ExpandProperty FullName
          & $signtool sign /f codesign.pfx /p $env:PFX_PASS /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $setupExe
          Remove-Item codesign.pfx -Force

      - name: Package Portable ZIP & SHA-256 Checksums
        shell: pwsh
        run: |
          Compress-Archive -Path dist/LunarisPDF-Portable/* -DestinationPath LunarisPDF-Windows-x64-Portable.zip -Force
          Copy-Item dist/installer/LunarisPDF-Setup-*.exe .
          Get-FileHash LunarisPDF-Windows-x64-Portable.zip, LunarisPDF-Setup-*.exe -Algorithm SHA256 |
            ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } |
            Out-File -Encoding ascii LunarisPDF-SHA256.txt

      - name: Upload Build Artifacts
        uses: actions/upload-artifact@v4
        with:
          name: LunarisPDF-Windows-x64
          path: |
            LunarisPDF-Setup-*.exe
            LunarisPDF-Windows-x64-Portable.zip
            LunarisPDF-SHA256.txt

      - name: Publish GitHub Release
        if: startsWith(github.ref, 'refs/tags/v')
        uses: softprops/action-gh-release@v2
        with:
          generate_release_notes: true
          files: |
            LunarisPDF-Setup-*.exe
            LunarisPDF-Windows-x64-Portable.zip
            LunarisPDF-SHA256.txt