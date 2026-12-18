@echo off
cd /d "%~dp0"
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" ^
  /nologo ^
  /target:winexe ^
  /optimize+ ^
  /win32icon:assets\app.ico ^
  /out:EsisRobloxManager.exe ^
  /r:System.dll ^
  /r:System.Core.dll ^
  /r:System.Drawing.dll ^
  /r:System.Windows.Forms.dll ^
  /r:System.Security.dll ^
  /r:System.Web.Extensions.dll ^
  RobloxClient.cs Program.cs
if errorlevel 1 (
  echo Build FAILED.
  exit /b 1
)
echo Build SUCCEEDED: EsisRobloxManager.exe
