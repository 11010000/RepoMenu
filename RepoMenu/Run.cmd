@echo off
setlocal
set "SCRIPT=%~dp0Fix-RepoMenu.ps1"

if not exist "%SCRIPT%" (
    echo Missing file: "%SCRIPT%"
    exit /b 2
)

"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" ^
  -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%SCRIPT%"

set "RESULT=%ERRORLEVEL%"
echo.
if not "%RESULT%"=="0" echo Patch failed. Exit code: %RESULT%
exit /b %RESULT%
