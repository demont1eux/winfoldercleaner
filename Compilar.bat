@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build.ps1"
if errorlevel 1 (
  echo.
  echo A compilacao falhou. Leia a mensagem acima.
) else (
  start "" "%~dp0bin\WinFolderCleaner.exe"
)
pause
