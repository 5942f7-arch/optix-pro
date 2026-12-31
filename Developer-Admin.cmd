@echo off
setlocal
cd /d "%~dp0"
if exist "%CD%\.tools\dotnet\dotnet.exe" (
  set "DOTNET_ROOT=%CD%\.tools\dotnet"
  set "PATH=%CD%\.tools\dotnet;%PATH%"
)
dotnet build "src\Optix.Desktop\Optix.Desktop.csproj" -c Release --nologo
if errorlevel 1 (
  echo Build failed. Close any running OPTIX instance before restarting.
  pause
  exit /b 1
)
start "" "src\Optix.Desktop\bin\Release\net10.0-windows\Optix.Desktop.exe"
