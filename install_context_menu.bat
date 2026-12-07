@echo off
setlocal
set "EXE_PATH=%~dp0dist\LunarisPDF-Portable\LunarisPDF.exe"
if not exist "%EXE_PATH%" (
    echo [ERROR] Build LunarisPDF.exe first using build_windows.bat
    exit /b 1
)

reg add "HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\LunarisPDF" /ve /d "Open with Lunaris PDF" /f >nul
reg add "HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\LunarisPDF" /v "Icon" /d ""%EXE_PATH%",0" /f >nul
reg add "HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\LunarisPDF\command" /ve /d ""%EXE_PATH%" "%%1"" /f >nul

echo [OK] Added 'Open with Lunaris PDF' to Windows Explorer right-click menu (current user, no admin required).
endlocal
