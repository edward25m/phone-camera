@echo off
rem usage: build.cmd x64|x86   ->  out\PhoneCamera64.dll / PhoneCamera32.dll
setlocal
set ARCH=%1
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvarsall.bat" %ARCH% || exit /b 1
cd /d "%~dp0"
if not exist out mkdir out
if not exist obj\%ARCH% mkdir obj\%ARCH%
set NAME=PhoneCamera64
if "%ARCH%"=="x86" set NAME=PhoneCamera32
cl /nologo /c /O2 /MT /EHsc /std:c++17 /permissive- /Zc:strictStrings- /DWIN32 /DNDEBUG /D_CRT_SECURE_NO_WARNINGS /I. /Ibaseclasses /Isoftcam /Foobj\%ARCH%\ baseclasses\*.cpp softcamcore\*.cpp softcam\softcam.cpp || exit /b 1
link /nologo /DLL /OUT:out\%NAME%.dll /DEF:softcam\softcam.def obj\%ARCH%\*.obj strmiids.lib winmm.lib kernel32.lib user32.lib gdi32.lib advapi32.lib ole32.lib oleaut32.lib uuid.lib || exit /b 1
