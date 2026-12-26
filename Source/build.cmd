@echo off
setlocal
cd /d "%~dp0.."
set "FX=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if not exist "%FX%\mscorlib.dll" (
  echo Building requires the .NET Framework 4.8 Developer Pack. End users only need the runtime.
  exit /b 1
)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "CSC="
if exist "%VSWHERE%" for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\Roslyn\csc.exe`) do set "CSC=%%i"
if not defined CSC (
  echo Install Visual Studio Build Tools with the .NET desktop build tools workload.
  exit /b 1
)
"%CSC%" /deterministic+ /pathmap:"%CD%"=PanPocket /nologo /noconfig /nostdlib+ /target:winexe /platform:x64 /optimize+ /win32icon:Source\Pocket.ico /resource:Source\ui.html,ui.html /r:"%FX%\System.Security.dll" /out:PanPocket.exe ^
 /r:"%FX%\mscorlib.dll" /r:"%FX%\System.dll" /r:"%FX%\System.Core.dll" /r:"%FX%\System.Drawing.dll" /r:"%FX%\System.Windows.Forms.dll" ^
 /r:"%FX%\System.Web.Extensions.dll" /r:"%FX%\System.Xml.dll" /r:"%FX%\System.Data.dll" /r:"%FX%\System.Runtime.Serialization.dll" /r:"%FX%\System.Net.Http.dll" ^
 /r:zxing.dll /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll Source\Core.cs Source\App.cs
if errorlevel 1 exit /b 1
start "" /wait "%CD%\PanPocket.exe" --check-paths
if errorlevel 1 exit /b 1
echo Windows framework startup checks passed.
