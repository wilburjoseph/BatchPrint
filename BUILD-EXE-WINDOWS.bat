@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK is required only to BUILD this project.
  echo The finished EXE will include the .NET runtime.
  echo Install the .NET 8 SDK on the build PC, then rerun this file.
  pause
  exit /b 1
)
dotnet publish BatchPrintNative\BatchPrintNative.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false ^
  -o publish
if errorlevel 1 (
  echo Build failed. Review the error above.
  pause
  exit /b 1
)
echo.
echo Finished: publish\BatchPrint.exe
pause
