@echo off
setlocal
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PS=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoProfile -File "%~dp0tests\Compatibility.ps1"
set "RESULT=%ERRORLEVEL%"
if not "%RESULT%"=="0" echo Test tamamlanamadi veya en az bir baglanti basarisiz.
if /I not "%~1"=="--no-pause" pause
exit /b %RESULT%
