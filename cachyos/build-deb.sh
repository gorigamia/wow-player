#!/bin/sh
set -eu
cd "$(dirname "$0")"
out=../bin/wow-player_0.1.0-1_all.deb
mkdir -p ../bin
root=$(mktemp -d)
trap 'rm -rf -- "$root"' EXIT
chmod 755 "$root"
install -d "$root/DEBIAN" "$root/usr/bin"
cat > "$root/DEBIAN/control" <<'EOF'
Package: wow-player
Version: 0.1.0-1
Architecture: all
Section: sound
Priority: optional
Maintainer: WOW Player <wow-player@example.invalid>
Depends: python3 (>= 3.10), python3-pyqt6 (>= 6.4), python3-pyqt6.qtmultimedia, qt6-qpa-plugins, libqt6svg6, python3-numpy, python3-scipy, ffmpeg
Recommends: qt6-wayland
Description: WOW Player - reprodutor de música local e web rádio
 Abre pastas, arquivos e playlists, com forma de onda interativa,
 equalizador de dez bandas e perfis para fones de ouvido.
EOF
sed 's|/usr/bin/python |/usr/bin/python3 |' wow-player > "$root/usr/bin/wow-player"
chmod 755 "$root/usr/bin/wow-player"
install -Dm644 wow-player.desktop "$root/usr/share/applications/wow-player.desktop"
install -Dm644 wow.svg "$root/usr/share/icons/hicolor/scalable/apps/wow-player.svg"
install -Dm644 -t "$root/usr/share/wow-player" wow.py visual.py audio.py profiles.json wow.svg
install -Dm644 -t "$root/usr/share/doc/wow-player" Perfis.md AutoEq-LICENSE.txt
sed -e '1s/CachyOS/Debian e Ubuntu/' -e '/^## Instalação/,/^## Como usar/c\## Como usar' README.md > "$root/usr/share/doc/wow-player/README.md"
dpkg-deb --root-owner-group -Zxz --build "$root" "$out"
dpkg-deb -c "$out"
