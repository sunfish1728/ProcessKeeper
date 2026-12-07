# CLAUDE.md — ProcessKeeper 專案記憶

> 這份檔案是長期記憶。每次有重要決定、踩坑、改版都要更新。使用者偏好：一律用中文溝通、避免艱深術語、可適度主動補強。

## 這是什麼
ProcessKeeper 程式守護管家：綁定執行檔 / 腳本，監控狀態、自動重啟、開機啟動、一鍵全部啟動、健康檢查、記憶體上限、定時重啟…
- **Windows 版**：WinForms 視窗 + 系統匣，管理器在視窗程式內執行。
- **Linux 版**：背景管理器（`processkeeper run`，systemd 服務）+ 原生視窗（Avalonia，`processkeeper gui`）+ 指令列。
- **網頁管理介面**（1.1.0 起兩邊都有）：預設 `http://127.0.0.1:5763`，預設開啟、只限本機。

## ⚠️ 重要歷史：原始碼曾經遺失（2026-12-07）
- 舊的雲端容器被回收，原始碼沒推上 GitHub（當時 token 無效）→ 全部遺失。
- 用使用者手上的**輕量版成品**（Linux lite .deb、Windows lite exe）反編譯還原：
  1. 自寫 Python 工具拆 .NET single-file bundle（找 bundle 簽章前 8 bytes 的 header offset，v6 格式，壓縮檔用 raw deflate）。
  2. `ilspycmd 8.2` 反編譯成專案；**要給完整參考組件**（WindowsDesktop.App.Ref、AspNetCore.App.Ref、Avalonia dll）否則產生 `((Control)this).X`、`_002Ector` 之類怪碼。
  3. 修掉：匿名型別轉型 `(Func<..., <>f__AnonymousType>)`、`<Main>$` 入口、`Timer` 混淆、`base._002Ector()`。
- 還原後的程式碼**沒有註解、部分變數名是 text2/flag 這類**；有改到的檔案（WebServer、Daemon、WebUiHost…）已手動整理。其餘可以之後慢慢整理，行為與原版一致。
- 遺失且重寫的：自我測試、build.sh / build.bat、NSIS 安裝腳本、install.sh、README.md、本檔。
- **教訓：完成後一定要推到遠端（GitHub）或把原始碼打包給使用者保存。**

## 目錄結構
```
ProcessKeeper.sln
src/ProcessKeeper.Core    跨平台核心（net8.0）：AppRunner 狀態機、Supervisor、ConfigStore、LaunchResolver、OutputReader、ProcessTree、HealthChecker…
src/ProcessKeeper.Web     網頁介面 + API（net8.0 + ASP.NET Core）：WebServer.cs、IWebPlatform、PasswordHash、wwwroot/index.html（嵌入資源）
src/ProcessKeeper.App     Windows WinForms（net8.0-windows，AssemblyName ProcessKeeper）：MainForm、AppEditForm、SettingsForm、StartupManager、WebUiHost.cs
src/ProcessKeeper.Linux   Linux（Microsoft.NET.Sdk.Web，AssemblyName processkeeper）：Program/Cli/Daemon/Systemd/Paths、LinuxWebPlatform、Gui/（Avalonia 11.2.3，全用程式碼建 UI）
tests/ProcessKeeper.SelfTest  自我測試（無框架，36 項；守護相關測試只在 Linux 跑）
packaging/windows/installer.nsi    NSIS 安裝腳本（-DLITE = 輕量版）
packaging/linux/install.sh         壓縮檔版安裝腳本（--system 帳號 / --uninstall）
packaging/linux/deb/               build-deb.sh、postinst、.desktop、.svg
build.sh / build.bat
```

## 網頁介面設計（1.1.0）
- `WebServer.Build(sup, platform, host, port, token, contentRoot, consoleLog)` 建立 Kestrel；Windows / Linux 共用。
- `IWebPlatform`：Os（"windows"/"linux"）、Home、IsExecutable、Info()、StartupStatus/SetStartup、RequestShutdown。
  - Linux：`LinuxWebPlatform`（systemd、/proc）；Windows：`WindowsWebPlatform`（登錄檔開機啟動、副檔名判斷可執行）。
- 網頁依 `/api/auth-state` 回傳的 `os` 切換說明文字（CSS：`.os-linux` / `.os-windows`；`data-win-placeholder`）。
  Windows 額外欄位：視窗模式、以系統管理員執行、視窗無回應秒數。檔案瀏覽在 Windows 最上層顯示磁碟機（`::drives`）。
- 安全：所有 /api 需 `X-PK` 標頭；沒密碼時 Host 必須是 localhost 且只接受本機連線；有密碼要登入（cookie 30 天）；CLI/GUI 用 `X-PK-Token`。
- Windows：`WebUiHost` 依設定啟動 / 停止 / 重啟伺服器（背景執行，不卡 UI），連接埠被占用時記事件，不會讓程式掛掉。
  工具列「網頁」按鈕、系統匣選單「開啟網頁管理介面」、設定頁「網頁管理介面」區（開關、誰可以開啟、連接埠、密碼、狀態）。
- Linux：API 一直在跑（GUI / CLI 需要），`WebUiEnabled` 只控制首頁是否顯示管理頁面。
- 設定升級：`ConfigStore.Migrate`，Version 1 → 2：WebPort 8765 → 5763、WebUiEnabled = true。
- **輕量版 Windows 需要 .NET Desktop Runtime 8 + ASP.NET Core Runtime 8**（runtimeconfig 有三個 framework）；NSIS 輕量版會檢查兩者。
- Linux 輕量 .deb 依賴 `aspnetcore-runtime-8.0`。

## 只做精簡版（2026-12-07 使用者決定）
- 使用者要求**只產生精簡版**（framework-dependent，不內含 .NET）。build.sh / build.bat 已移除完整版（self-contained）。
- 產出：Windows `ProcessKeeper_Setup_<ver>.exe`（NSIS -DLITE，會檢查 Desktop + ASP.NET Core Runtime）、`dist/windows/ProcessKeeper.exe`；
  Linux `processkeeper_<ver>_{amd64,arm64}.deb`（Depends aspnetcore-runtime-8.0）、`ProcessKeeper_Linux_{x64,arm64}.tar.gz`（install.sh 會先檢查 .NET）。
- 要恢復完整版：publish 加回 `--self-contained true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`，NSIS 不加 -DLITE。

## GitHub 倉庫
- https://github.com/sunfish1728/ProcessKeeper（使用者的倉庫，2026-12-07 起使用）。雲端工作環境 clone 在 /home/user/processkeeper。
- **每次完成工作都要 commit 並推上去**，避免再次遺失。
- 1.1.0 已合併進 `main`（2026-12-07），之後直接在 `main` 上工作並推送。
- **commit 訊息不要加任何 Claude 屬名**（不要 Co-Authored-By: Claude、Claude-Session 之類），使用者要求。

## 其他關鍵技術決定（沿用 1.0.0）
- 狀態機：Stopped / Waiting / Running / Stopping / Restarting / Exited / Failed，所有狀態變化在 `_sync` 鎖內；Supervisor 每秒 tick。
- UI 用輪詢（LogBuffer 與事件都有序號），不用回呼。
- Linux 停止：整棵程式樹 SIGTERM → 逾時 SIGKILL。接管已在跑的程式：比對 /proc/<pid>/exe 與參數。
- OutputReader 逐行判斷：合法 UTF-8 就用 UTF-8，否則用 OEM/Big5。
- Windows 開機啟動：HKCU Run（`"exe" --autostart`），或工作排程 XML（以系統管理員）。
- 安裝版判斷：執行檔旁有 `installed.marker` → 資料放 %APPDATA%\ProcessKeeper 或 ~/.config/processkeeper。
- Windows 程式參數：`--quit`、`--cleanup-startup`（安裝 / 解除安裝用）、`--autostart`、`--relaunch`、`--resume=`。
- Linux 單一實例：daemon.lock 檔案鎖；daemon.json（權限 600）存 PID、網址、token。
- Linux 缺 libssl 會讓 .NET 直接 abort → `SslCheck` 用 NativeLibrary.TryLoad 先檢查並提示。
- Avalonia：單檔發行需 `IncludeNativeLibrariesForSelfExtract`；Foreground 設 null 會變透明 → 用 `Ui.Fg` 輔助。

## 建置
```bash
export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet   # 雲端容器裡 SDK 裝在 /opt/dotnet
./build.sh            # 自我測試 + 全部版本 → dist/
```
需要：.NET 8 SDK、dpkg-deb、makensis（`apt install nsis`）。NSIS 中文要 `-INPUTCHARSET UTF8`。

## 測試方法
- 自我測試：`dotnet run --project tests/ProcessKeeper.SelfTest -c Release`
- Windows 視窗：Wine + Xvfb + xdotool + ImageMagick `import` 截圖（`apt install wine64 xdotool imagemagick`）。
- 網頁：Playwright 截圖。
- ARM64：`qemu-aarch64-static`，需要 arm64 的 libssl 等函式庫（從 ports.ubuntu.com 抓）。
- 雲端容器不能安裝 systemd 服務（會被權限分類器擋下），用 `print-service` 檢查內容。
- **2026-12-07 的新容器：Ubuntu 內建 Wine 9.0 一啟動就 `free(): invalid pointer` 當掉（核心 6.18 相容問題），
  加入 WineHQ 套件來源又被權限擋下 → 1.1.0 的 Windows 視窗沒有實際開啟測試。** 網頁介面的 Windows 模式改用
  Linux 上的模擬程式（IWebPlatform Os="windows"）+ Playwright 截圖驗證。下次有能跑 Wine 的環境要補測：
  設定視窗的「網頁管理介面」區、工具列「網頁」按鈕、系統匣選單、安裝程式。

## 傳檔給使用者
- 使用者用手機 / App 下載：`.exe` 直接傳只能「開啟」不能下載 → 一律包成 `.zip`，SendUserFile 用 display="attach"。
- Google 雲端硬碟上傳上限 10 MB，大檔案只能直接傳給使用者。
- 使用者偏好檔名用中文（例：程式守護管家_安裝版_完整.exe）。

## 版本紀錄
- 1.0.0（2026-11）：Windows WinForms、Linux 守護 + 網頁 + CLI + systemd、安裝版（NSIS / .deb）、ARM64、Linux 原生視窗。
- 1.1.0（2026-12-07）：原始碼由反編譯還原；網頁管理介面改為共用並加入 Windows 版，預設 5763 埠、預設開啟（只限本機）。

## 已知小修正（1.1.0）
- Linux 視窗：切換程式時兩個輸出輪詢同時進行，同一行會出現兩次 → 只加入序號比目前新的行。
- Linux 設定視窗：網頁區加「在瀏覽器開啟」按鈕。

## 以後可以做
- 逐步整理反編譯出來的程式碼（加註解、改變數名）。
- 網頁介面支援 HTTPS。
