# Instaladores — Windows e Linux

## Artefatos

| Arquivo | Plataforma | Como usar |
|---|---|---|
| `MeowgicMeoultimateEdition-<versao>-Setup.exe` | Windows (x64) | Duplo-clique; detecta a pasta do Meowgic pela Steam e instala BepInEx + os 8 mods |
| `MeowgicMeoultimateEdition-<versao>.run` | Linux | Duplo-clique (gráfico) ou `./MeowgicMeoultimateEdition-<versao>.run [/caminho/Meowgic]` |
| `install-linux.sh` | Linux (terminal) | `./install-linux.sh [/caminho/Meowgic]` · `--uninstall` · `--detect` |

Os três são **auto-contidos**: o payload (BepInExPack + as 8 DLLs compiladas)
vai embutido no executável — não precisa do repositório ao lado.

## ⚠️ REGRA OBRIGATÓRIA — recompilar a cada atualização

**Sempre que houver qualquer atualização do mod, recompile os instaladores
de Windows e Linux antes de commitar/publicar** — os instaladores nunca
podem ficar para trás do código (DLL velha embutida = bug silencioso).

Checklist de release:

1. Compilar os mods: `./build.sh` em cada pasta (`mod`, `mod-solo-magias`,
   `mod-bots`, `mod-procedural`, `mod-torre`, `mod-criador-magias`,
   `mod-nemesis`, `mod-pergaminhos`).
2. Bump de versão no `CHANGELOG.md` + título (`1.0x` → próxima) e no
   `README.md` raiz.
3. **Recompilar os instaladores:**
   ```bash
   cd installer
   ./build.sh         # Windows (.exe, mingw-w64) -> MeowgicMeoultimateEdition-Setup.exe
   ./build-linux.sh   # Linux (.run)               -> MeowgicMeoultimateEdition-<versao>.run
   ```
4. Smoke-test rápido dos dois (ver abaixo).
5. Commit + push, ZIP novo na home e assets da Release com
   `gh release upload <versao> <zip> <exe> <run> install-linux.sh --clobber`.

## Smoke-test mínimo

```bash
# Linux (.run, modo texto numa pasta falsa)
mkdir -p /tmp/fakegame/Meowgic_Data && touch /tmp/fakegame/Meowgic.exe
DISPLAY= ./MeowgicMeoultimateEdition-<versao>.run /tmp/fakegame   # espera: 8 de 8

# Linux (terminal)
./install-linux.sh /tmp/fakegame                                  # espera: 8 de 8
./install-linux.sh --uninstall /tmp/fakegame                      # plugins vazio

# Windows: abrir o .exe sob Wine e conferir a janela; o recurso RCDATA
# (payload) pode ser conferido com:
x86_64-w64-mingw32-objdump -x MeowgicMeoultimateEdition-Setup.exe | grep -A3 ".rsrc"
```

## Fontes

- `MeowgicMeoultimateInstaller.cpp` — instalador Windows (Win32 GUI).
- `gui-install.py` — instalador Linux gráfico (Tkinter; cai para texto sem display).
- `install-linux.sh` — instalador Linux de terminal (detecta Steam Library).
- `build.sh` / `build-linux.sh` — geram o payload e compilam cada executável.
