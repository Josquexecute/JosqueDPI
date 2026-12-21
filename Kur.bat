@echo off
setlocal
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PS=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoProfile -STA -File "%~dp0JosqueDPI.ps1" -Setup
if errorlevel 1 (
  echo Kurulum baslatilamadi. README.md dosyasindaki kurulum notlarina bakin.
  pause
  exit /b 1
)
