@echo off
chcp 65001 >nul
setlocal
set "PS=powershell.exe"
where powershell.exe >nul 2>nul
if errorlevel 1 set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\setup-components.ps1" %*
set "RC=%errorlevel%"
if "%~1"=="" pause
exit /b %RC%
