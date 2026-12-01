#!/usr/bin/env bash
# Builds PortHawk for Linux as an AppImage and a .tar.gz.
#   desktop/packaging/build-linux.sh <version> <linux-x64|linux-arm64>
set -euo pipefail
V="$1"; RID="$2"; ARCH="${RID#linux-}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="$ROOT/dist-desktop"; PUB="$OUT/publish-$RID"
rm -rf "$PUB"; mkdir -p "$OUT"

dotnet publish "$ROOT/desktop/PortHawk.Desktop/PortHawk.Desktop.csproj" -c Release -r "$RID" --self-contained true \
  -p:Version="$V" -p:AssemblyVersion="$V.0" -p:FileVersion="$V.0" -p:InformationalVersion="$V" -o "$PUB"
chmod +x "$PUB/PortHawk"

# .tar.gz: one folder, plus the menu entry, icon and a small installer for the menu entry
STAGE="$OUT/tar-$RID/PortHawk"; rm -rf "$OUT/tar-$RID"; mkdir -p "$STAGE"
cp -R "$PUB/." "$STAGE/"
cp "$ROOT/desktop/packaging/porthawk.desktop" "$STAGE/"
cp "$ROOT/assets/porthawk-256.png" "$STAGE/porthawk.png"
cat > "$STAGE/install-menu-entry.sh" <<'SH'
#!/bin/sh
# Adds PortHawk to your applications menu (for this user only).
HERE="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$HOME/.local/share/applications" "$HOME/.local/share/icons/hicolor/256x256/apps"
cp "$HERE/porthawk.png" "$HOME/.local/share/icons/hicolor/256x256/apps/porthawk.png"
sed "s|^Exec=PortHawk|Exec=\"$HERE/PortHawk\"|" "$HERE/porthawk.desktop" > "$HOME/.local/share/applications/porthawk.desktop"
update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
echo "PortHawk is now in your applications menu."
SH
chmod +x "$STAGE/install-menu-entry.sh"
tar -C "$OUT/tar-$RID" -czf "$OUT/PortHawk-$V-linux-$ARCH.tar.gz" PortHawk

# AppImage
APPDIR="$OUT/AppDir-$RID"; rm -rf "$APPDIR"; mkdir -p "$APPDIR/usr/bin"
cp -R "$PUB/." "$APPDIR/usr/bin/"
cp "$ROOT/desktop/packaging/porthawk.desktop" "$APPDIR/"
cp "$ROOT/assets/porthawk-256.png" "$APPDIR/porthawk.png"
cat > "$APPDIR/AppRun" <<'RUN'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/PortHawk" "$@"
RUN
chmod +x "$APPDIR/AppRun"
TOOL="$OUT/appimagetool"
TOOLARCH=$( [ "$ARCH" = arm64 ] && echo aarch64 || echo x86_64 )
if [ ! -x "$TOOL" ]; then
  curl -fsSL -o "$TOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$TOOLARCH.AppImage"
  chmod +x "$TOOL"
fi
ARCH=$TOOLARCH "$TOOL" --appimage-extract-and-run "$APPDIR" "$OUT/PortHawk-$V-linux-$ARCH.AppImage"
ls -la "$OUT"
