@echo off
chcp 65001 >nul
rem 在 Windows 上建置 Windows 版（需要 .NET 8 SDK；安裝程式需要 NSIS）
cd /d "%~dp0"
set VER=1.1.0
echo [1/3] 自我測試
dotnet run --project tests\ProcessKeeper.SelfTest -c Release || goto :err
echo [2/3] 精簡版（需要 .NET 8 桌面執行環境 + ASP.NET Core 8 執行環境）
dotnet publish src\ProcessKeeper.App -r win-x64 -c Release --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o dist\windows || goto :err
echo [3/3] 安裝程式
where makensis >nul 2>nul || (echo 找不到 makensis，略過安裝程式 & goto :done)
pushd packaging\windows
makensis -V2 -INPUTCHARSET UTF8 -DLITE -DVERSION=%VER% -DSRC_EXE=..\..\dist\windows\ProcessKeeper.exe -DOUT_FILE=..\..\dist\ProcessKeeper_Setup_%VER%.exe installer.nsi || (popd & goto :err)
popd
:done
echo 完成，檔案在 dist 資料夾。
pause
exit /b 0
:err
echo 建置失敗。
pause
exit /b 1
