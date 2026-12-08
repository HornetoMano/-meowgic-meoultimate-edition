#!/usr/bin/env bash
# Compila o mod contra os DLLs do proprio Meowgic + BepInEx 5 (win-x64).
# Uso: ./build.sh [/caminho/para/o/Meowgic]
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
BEP="$HERE/../mod/BepInExPack/BepInEx/core"
[ -d "$BEP" ] || { echo "BepInEx nao encontrado em $BEP - rode: mkdir -p $HERE/BepInExPack && curl -sL -o /tmp/bep.zip https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip && unzip -o /tmp/bep.zip -d $HERE/BepInExPack"; exit 1; }
MGD="$GAME/Meowgic_Data/Managed"
mcs -target:library -out:"$HERE/MeowgicXboxJoystick.dll" \
  -r:"$BEP/BepInEx.dll" -r:"$BEP/0Harmony.dll" \
  -r:"$MGD/UnityEngine.dll" -r:"$MGD/UnityEngine.CoreModule.dll" \
  -r:"$MGD/UnityEngine.InputLegacyModule.dll" -r:"$MGD/UnityEngine.IMGUIModule.dll" -r:"$MGD/UnityEngine.UIModule.dll" -r:"$MGD/UnityEngine.TextRenderingModule.dll" -r:"$MGD/Unity.InputSystem.dll" \
  -r:"$MGD/netstandard.dll" \
  "$HERE/src/MeowgicXboxJoystick.cs"
echo "OK: $HERE/MeowgicXboxJoystick.dll"
