#!/bin/bash
set -eu -o pipefail
cd "$(dirname "$0")/.."
python -m PyInstaller --noconfirm --windowed --name 'WOW Player' \
  --osx-bundle-identifier com.gorigamia.wowplayer \
  --add-data 'cachyos/profiles.json:.' --add-data 'cachyos/wow.svg:.' \
  --add-data 'AutoEq-LICENSE.txt:.' --add-data 'Perfis.md:.' \
  --hidden-import PyQt6.QtSvg cachyos/wow.py
app="dist/WOW Player.app"
python - <<'PY'
from pathlib import Path
import sysconfig, shutil
root = Path(sysconfig.get_paths()['purelib'])
for name in ['ffmpeg','ffprobe']:
    matches = [p for p in root.rglob(name) if p.is_file() and p.stat().st_size > 1000000]
    print(name,matches)
    assert len(matches)==1
    out = Path('dist/WOW Player.app/Contents/MacOS') / name
    shutil.copyfile(matches[0],out)
    out.chmod(0o755)
PY
for tool in ffmpeg ffprobe; do
  path="$app/Contents/MacOS/$tool"
  codesign --force --sign - "$path"
  "$path" -version
  "$path" -L > "$app/Contents/Resources/$tool-license.txt" 2>&1
done
codesign --force --sign - "$app"
codesign --verify --deep --strict --verbose=2 "$app"
QT_QPA_PLATFORM=offscreen "$app/Contents/MacOS/WOW Player" --check-bundle
ditto -c -k --keepParent "$app" "dist/WOW-Player-macOS-$1.zip"
shasum -a 256 dist/*.zip
