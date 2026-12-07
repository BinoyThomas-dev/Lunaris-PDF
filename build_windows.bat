@echo off
setlocal
echo ======================================================
echo   Building Lunaris PDF v1.1.0 (Blue Moon Foundation)
echo ======================================================
dotnet publish src\LunarisPDF\LunarisPDF.csproj ^
  -c Release ^
  -r win-x64 ^
  --self-contained true ^
  -o dist\LunarisPDF-Portable

if %errorlevel% neq 0 (
    echo [ERROR] Build failed. Ensure .NET 8 SDK is installed.
    exit /b 1
)

echo.
echo [OK] Portable build ready at: dist\LunarisPDF-Portable\LunarisPDF.exe
endlocal
