@echo off
setlocal
set "vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "toolset=%%i"
if not defined toolset (
    echo Install Visual Studio Build Tools with Desktop development with C++ and the Windows 10 or 11 SDK.
    exit /b 1
)
call "%toolset%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
if not exist "%~1" mkdir "%~1"
pushd "%~1"
cl /nologo /LD /MT /O2 /EHsc /std:c++17 /permissive- /DUNICODE /D_UNICODE "%~dp0WindowPixels.cpp" "%~dp0GameFrameLimit.cpp" /link /OUT:NeoWindowPixels.dll d3d11.lib dwmapi.lib windowsapp.lib user32.lib
set "compiled=%errorlevel%"
popd
exit /b %compiled%
