@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo 正在打包 OPTIX PRO 單一執行檔，請稍候...
dotnet publish src\Optix.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\_tmp
if errorlevel 1 (echo 打包失敗 & pause & exit /b 1)
if exist "dist\OPTIX PRO.exe" del "dist\OPTIX PRO.exe"
move /y "dist\_tmp\Optix.Desktop.exe" "dist\OPTIX PRO.exe" >nul
rmdir /s /q dist\_tmp
echo.
echo 完成：%~dp0dist\OPTIX PRO.exe  （可直接給客人，雙擊即可執行）
pause
