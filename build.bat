@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find the C# compiler that ships with Windows ^(.NET Framework 4^).
  pause
  exit /b 1
)
echo Building Stacks.exe ...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /out:Stacks.exe /win32manifest:Stacks.manifest /win32icon:Stacks.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll Stacks.cs
if errorlevel 1 (
  echo.
  echo Build failed - see the errors above.
  pause
  exit /b 1
)
echo Done! Starting Stacks setup...
start "" "%~dp0Stacks.exe"
