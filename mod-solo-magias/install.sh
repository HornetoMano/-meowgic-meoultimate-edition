#!/usr/bin/env bash
# Instala o MeowgicSoloMagias.dll em BepInEx/plugins (reusa o BepInEx do mod de joystick).
# Uso: ./install.sh [/caminho/para/o/Meowgic] | ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  rm -f "$GAME/BepInEx/plugins/MeowgicSoloMagias.dll" "$GAME/BepInEx/config/com.local.meowgic.solomagias.cfg"
  echo "OK: SoloMagias removido (BepInEx e o mod de joystick permanecem)."
  exit 0
fi

# garante BepInEx instalado (usa o instalador do mod de joystick, que copia o pack)
if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
  echo "BepInEx ainda nao instalado - instalando pack base..."
  "$HERE/../mod/install.sh" "$GAME"
fi
mkdir -p "$GAME/BepInEx/plugins"
cp "$HERE/MeowgicSoloMagias.dll" "$GAME/BepInEx/plugins/"
echo "OK: $GAME/BepInEx/plugins/MeowgicSoloMagias.dll"
echo ""
echo "Uso no jogo (player solo):"
echo "  1) Pegue a varinha (sem ela o jogo nao conjura, como no original)."
echo "  2) Teclas 1-9/0 = magias do seu personagem (lista no LogOutput.log), F1-F6 = fly/stop/push/spark/wand/meow."
echo "  3) Voz: fale o nome da magia perto do microfone (feed direto, sem rede). Ganho em MicAmplify no .cfg."
echo "Linux/Proton: Opcoes de Inicializacao = WINEDLLOVERRIDES=\"winhttp=n,b\" %command%"
echo "Config: $GAME/BepInEx/config/com.local.meowgic.solomagias.cfg (criado na 1a execucao)"
