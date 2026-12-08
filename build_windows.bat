@echo off
setlocal
dotnet publish src\LunarisPDF\LunarisPDF.csproj -c Release -r win-x64 --self-contained true -o dist\LunarisPDF-Portable
if %errorlevel% neq 0 exit /b 1
echo [OK] Portable build ready at: dist\LunarisPDF-Portable\LunarisPDF.exe
endlocal
