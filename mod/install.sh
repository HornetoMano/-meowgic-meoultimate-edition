#!/usr/bin/env bash
# Instala BepInEx 5 + MeowgicXboxJoystick na pasta do jogo (Windows/Proton).
# Uso: ./install.sh [/caminho/para/o/Meowgic]
# Para desinstalar: ./install.sh --uninstall
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
[ -f "$GAME/Meowgic.exe" ] || { echo "Meowgic.exe nao encontrado em: $GAME"; exit 1; }

if [ "${1:-}" = "--uninstall" ]; then
  echo "Removendo mod de $GAME ..."
  rm -rf "$GAME/BepInEx" "$GAME/winhttp.dll" "$GAME/doorstop_config.ini" "$GAME/.doorstop_version" 2>/dev/null || true
  [ -d "$GAME/.bepinex-backup" ] && cp -rn "$GAME/.bepinex-backup/"* "$GAME/" 2>/dev/null || true
  echo "OK desinstalado."
  exit 0
fi

# backup do que ja existir (ex.: BepInEx de outro mod)
mkdir -p "$GAME/.bepinex-backup"
for f in winhttp.dll doorstop_config.ini; do [ -e "$GAME/$f" ] && cp -n "$GAME/$f" "$GAME/.bepinex-backup/" 2>/dev/null || true; done
[ -d "$GAME/BepInEx" ] && cp -rn "$GAME/BepInEx" "$GAME/.bepinex-backup/" 2>/dev/null || true

echo "Copiando BepInEx 5.4.23.3 (win-x64) para $GAME ..."
cp "$HERE/BepInExPack/winhttp.dll" "$HERE/BepInExPack/doorstop_config.ini" "$GAME/"
[ -f "$HERE/BepInExPack/.doorstop_version" ] && cp "$HERE/BepInExPack/.doorstop_version" "$GAME/" || true
mkdir -p "$GAME/BepInEx/plugins" "$GAME/BepInEx/core"
cp -r "$HERE/BepInExPack/BepInEx/core/." "$GAME/BepInEx/core/"
cp "$HERE/MeowgicXboxJoystick.dll" "$GAME/BepInEx/plugins/"
echo "OK: plugin em $GAME/BepInEx/plugins/MeowgicXboxJoystick.dll"
echo ""
echo "IMPORTANTE (Linux/Proton): o BepInEx so injeta com override do winhttp."
echo "  Steam > Meowgic > Engrenagem > Propriedades > Opcoes de Inicializacao:"
echo '    WINEDLLOVERRIDES="winhttp=n,b" %command%'
echo "(No Windows nao precisa.) Teste local confirmou: com essa opcao o log"
echo "  mostra 'patches aplicados' (UpdateAxis, GetAxis, ShouldJump, IsSprintingKey)."
echo ""
echo "Para jogar COM controle Xbox (evita input duplicado do Steam Input):"
echo "  Steam > Meowgic > Engrenagem > Propriedades > Controle >"
echo "  'Substituir configuracao do Steam Input: Desativar Steam Input' (ou 'Usar padrao')."
echo "Depois lance o jogo normalmente pela Steam. Log: $GAME/BepInEx/LogOutput.log"
echo "Config do mod (1a execucao): $GAME/BepInEx/config/com.local.meowgic.xboxjoystick.cfg"
