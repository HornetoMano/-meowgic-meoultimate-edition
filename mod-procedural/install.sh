#!/usr/bin/env bash
# Instala MeowgicProcedural.dll em BepInEx/plugins (reusa o BepInEx ja instalado).
# Uso: ./install.sh [/caminho/para/o/Meowgic] | ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  rm -f "$GAME/BepInEx/plugins/MeowgicProcedural.dll" "$GAME/BepInEx/config/com.local.meowgic.procedural.cfg"
  echo "OK: Procedural removido (demais mods permanecem)."
  exit 0
fi

if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
  echo "BepInEx ainda nao instalado - instalando pack base..."
  "$HERE/../mod/install.sh" "$GAME"
fi
mkdir -p "$GAME/BepInEx/plugins"
cp "$HERE/MeowgicProcedural.dll" "$GAME/BepInEx/plugins/"
echo "OK: $GAME/BepInEx/plugins/MeowgicProcedural.dll"
echo ""
echo "Uso: entre numa partida (solo como host ou coop), aperte F9 = menu do gerador procedural."
echo "Seed fixa no host replica p/ clientes sem mod; demais parametros exigem o mod em todos (coop)."
echo "Config: $GAME/BepInEx/config/com.local.meowgic.procedural.cfg"
