@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo ERROR: The Windows .NET Framework C# compiler was not found.
    exit /b 1
)
set "ANTDUI=packages\AntdUI.2.4.24\lib\net48\AntdUI.dll"
if not exist "%ANTDUI%" (
    echo ERROR: AntdUI is missing. Restore packages.config with NuGet before building.
    exit /b 1
)
if not exist "bin" mkdir "bin"
if not exist "bin" exit /b 1
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /warnaserror+ /win32icon:"assets\WarehouseSource.ico" /out:"bin\AvaWarehouseConnectionTest.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll ConnectionTest\*.cs
if errorlevel 1 exit /b 1
copy /y "AvaWarehouseConnectionTest.exe.config" "bin\AvaWarehouseConnectionTest.exe.config" >nul
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:winexe /main:Ava.WarehouseSource.Program /platform:anycpu /optimize+ /warn:4 /warnaserror+ /win32icon:"assets\WarehouseSource.ico" /out:"bin\AvaWarehouseSource.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:"%ANTDUI%" *.cs ConnectionTest\*.cs Orders\*.cs Storage\*.cs Items\*.cs D365\*.cs UI\*.cs Tests\*.cs
if errorlevel 1 exit /b 1
copy /y "%ANTDUI%" "bin\AntdUI.dll" >nul
if errorlevel 1 exit /b 1
copy /y "licenses\AntdUI-LICENSE.txt" "bin\AntdUI-LICENSE.txt" >nul
if errorlevel 1 exit /b 1
copy /y "licenses\AntdUI-NOTICE.txt" "bin\AntdUI-NOTICE.txt" >nul
if errorlevel 1 exit /b 1
copy /y "AvaWarehouseSource.exe.config" "bin\AvaWarehouseSource.exe.config" >nul
if errorlevel 1 exit /b 1
echo Built: %~dp0bin\AvaWarehouseSource.exe
exit /b 0
