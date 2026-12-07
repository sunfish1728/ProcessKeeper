#!/usr/bin/env bash
# 一次建置所有版本（在 Linux 上執行；需要 .NET 8 SDK、dpkg-deb、makensis）
#   ./build.sh            全部
#   ./build.sh linux      只建 Linux
#   ./build.sh windows    只建 Windows
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
command -v dotnet >/dev/null || export PATH="/opt/dotnet:$PATH"
VER=1.1.0
WHAT="${1:-all}"
D=dist
mkdir -p "$D"

full=(-c Release --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
      -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false)
lite=(-c Release --self-contained false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false)

echo "== 自我測試 =="
dotnet run --project tests/ProcessKeeper.SelfTest -c Release

if [ "$WHAT" = all ] || [ "$WHAT" = windows ]; then
  echo "== Windows =="
  dotnet publish src/ProcessKeeper.App -r win-x64 "${full[@]}" -o "$D/standalone" >/dev/null
  dotnet publish src/ProcessKeeper.App -r win-x64 "${lite[@]}" -o "$D/lite" >/dev/null
  if command -v makensis >/dev/null; then
    ( cd packaging/windows
      makensis -V2 -INPUTCHARSET UTF8 -DVERSION=$VER -DSRC_EXE="../../$D/standalone/ProcessKeeper.exe" \
        -DOUT_FILE="../../$D/ProcessKeeper_Setup_${VER}.exe" installer.nsi
      makensis -V2 -INPUTCHARSET UTF8 -DLITE -DVERSION=$VER -DSRC_EXE="../../$D/lite/ProcessKeeper.exe" \
        -DOUT_FILE="../../$D/ProcessKeeper_Setup_${VER}_lite.exe" installer.nsi )
  else
    echo "（沒有 makensis，略過 Windows 安裝程式）"
  fi
fi

if [ "$WHAT" = all ] || [ "$WHAT" = linux ]; then
  for RID in linux-x64 linux-arm64; do
    ARCH=$([ "$RID" = linux-x64 ] && echo amd64 || echo arm64)
    SHORT=$([ "$RID" = linux-x64 ] && echo x64 || echo arm64)
    echo "== Linux $SHORT =="
    dotnet publish src/ProcessKeeper.Linux -r $RID "${full[@]}" -o "$D/$RID" >/dev/null
    dotnet publish src/ProcessKeeper.Linux -r $RID "${lite[@]}" -o "$D/$RID-lite" >/dev/null
    find "$D/$RID" "$D/$RID-lite" -type f ! -name processkeeper -delete
    T="$(mktemp -d)"; mkdir "$T/ProcessKeeper"
    cp "$D/$RID/processkeeper" packaging/linux/install.sh packaging/linux/processkeeper.svg README-Linux.md "$T/ProcessKeeper/"
    chmod 755 "$T/ProcessKeeper/processkeeper" "$T/ProcessKeeper/install.sh"
    tar -C "$T" -czf "$D/ProcessKeeper_Linux_${SHORT}.tar.gz" ProcessKeeper
    rm -rf "$T"
    packaging/linux/deb/build-deb.sh "$D/$RID/processkeeper" $ARCH $VER "$D/processkeeper_${VER}_${ARCH}.deb"
    packaging/linux/deb/build-deb.sh "$D/$RID-lite/processkeeper" $ARCH $VER "$D/processkeeper_${VER}_${ARCH}_lite.deb" \
      "aspnetcore-runtime-8.0, libc6, libssl3t64 | libssl3 | libssl1.1"
  done
fi

echo "== 完成 =="
ls -la "$D" | grep -v '^d'
