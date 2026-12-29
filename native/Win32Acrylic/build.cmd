@echo off
setlocal
cd /d "%~dp0"
if not exist "..\..\scratch" mkdir "..\..\scratch"
if not exist "..\..\src\Lume\Native" mkdir "..\..\src\Lume\Native"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" exit /b 1
for /f "tokens=*" %%i in ('"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath') do set "VSROOT=%%i"
if not defined VSROOT exit /b 1
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 >nul
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /O2 /MT /LD /EHsc /utf-8 /DUNICODE /D_UNICODE /DNOMINMAX /Fo"..\..\scratch\\" bridge.cpp ProcessAudio.cpp Telemetry.cpp /link /OUT:..\..\src\Lume\Native\LumeAcrylic.dll /IMPLIB:..\..\scratch\glass.lib user32.lib gdi32.lib dwmapi.lib ole32.lib uuid.lib runtimeobject.lib windowsapp.lib CoreMessaging.lib
