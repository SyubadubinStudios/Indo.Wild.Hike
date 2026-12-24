#!/bin/sh
# Installs Indo Wild Hike for the current user, without administrator rights.
#   ./install.sh            install or update
#   ./install.sh --remove   remove the game; saves stay
set -eu
data="${XDG_DATA_HOME:-$HOME/.local/share}"
bin="$HOME/.local/bin"
app="$data/indo-wild-hike"
menu="$data/applications/indo-wild-hike.desktop"
icon="$data/icons/hicolor/512x512/apps/indo-wild-hike.png"

if [ "${1:-}" = "--remove" ]; then
  rm -rf "$app"
  rm -f "$bin/indo-wild-hike" "$menu" "$icon"
  echo "Indo Wild Hike sudah dihapus. Simpananmu tetap ada. / Removed. Your saves are still there."
  exit 0
fi

here="$(cd "$(dirname "$0")" && pwd)"
missing="$(LD_LIBRARY_PATH="$here/app" ldd "$here/app/Photino.Native.so" | grep 'not found' || true)"
if [ -n "$missing" ]; then
  echo "Pustaka sistem ini belum ada / These system libraries are missing:"
  echo "$missing"
  echo "Debian, Ubuntu:  sudo apt install libwebkit2gtk-4.1-0 libnotify4"
  echo "Fedora:          sudo dnf install webkit2gtk4.1 libnotify"
  echo "Arch:            sudo pacman -S webkit2gtk-4.1 libnotify"
  exit 1
fi

mkdir -p "$bin" "$(dirname "$menu")" "$(dirname "$icon")"
rm -rf "$app"
cp -R "$here/app" "$app"
chmod 755 "$app/IndoWildHike.Photino"
ln -sf "$app/IndoWildHike.Photino" "$bin/indo-wild-hike"
cp "$here/indo-wild-hike.png" "$icon"
sed "s|^Exec=.*|Exec=\"$app/IndoWildHike.Photino\"|" "$here/indo-wild-hike.desktop" > "$menu"
echo "Selesai. Buka Indo Wild Hike dari menu aplikasi. / Done. Open Indo Wild Hike from the applications menu."
