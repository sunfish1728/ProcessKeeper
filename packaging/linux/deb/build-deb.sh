#!/usr/bin/env bash
# 打包 .deb（安裝版：資料存在 ~/.config/processkeeper）
# 用法：build-deb.sh <processkeeper 執行檔> <amd64|arm64> <版本> <輸出.deb> [Depends]
set -euo pipefail
BIN="$1"; ARCH="$2"; VER="$3"; OUT="$4"
DEPS="${5:-libc6, libssl3t64 | libssl3 | libssl1.1}"
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../../.." && pwd)"
W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
P="$W/pkg"
mkdir -p "$P/DEBIAN" "$P/usr/lib/processkeeper" "$P/usr/bin" "$P/usr/share/applications" \
         "$P/usr/share/icons/hicolor/scalable/apps" "$P/usr/share/doc/processkeeper"
install -m 755 "$BIN" "$P/usr/lib/processkeeper/processkeeper"
echo "ProcessKeeper installed edition. Data: ~/.config/processkeeper" > "$P/usr/lib/processkeeper/installed.marker"
ln -s ../lib/processkeeper/processkeeper "$P/usr/bin/processkeeper"
install -m 644 "$HERE/processkeeper.desktop" "$P/usr/share/applications/"
install -m 644 "$HERE/processkeeper.svg" "$P/usr/share/icons/hicolor/scalable/apps/"
install -m 644 "$ROOT/README-Linux.md" "$P/usr/share/doc/processkeeper/README.md"
install -m 755 "$HERE/postinst" "$P/DEBIAN/postinst"
SIZE=$(du -sk "$P/usr" | cut -f1)
cat > "$P/DEBIAN/control" <<CTL
Package: processkeeper
Version: $VER
Architecture: $ARCH
Maintainer: ProcessKeeper <noreply@processkeeper.local>
Installed-Size: $SIZE
Depends: $DEPS
Recommends: xdg-utils, libx11-6, libice6, libsm6, libfontconfig1, fonts-noto-cjk, libnotify-bin
Section: admin
Priority: optional
Homepage: https://github.com/
Description: ProcessKeeper 程式守護管家 - 程式 / 腳本管理與守護
 Keeps programs and scripts running: auto restart, health checks,
 start on boot (systemd), desktop window, web dashboard (port 5763)
 and command line tool.
 .
 管理、守護你的程式與腳本：自動重啟、健康檢查、開機啟動、
 桌面視窗、網頁管理介面（預設 5763 埠，手機也能用）與指令列工具。
CTL
chmod 755 "$P" "$P/DEBIAN"
dpkg-deb --root-owner-group -Zxz --build "$P" "$OUT" >/dev/null
echo "已產生 $OUT"
