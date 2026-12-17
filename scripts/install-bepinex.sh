#!/usr/bin/env bash
# Installs BepInEx 6 (be.793, IL2CPP, linux-x64) into the STAGE TOUR game folder.
# Then in Steam: Compatibility -> Steam Linux Runtime, launch options: ./run_bepinex.sh %command%
set -euo pipefail

HERE="$(cd "$(dirname "$0")/.." && pwd)"
GAME="${STAGE_TOUR_DIR:-$HOME/.local/share/Steam/steamapps/common/STAGE TOUR}"
ZIP="$HERE/vendor/BepInEx-Unity.IL2CPP-linux-x64-6.0.0-be.793+dbc82f0.zip"
SHA256="0fce7375836e5383b7927807679fdbefc7bf88ed2073ef83a0f8d086cadbafed"

[ -x "$GAME/StageTour" ] || { echo "STAGE TOUR not found at: $GAME (set STAGE_TOUR_DIR)" >&2; exit 1; }
echo "$SHA256  $ZIP" | sha256sum -c --quiet

unzip -oq "$ZIP" -d "$GAME"
chmod +x "$GAME/run_bepinex.sh"
sed -i 's/^executable_name=""/executable_name="StageTour"/' "$GAME/run_bepinex.sh"

CFG="$GAME/BepInEx/config/BepInEx.cfg"
mkdir -p "$(dirname "$CFG")"
if [ -f "$CFG" ]; then
    sed -i 's/^UnityLogListening = true/UnityLogListening = false/' "$CFG"
    sed -i 's/^InstantFlushing = false/InstantFlushing = true/' "$CFG"
else
    printf '[Logging]\n\n## Must be false for STAGE TOUR, or the game crashes at boot (BepInEx/BepInEx#474)\nUnityLogListening = false\n\n[Logging.Disk]\n\n## Write log lines straight away, so they survive a crash\nInstantFlushing = true\n' > "$CFG"
fi

echo "BepInEx installed in: $GAME"
