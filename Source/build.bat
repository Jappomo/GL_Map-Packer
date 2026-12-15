@echo off
REM Builds GLMapPacker.exe from this Source folder, and the DeepBump plug-in from ..\Plugins\DeepBump.
REM Requires the .NET SDK (any version 6 or newer): https://dotnet.microsoft.com/download
cd /d "%~dp0"
dotnet build GLMapPacker.csproj -c Release
if errorlevel 1 goto failed
dotnet build ..\Plugins\DeepBump\GLMapPacker.DeepBump.csproj -c Release -o bin\Release\DeepBump
if errorlevel 1 goto failed
echo.
echo Build complete: %~dp0bin\Release\GLMapPacker.exe
echo DeepBump plug-in: %~dp0bin\Release\DeepBump\GLMapPacker.DeepBump.exe
echo For the AI tools, put onnxruntime.dll (x64) in bin\Release\DeepBump.
pause
exit /b 0
:failed
echo.
echo Build FAILED.
pause
exit /b 1
