#!/usr/bin/env bash
# ProcessKeeper Linux 安裝程式（壓縮檔版）
#   ./install.sh                     安裝到 ~/.local/bin，並設定開機自動啟動（使用者服務）
#   sudo ./install.sh --system 帳號   安裝到 /opt/processkeeper，以系統服務執行（可管理需要 root 的程式）
#   ./install.sh --uninstall         解除安裝（設定保留在 ~/.config/processkeeper）
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
SRC="$HERE/processkeeper"

MODE=user; RUN_USER=""
case "${1:-}" in
  --system) MODE=system; RUN_USER="${2:-${SUDO_USER:-}}" ;;
  --uninstall) MODE=uninstall ;;
  -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
  "") ;;
  *) echo "未知的選項：$1（可用 --system、--uninstall）"; exit 1 ;;
esac

desktop_entry() { # $1 = 執行檔路徑, $2 = .desktop 存放位置, $3 = 圖示存放位置
  mkdir -p "$(dirname "$2")" "$(dirname "$3")"
  cp "$HERE/processkeeper.svg" "$3" 2>/dev/null || true
  cat > "$2" <<EOF
[Desktop Entry]
Type=Application
Name=ProcessKeeper
Name[zh_TW]=ProcessKeeper 程式守護管家
Comment=Manage and keep your programs and scripts running
Comment[zh_TW]=管理、守護你的程式與腳本（自動重啟、開機啟動）
Exec=$1 gui
Icon=$3
Terminal=false
Categories=System;Monitor;Utility;
EOF
}

if [ "$MODE" = uninstall ]; then
  if [ -x "$HOME/.local/bin/processkeeper" ]; then
    "$HOME/.local/bin/processkeeper" uninstall-service || true
  fi
  rm -f "$HOME/.local/bin/processkeeper" "$HOME/.local/bin/installed.marker" \
        "$HOME/.local/share/applications/processkeeper.desktop" \
        "$HOME/.local/share/icons/processkeeper.svg"
  echo "已解除安裝。設定與記錄仍保留在 ~/.config/processkeeper（不需要可自行刪除）。"
  exit 0
fi

[ -f "$SRC" ] || { echo "找不到 $SRC，請在解壓縮後的資料夾中執行。"; exit 1; }

# 精簡版：需要系統已安裝 ASP.NET Core 8 執行環境（會一併帶入 .NET 8 執行環境）
if ! "$SRC" version >/dev/null 2>&1; then
  echo "這台電腦還沒有安裝 .NET 8 執行環境，ProcessKeeper 無法執行。"
  echo "  Ubuntu 22.04 以後：sudo apt install aspnetcore-runtime-8.0"
  echo "  其他系統（含樹莓派 OS / Debian）：https://learn.microsoft.com/dotnet/core/install/linux"
  echo "安裝好之後再執行一次 ./install.sh"
  exit 1
fi

if [ "$MODE" = system ]; then
  [ "$(id -u)" = 0 ] || { echo "系統服務需要 root：sudo ./install.sh --system 你的帳號"; exit 1; }
  [ -n "$RUN_USER" ] || { echo "請指定要用哪個帳號執行：sudo ./install.sh --system 帳號（或 root）"; exit 1; }
  install -d /opt/processkeeper
  install -m 755 "$SRC" /opt/processkeeper/processkeeper
  echo "ProcessKeeper installed edition. Data: ~/.config/processkeeper" > /opt/processkeeper/installed.marker
  ln -sf /opt/processkeeper/processkeeper /usr/local/bin/processkeeper
  desktop_entry /opt/processkeeper/processkeeper /usr/share/applications/processkeeper.desktop /usr/share/icons/hicolor/scalable/apps/processkeeper.svg
  /opt/processkeeper/processkeeper install-service --system --user "$RUN_USER"
  echo
  echo "完成！管理器以系統服務執行（帳號：$RUN_USER）。"
  echo "  視窗：processkeeper gui　　網頁：http://127.0.0.1:5763"
  exit 0
fi

install -d "$HOME/.local/bin"
install -m 755 "$SRC" "$HOME/.local/bin/processkeeper"
echo "ProcessKeeper installed edition. Data: ~/.config/processkeeper" > "$HOME/.local/bin/installed.marker"
desktop_entry "$HOME/.local/bin/processkeeper" "$HOME/.local/share/applications/processkeeper.desktop" "$HOME/.local/share/icons/processkeeper.svg"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q "$HOME/.local/share/applications" || true

if "$HOME/.local/bin/processkeeper" install-service; then
  echo
  echo "完成！ProcessKeeper 已在背景執行，開機也會自動啟動。"
else
  echo
  echo "程式已安裝，但開機啟動沒有設定成功（見上方訊息）。可以手動執行：processkeeper run"
fi
echo "  開啟視窗：應用程式選單中的「ProcessKeeper」，或執行 processkeeper gui"
echo "  網頁管理：http://127.0.0.1:5763"
case ":$PATH:" in *":$HOME/.local/bin:"*) ;; *) echo "  提醒：~/.local/bin 不在 PATH 中，請重新登入，或使用 ~/.local/bin/processkeeper";; esac
