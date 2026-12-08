#!/usr/bin/env bash
# Meowgic Meoultimate Edition 1.1 - instalador Linux (terminal)
# Instala BepInEx 5 + os 8 mods na pasta do Meowgic (Steam/Proton).
#
# Uso:
#   ./install-linux.sh [/caminho/para/o/Meowgic]
#   ./install-linux.sh --uninstall [/caminho/para/o/Meowgic]
#   ./install-linux.sh --detect          (so mostra onde o jogo foi encontrado)
#
# Sem argumento, procura a pasta padrao da Steam Library (inclusive drives
# montados em /run/media) e instala direto.
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
# quando rodado de dentro do pacote extraido, os arquivos estao ao lado;
# quando rodado do repositorio, estao em ../mod etc. (mesma logica dos install.sh)
ROOT="$HERE"
[ -d "$HERE/mod" ] || ROOT="$(dirname "$HERE")"

note() { echo "==> $*"; }
err()  { echo "ERRO: $*" >&2; }

find_game() {
    local cand
    for cand in \
        "/run/media/$USER"/*/SteamLibrary/steamapps/common/Meowgic \
        "$HOME/.local/share/Steam/steamapps/common/Meowgic" \
        "$HOME/.steam/steam/steamapps/common/Meowgic" \
        "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/common/Meowgic" \
        "$HOME/SteamLibrary/steamapps/common/Meowgic" \
        "/mnt/SteamLibrary/steamapps/common/Meowgic" \
        "/media/$USER"/*/SteamLibrary/steamapps/common/Meowgic; do
        if [ -f "$cand/Meowgic.exe" ]; then echo "$cand"; return 0; fi
    done
    # libraryfolders.vdf (parse simples)
    local vdf
    for vdf in "$HOME/.local/share/Steam/steamapps/libraryfolders.vdf" \
               "$HOME/.steam/steam/steamapps/libraryfolders.vdf"; do
        [ -f "$vdf" ] || continue
        while IFS= read -r p; do
            [ -n "$p" ] || continue
            p="${p//\\//}"
            if [ -f "$p/steamapps/common/Meowgic/Meowgic.exe" ]; then
                echo "$p/steamapps/common/Meowgic"; return 0
            fi
        done < <(grep -o '"path"[[:space:]]*"[^"]*"' "$vdf" 2>/dev/null | sed 's/.*"\([^"]*\)"$/\1/')
    done
    return 1
}

GAME=""
MODE="install"
for a in "$@"; do
    case "$a" in
        --uninstall) MODE="uninstall" ;;
        --detect)    MODE="detect" ;;
        *)           GAME="$a" ;;
    esac
done

if [ -z "$GAME" ]; then
    GAME="$(find_game || true)"
fi

if [ "$MODE" = "detect" ]; then
    if [ -n "$GAME" ] && [ -f "$GAME/Meowgic.exe" ]; then
        echo "$GAME"
        exit 0
    fi
    err "Meowgic nao encontrado. Passe o caminho: $0 /caminho/para/o/Meowgic"
    exit 1
fi

if [ -z "$GAME" ] || [ ! -f "$GAME/Meowgic.exe" ]; then
    err "Meowgic.exe nao encontrado${GAME:+ em: $GAME}."
    err "Passe o caminho da pasta do jogo: $0 /caminho/para/o/Meowgic"
    exit 1
fi

PLUGINS="$GAME/BepInEx/plugins"
MOD_DLLS="MeowgicXboxJoystick.dll MeowgicSoloMagias.dll MeowgicBots.dll MeowgicProcedural.dll MeowgicTower.dll MeowgicSpellForge.dll MeowgicNemesis.dll MeowgicPergaminhos.dll"

if [ "$MODE" = "uninstall" ]; then
    note "Removendo os 8 mods de $PLUGINS ..."
    for d in $MOD_DLLS; do rm -f "$PLUGINS/$d"; done
    note "OK: mods removidos (BepInEx mantido). Para remover tudo: apague \$GAME/BepInEx, winhttp.dll e doorstop_config.ini."
    exit 0
fi

note "Instalando Meowgic Meoultimate Edition 1.1 em: $GAME"

# --- BepInEx base (so se ainda nao houver) ---
PACK="$ROOT/mod/BepInExPack"
if [ ! -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
    note "BepInEx nao encontrado - instalando pack base..."
    [ -f "$PACK/winhttp.dll" ] || { err "BepInExPack nao encontrado em $PACK"; exit 1; }
    mkdir -p "$GAME/BepInEx/core" "$PLUGINS"
    cp "$PACK/winhttp.dll" "$PACK/doorstop_config.ini" "$GAME/"
    [ -f "$PACK/.doorstop_version" ] && cp "$PACK/.doorstop_version" "$GAME/" || true
    cp -r "$PACK/BepInEx/core/." "$GAME/BepInEx/core/"
else
    note "BepInEx ja instalado - reutilizando."
    mkdir -p "$PLUGINS"
fi

# --- os 8 mods (payload ao lado OU pastas do repositorio) ---
ok=0; fail=0
for d in $MOD_DLLS; do
    src=""
    for cand in "$HERE/$d" "$ROOT/mod/$d" \
                "$ROOT/mod-solo-magias/$d" "$ROOT/mod-bots/$d" \
                "$ROOT/mod-procedural/$d" "$ROOT/mod-torre/$d" \
                "$ROOT/mod-criador-magias/$d" "$ROOT/mod-nemesis/$d" \
                "$ROOT/mod-pergaminhos/$d"; do
        [ -f "$cand" ] && src="$cand" && break
    done
    if [ -n "$src" ]; then
        cp "$src" "$PLUGINS/" && ok=$((ok+1)) || fail=$((fail+1))
    else
        echo "  AVISO: $d nao encontrado (pulando)"; fail=$((fail+1))
    fi
done
note "Mods copiados: $ok de 8${fail:+ (falhas/ausentes: $fail)}"

cat <<'EOF'

IMPORTANTE (Linux/Proton): sem o override abaixo o BepInEx nao injeta.
  Steam > Meowgic > Engrenagem > Propriedades > Opcoes de Inicializacao:
    WINEDLLOVERRIDES="winhttp=n,b" %command%

Controle Xbox: Propriedades > Controle > Substituir configuracao:
  'Desativar Steam Input' (evita WASD duplicado; o mod le o Xbox direto).

Depois lance o jogo pela Steam. Log: BepInEx/LogOutput.log
Teclas: F7 criador, F8 torre, F9 procedural, F10 painel de magias (bots),
F12 invoca/bane o Nemesis, Insert menu dos bots, Home loja de buffs, J diario.
EOF
note "Pronto."
