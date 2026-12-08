#!/usr/bin/env bash
# Instala MeowgicBots.dll em BepInEx/plugins (reusa o BepInEx ja instalado).
# Uso: ./install.sh [/caminho/para/o/Meowgic] | ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  rm -f "$GAME/BepInEx/plugins/MeowgicBots.dll" "$GAME/BepInEx/config/com.local.meowgic.bots.cfg"
  echo "OK: Bots removido (demais mods permanecem)."
  exit 0
fi

if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
  echo "BepInEx ainda nao instalado - instalando pack base..."
  "$HERE/../mod/install.sh" "$GAME"
fi
mkdir -p "$GAME/BepInEx/plugins"
cp "$HERE/MeowgicBots.dll" "$GAME/BepInEx/plugins/"
echo "OK: $GAME/BepInEx/plugins/MeowgicBots.dll"
echo ""
echo "Uso: entre numa partida (solo como host ou coop), aperte Insert = menu de bots,"
echo "F10 = painel lateral de magias coletadas. Linux/Proton: WINEDLLOVERRIDES=\"winhttp=n,b\" %command%"
echo "Config: $GAME/BepInEx/config/com.local.meowgic.bots.cfg"
