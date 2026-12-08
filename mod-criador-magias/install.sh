#!/usr/bin/env bash
# Instala MeowgicSpellForge.dll em BepInEx/plugins (reusa o BepInEx ja instalado).
# Uso: ./install.sh [/caminho/para/o/Meowgic] | ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  rm -f "$GAME/BepInEx/plugins/MeowgicSpellForge.dll" "$GAME/BepInEx/config/com.local.meowgic.spellforge.cfg" "$GAME/BepInEx/config/custom-spells.json"
  echo "OK: SpellForge removido (demais mods permanecem)."
  exit 0
fi

if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
  echo "BepInEx ainda nao instalado - instalando pack base..."
  "$HERE/../mod/install.sh" "$GAME"
fi
mkdir -p "$GAME/BepInEx/plugins"
cp "$HERE/MeowgicSpellForge.dll" "$GAME/BepInEx/plugins/"
echo "OK: $GAME/BepInEx/plugins/MeowgicSpellForge.dll"
echo ""
echo "Uso: entre numa partida com a varinha na mao, F7 = criador de magias."
echo "Magias criadas ficam salvas em: $GAME/BepInEx/config/custom-spells.json"
echo "Config: $GAME/BepInEx/config/com.local.meowgic.spellforge.cfg"
