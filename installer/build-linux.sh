#!/usr/bin/env bash
# Gera os instaladores Linux da Meowgic Meoultimate Edition 1.1:
#   MeowgicMeoultimateEdition-1.12.run   (grafico, duplo-clique)
#   install-linux.sh                     (terminal, ja versionado)
# O .run e um script auto-contido: payload (BepInExPack + 8 DLLs) embutido
# em base64 apos o marcador "#__PAYLOAD_BELOW__".
# Uso: ./build-linux.sh
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
BASE="$HERE/.."
OUT="$HERE/MeowgicMeoultimateEdition-1.12.run"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

mkdir -p "$STAGE/BepInExPack" "$STAGE/plugins"
cp -r "$BASE/mod/BepInExPack/." "$STAGE/BepInExPack/"
for pair in "mod:MeowgicXboxJoystick.dll" "mod-solo-magias:MeowgicSoloMagias.dll" \
            "mod-bots:MeowgicBots.dll" "mod-procedural:MeowgicProcedural.dll" \
            "mod-torre:MeowgicTower.dll" "mod-criador-magias:MeowgicSpellForge.dll" \
            "mod-nemesis:MeowgicNemesis.dll" "mod-pergaminhos:MeowgicPergaminhos.dll"; do
    d="${pair%%:*}"; f="${pair#*:}"
    cp "$BASE/$d/$f" "$STAGE/plugins/$f"
done

{ cat <<'STUB'
#!/usr/bin/env bash
# Meowgic Meoultimate Edition 1.1 - instalador Linux (grafico)
# Duplo-clique ou: ./MeowgicMeoultimateEdition-1.12.run [/caminho/Meowgic] [--uninstall]
set -uo pipefail
SELF="$0"
MARKER="#__PAYLOAD_BELOW__"
PAYLOAD_OFF=$(grep -a -n -x -m1 "$MARKER" "$SELF" | cut -d: -f1)
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
tail -n +"$((PAYLOAD_OFF+1))" "$SELF" | base64 -d 2>/dev/null | tar -xzf - -C "$TMP" || {
  echo "ERRO: nao consegui extrair o payload (precisa de tar+base64)."; exit 1; }
exec python3 "$TMP/gui-install.py" "$@"
STUB
echo "#__PAYLOAD_BELOW__"
# gui-install.py precisa estar ao lado das pastas no payload
cp "$HERE/gui-install.py" "$STAGE/gui-install.py"
tar -czf - -C "$STAGE" . | base64
} > "$OUT"
chmod +x "$OUT"
echo "OK: $OUT ($(du -h "$OUT" | cut -f1))"
