@echo off
setlocal
chcp 65001 >nul

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.x csc.exe was not found on this computer.
    pause
    exit /b 1
)

for %%I in ("%~dp0.") do set "ROOT=%%~sI"
if not "%ROOT:~-1%"=="\" set "ROOT=%ROOT%\"
if not exist "%ROOT%logs" mkdir "%ROOT%logs"
if not exist "%ROOT%assets\app.ico" (
    echo [ERROR] assets\app.ico is missing.
    pause
    exit /b 1
)

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
 /out:"%ROOT%SnowLumaConsole.exe" ^
 /win32icon:"%ROOT%assets\app.ico" ^
 /win32manifest:"%ROOT%app.manifest" ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
 /resource:"%ROOT%components.json",SnowLuma.Components.json ^
 "%ROOT%src\AppInfo.cs" "%ROOT%src\CheckForm.cs" "%ROOT%src\ChoiceDialog.cs" "%ROOT%src\CommandLine.cs" "%ROOT%src\ComponentBatchRunner.cs" "%ROOT%src\ComponentRow.cs" "%ROOT%src\Core.cs" "%ROOT%src\Diagnostics.cs" "%ROOT%src\DshDiscovery.cs" "%ROOT%src\DshPickerDialog.cs" "%ROOT%src\FirstRunDialog.cs" "%ROOT%src\MainForm.Ui.cs" "%ROOT%src\MainForm.cs" "%ROOT%src\Program.cs" "%ROOT%src\SelfCheck.cs" "%ROOT%src\Services.cs" "%ROOT%src\SettingsForm.cs" "%ROOT%src\Setup.cs" "%ROOT%src\Supervisor.cs" "%ROOT%src\UpdateDialog.cs" "%ROOT%src\Widgets.cs"

if errorlevel 1 (
    echo.
    echo [FAILED] Build failed. See the compiler messages above.
    if not defined CI pause
    exit /b 1
)

echo.
echo [OK] Build succeeded: SnowLumaConsole.exe
if exist "%ROOT%app.config" copy /y "%ROOT%app.config" "%ROOT%SnowLumaConsole.exe.config" >nul

set "DIST=%USERPROFILE%\Apps\SnowLumaConsole"
if not exist "%DIST%" mkdir "%DIST%" 2>nul
copy /y "%ROOT%SnowLumaConsole.exe" "%DIST%\SnowLumaConsole.exe" >nul 2>&1
if exist "%ROOT%app.config" copy /y "%ROOT%app.config" "%DIST%\SnowLumaConsole.exe.config" >nul 2>&1
if errorlevel 1 (
    echo [WARN] 编译成功，但复制到运行目录失败 ^(%DIST%^)。
    echo        请手动复制，或不要在工作区内直接运行。
) else (
    echo [OK] 已同步到运行目录: %DIST%\SnowLumaConsole.exe
    echo      请用桌面快捷方式启动，不要在工作区内双击 exe。
)
exit /b 0
