#!/usr/bin/env bash
# Compila MeowgicSpellForge.dll contra BepInEx 5 + DLLs do proprio Meowgic.
# Uso: ./build.sh [/caminho/para/o/Meowgic]
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
GAME="${1:-/run/media/felipe/820e28e0-9e1c-4ecf-be62-09542663c6f8/SteamLibrary/steamapps/common/Meowgic}"
BEP="$HERE/../mod/BepInExPack/BepInEx/core"
[ -d "$BEP" ] || { echo "BepInEx nao encontrado em $BEP"; exit 1; }
MGD="$GAME/Meowgic_Data/Managed"
mcs -target:library -out:"$HERE/MeowgicSpellForge.dll" \
  -r:"$BEP/BepInEx.dll" -r:"$BEP/0Harmony.dll" \
  -r:"$MGD/UnityEngine.dll" -r:"$MGD/UnityEngine.CoreModule.dll" \
  -r:"$MGD/UnityEngine.InputLegacyModule.dll" -r:"$MGD/UnityEngine.AudioModule.dll" \
  -r:"$MGD/UnityEngine.PhysicsModule.dll" -r:"$MGD/UnityEngine.IMGUIModule.dll" -r:"$MGD/UnityEngine.JSONSerializeModule.dll" -r:"$MGD/UnityEngine.UIModule.dll" \
  -r:"$MGD/Unity.InputSystem.dll" -r:"$MGD/netstandard.dll" \
  "$HERE/src/MeowgicSpellForge.cs"
echo "OK: $HERE/MeowgicSpellForge.dll"
