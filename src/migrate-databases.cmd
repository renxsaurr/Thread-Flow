@echo off
rem Windows wrapper so PowerShell/cmd users can run the migration script.
rem Usage:  .\migrate-databases.cmd            (builds, then migrates)
rem         .\migrate-databases.cmd --no-build
setlocal
where bash >nul 2>nul
if errorlevel 1 (
    set "BASH=C:\Program Files\Git\bin\bash.exe"
) else (
    set "BASH=bash"
)
"%BASH%" "%~dp0migrate-databases.sh" %*
exit /b %errorlevel%
