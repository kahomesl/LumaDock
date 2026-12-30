@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" exit /b 2
if not exist bin mkdir bin
rem Optional Zig build. Without Zig, keep the existing companion or use the managed fallback.
if not defined ZIG_EXE for %%i in (zig.exe) do set "ZIG_EXE=%%~$PATH:i"
if defined ZIG_EXE (
    rem Zig 0.13.0. Link only Kernel32 during the wait.
    for %%z in ("%ZIG_EXE%") do "%ZIG_EXE%" cc -target x86_64-windows-gnu -Os -s -nostdlib -isystem "%%~dpzlib\libc\include\any-windows-any" -Wl,--subsystem,windows -Wall -Werror src\Recovery.c -lkernel32 -o bin\LumaDock.Recovery.exe
    if errorlevel 1 exit /b 3
)
set "guard="
if exist bin\LumaDock.Recovery.exe set "guard=/resource:bin\LumaDock.Recovery.exe,Recovery"
"%fx%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /out:bin\LumaDock.exe /win32manifest:src\LumaDock.manifest /win32icon:src\LumaDock.ico /lib:"%fx%\WPF" /lib:"%windir%\System32\WinMetadata" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Core.dll,System.Runtime.Serialization.dll,System.IO.Compression.dll,System.Runtime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,System.Runtime.WindowsRuntime.dll,Windows.Foundation.winmd,Windows.Devices.winmd,Windows.UI.winmd,Windows.System.winmd,Windows.Media.winmd,Windows.Storage.winmd,Windows.Graphics.winmd,System.Numerics.dll,System.Numerics.Vectors.dll,System.Runtime.Numerics.dll /resource:assets\flags.png,Flags /resource:assets\flags.txt,FlagCodes /resource:assets\FLAGS-NOTICE.txt,FlagNotice %guard% src\*.cs
exit /b %errorlevel%
