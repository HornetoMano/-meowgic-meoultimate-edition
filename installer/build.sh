#!/usr/bin/env bash
# Compila o instalador Windows (MeowgicMeoultimateEdition-Setup.exe) com o
# payload embutido (BepInExPack + 8 DLLs) usando mingw-w64.
# Uso: ./build.sh
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
BASE="$HERE/.."
TMP="${TMPDIR:-/tmp/opencode}"
mkdir -p "$TMP"
CXX=x86_64-w64-mingw32-g++
RC=x86_64-w64-mingw32-windres

python3 - "$BASE" "$TMP" <<'PYEOF'
import os, struct, sys
base, tmp = sys.argv[1], sys.argv[2]
out = bytearray()
def add(rel, full):
    b = rel.encode("utf-8"); data = open(full, "rb").read()
    out.extend(struct.pack("<H", len(b))); out.extend(b)
    out.extend(struct.pack("<I", len(data))); out.extend(data)
pack = os.path.join(base, "mod", "BepInExPack")
for root, dirs, files in os.walk(pack):
    for f in sorted(files):
        full = os.path.join(root, f)
        add("BepInExPack/" + os.path.relpath(full, pack).replace(os.sep, "/"), full)
mods = [("mod","MeowgicXboxJoystick.dll"),("mod-solo-magias","MeowgicSoloMagias.dll"),
        ("mod-bots","MeowgicBots.dll"),("mod-procedural","MeowgicProcedural.dll"),
        ("mod-torre","MeowgicTower.dll"),("mod-criador-magias","MeowgicSpellForge.dll"),
        ("mod-nemesis","MeowgicNemesis.dll"),("mod-pergaminhos","MeowgicPergaminhos.dll")]
for d, f in mods:
    add("plugins/" + f, os.path.join(base, d, f))
open(os.path.join(tmp, "payload.bin"), "wb").write(out)
print("payload:", len(out), "bytes")
PYEOF

printf '101 RCDATA "%s/payload.bin"\n' "$TMP" > "$TMP/payload.rc"
"$RC" "$TMP/payload.rc" -O coff -o "$TMP/payload.res.o"
"$CXX" -O2 -mwindows -static -o "$HERE/MeowgicMeoultimateEdition-Setup.exe" \
  "$HERE/MeowgicMeoultimateInstaller.cpp" "$TMP/payload.res.o" \
  -lcomdlg32 -lshell32 -lgdi32 -lole32
echo "OK: $HERE/MeowgicMeoultimateEdition-Setup.exe"
