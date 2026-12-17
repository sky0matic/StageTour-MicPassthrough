#!/usr/bin/env bash
# Removes BepInEx (and every plugin, including Mic Passthrough) from the STAGE TOUR game folder.
# Afterwards, clear the Steam launch option and the forced compatibility tool.
set -euo pipefail

GAME="${STAGE_TOUR_DIR:-$HOME/.local/share/Steam/steamapps/common/STAGE TOUR}"
[ -x "$GAME/StageTour" ] || { echo "STAGE TOUR not found at: $GAME (set STAGE_TOUR_DIR)" >&2; exit 1; }

cd "$GAME"
rm -rf BepInEx dotnet
rm -f run_bepinex.sh libdoorstop.so .doorstop_version changelog.txt
echo "BepInEx removed from: $GAME"
