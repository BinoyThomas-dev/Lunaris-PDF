@echo off
reg delete "HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\LunarisPDF" /f >nul 2>&1
echo [OK] Removed Lunaris PDF from Windows Explorer right-click menu.
