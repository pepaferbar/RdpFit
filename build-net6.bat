@echo off
setlocal

rem Release build of RdpFit (.NET 6).
rem Output: artifacts\net6

cd /d "%~dp0"

dotnet publish src\RdpFit\RdpFit.csproj -c Release -r win-x64 --self-contained false -o artifacts\net6 %*
set RESULT=%ERRORLEVEL%

if %RESULT% neq 0 (
    echo.
    echo Build FAILED with exit code %RESULT%.
) else (
    echo.
    echo Build OK: %~dp0artifacts\net6
)

rem Keep the window open when started by double-click.
echo %cmdcmdline% | find /i "%~nx0" >nul && pause

exit /b %RESULT%
