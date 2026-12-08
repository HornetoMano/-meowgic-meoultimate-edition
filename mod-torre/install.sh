#!/usr/bin/env bash
# Instala MeowgicTower.dll em BepInEx/plugins (reusa o BepInEx ja instalado).
# Uso: ./install.sh [/caminho/para/o/Meowgic] | ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  rm -f "$GAME/BepInEx/plugins/MeowgicTower.dll" "$GAME/BepInEx/config/com.local.meowgic.torre.cfg"
  echo "OK: Torre removido (demais mods permanecem)."
  exit 0
fi

if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
  echo "BepInEx ainda nao instalado - instalando pack base..."
  "$HERE/../mod/install.sh" "$GAME"
fi
mkdir -p "$GAME/BepInEx/plugins"
cp "$HERE/MeowgicTower.dll" "$GAME/BepInEx/plugins/"
echo "OK: $GAME/BepInEx/plugins/MeowgicTower.dll"
echo ""
echo "Uso: entre numa partida, complete expedicoes pelo balao para subir de andar;"
echo "morrer encerra a run (recorde salvo). F8 = menu. HUD no canto superior esquerdo."
echo "Config: $GAME/BepInEx/config/com.local.meowgic.torre.cfg"
