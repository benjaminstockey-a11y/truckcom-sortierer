@echo off
setlocal
cd /d "%~dp0"
set /p VER=<VERSION
if not "%~1"=="" set VER=%~1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe nicht gefunden > build-log.txt
  exit /b 1
)
> src\Version.g.cs echo static class AppVersion { public const string Text = "%VER%"; }
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /optimize+ /out:dist\TruckCom-Sortierer.exe /win32icon:app.ico /resource:logo.png,logo.png /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll /r:System.Core.dll src\*.cs > build-log.txt 2>&1
exit /b %ERRORLEVEL%
