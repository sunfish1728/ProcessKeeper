# ProcessKeeper 程式守護管家 — Linux 版

把常用的程式、腳本、機器人、網站放進來，它會幫你**一鍵啟動、隨時監控、當掉自動重開、開機自動執行**。
Linux 版有**原生桌面視窗**，背後由「背景管理器」負責守護程式（關掉視窗，程式照樣運行、照樣自動重啟）。
也可以用瀏覽器管理：**網頁管理介面預設開啟，網址 http://127.0.0.1:5763**（只有這台電腦能開；開放給手機請見下方）。
沒有桌面的伺服器可以用指令或網頁操作。

![Linux 原生視窗](docs/linux-gui.png)

## 安裝

> ProcessKeeper 是「精簡版」：程式本身很小，但需要系統裝有 **.NET 8（ASP.NET Core 8 執行環境）**。
> - Ubuntu 22.04 以後：用 .deb 安裝時會自動一起裝（或手動 `sudo apt install aspnetcore-runtime-8.0`）。
> - 樹莓派 OS / Debian：官方套件來源沒有，請先照微軟說明安裝：https://learn.microsoft.com/dotnet/core/install/linux-debian

### 方法一：.deb 安裝包（Ubuntu / Debian / 樹莓派 OS，建議）

```bash
sudo apt install ./processkeeper_1.1.2_amd64.deb      # 樹莓派等 ARM 電腦用 _arm64.deb
processkeeper install-service                          # 設定開機自動啟動（用自己的帳號執行，不要加 sudo）
```

裝好後從**應用程式選單**點「ProcessKeeper」就會開啟視窗（或執行 `processkeeper gui`）。
移除：`sudo apt remove processkeeper`（設定保留在 `~/.config/processkeeper`）。

### 方法二：壓縮檔（任何 Linux 都可以）

```bash
tar -xzf ProcessKeeper_Linux_x64.tar.gz     # 樹莓派等 ARM 電腦用 ProcessKeeper_Linux_arm64.tar.gz
./install.sh                                  # 安裝到 ~/.local/bin，並設定開機自動啟動
```

然後從應用程式選單開啟「ProcessKeeper」，或執行 `processkeeper gui`。

- 需要先裝好 .NET 8 執行環境（見上方）；沒有的話 `./install.sh` 會告訴你怎麼裝。另外需要系統的 OpenSSL（一般都已內建）。
- 如果 .NET 是裝在自己的家目錄（例如用 dotnet-install 腳本裝到 `~/.dotnet`），請設定環境變數 `DOTNET_ROOT=$HOME/.dotnet`。
- 樹莓派、ARM 伺服器請用檔名有 `arm64` 的版本（需要 64 位元系統；可用 `uname -m` 確認，顯示 `aarch64` 即可）。
- 只想先試試看、不要開機啟動：直接 `./processkeeper run`，按 Ctrl+C 結束。
- 要管理需要 root 權限的程式：`sudo ./install.sh --system 你的帳號`（以系統服務執行）。
- 解除安裝：`./install.sh --uninstall`

> Linux 版不論哪種安裝方式，都不會在程式旁邊建立 data 資料夾，設定一律存在 `~/.config/processkeeper`。

## 視窗與背景管理器

- **視窗**（`processkeeper gui`）：新增、編輯、啟動、停止、看輸出與事件。開啟時若背景管理器沒在執行，會自動把它啟動。
- **背景管理器**（`processkeeper run` 或開機服務）：真正負責守護程式。**關掉視窗不會影響被管理的程式**；
  要真的停止，請到視窗的「設定 → 關閉背景管理器」。

## 網頁管理介面（預設 5763 埠）

管理器執行中時，用瀏覽器開 **http://127.0.0.1:5763** 就能管理（新增、啟動、停止、看輸出、設定）。
預設只有這台電腦能開。要讓手機 / 其他電腦連線：
1. 視窗（或網頁）→「設定」→ 設定**管理密碼**
2. 「誰可以開啟」改成「區網其他裝置也可以」→ 儲存
3. 重新啟動管理器：`systemctl --user restart processkeeper`
4. 手機開 `http://這台電腦的IP:5763`
   手機版畫面（1.1.2）：下方「程式 / 事件 / 設定」分頁，點一下程式卡片就能看詳細資料與即時輸出，手機返回鍵會關掉目前頁面。操作說明見 [README.md](README.md#手機操作112-改版)。

- 不想要網頁介面：視窗 →「設定」→ 取消勾選「開啟網頁管理介面」（桌面視窗與指令仍可使用）。
- 想換連接埠：在設定中修改，或執行時加 `--port 數字`。
- 從舊版（1.0.0，預設 8765 埠）升級時，會自動改成 5763 並開啟網頁介面；如果你原本自訂了其他連接埠，則保持不變。

> 為了安全，沒設密碼時只允許本機開啟。不要把這個連接埠直接開放到網際網路上；要從外面連線，請用 VPN（例如 Tailscale）。

## 常用指令

| 指令 | 作用 |
|---|---|
| `processkeeper status` | 查看所有程式狀態 |
| `processkeeper start 名稱` / `stop` / `restart` | 啟動 / 停止 / 重啟（名稱改成 `all` = 全部） |
| `processkeeper logs 名稱 -f` | 即時查看程式輸出 |
| `processkeeper events` | 查看啟動、崩潰、重啟記錄 |
| `processkeeper add 路徑 --name 名稱 --autostart --start` | 新增程式 |
| `processkeeper remove 名稱` | 刪除 |
| `processkeeper passwd` | 設定網頁密碼 |
| `processkeeper install-service` / `uninstall-service` | 開啟 / 取消開機自動啟動 |
| `processkeeper help` | 完整說明 |

例子：

```bash
processkeeper add ~/bot/main.py --name 機器人 --autostart --start
processkeeper add npm --args "start" --cwd ~/my-site --name 網站 --health http://127.0.0.1:3000/ --autostart
processkeeper logs 機器人 -f
```

## 功能

和 Windows 版相同的核心：自動重啟（含防止無限重啟）、健康檢查（HTTP / TCP）、記憶體上限重啟、
每 N 小時 / 每日定時重啟、啟動延遲、分組、輸出記錄（每日記錄檔）、事件記錄、管理器重開後重新接管程式。

Linux 版另外有：
- **溫和停止**：停止時先送「請結束」信號（SIGTERM），讓程式存檔收尾，逾時才強制結束，子程式也一起處理。
- **自動判斷執行方式**：`.sh` 用 bash、`.py` 用 python3、`.js` 用 node、`.jar` 用 java；執行檔直接跑；也可以填 `npm`、`node` 這類指令。
- **服務會帶入你的 PATH**：用 nvm、pyenv 裝的 node / python，在開機服務中也找得到。
- **程式清單可以和 Windows 版互相匯入 / 匯出**（設定 → 備份）。

## 常見問題

**Q：開機後沒有自動啟動？**　執行 `systemctl --user status processkeeper` 查看。如果顯示要登入才會啟動，執行 `sudo loginctl enable-linger $USER`。

**Q：查看管理器本身的記錄？**　`journalctl --user -u processkeeper -f`

**Q：設定存在哪？**　`~/.config/processkeeper/`（`config.json` 設定、`logs/` 每日記錄檔）。

**Q：Python 程式的輸出很慢才出現？**　管理器已自動設定 `PYTHONUNBUFFERED=1`；如果是透過其他包裝程式啟動，請在參數加上 `-u`。
