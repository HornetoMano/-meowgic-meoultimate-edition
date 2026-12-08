#!/usr/bin/env python3
"""Meowgic Meoultimate Edition 1.1 - instalador Linux (grafico, Tkinter).

Instalador grafico equivalente ao .exe do Windows: detecta a pasta do
Meowgic, copia BepInEx + os 8 mods e mostra o log na tela.
Sem display (so terminal), cai para o modo texto automaticamente.
"""
import os
import shutil
import subprocess
import sys

TITLE = "Meowgic Meoultimate Edition 1.1 - Instalador"
MOD_DLLS = [
    "MeowgicXboxJoystick.dll", "MeowgicSoloMagias.dll", "MeowgicBots.dll",
    "MeowgicProcedural.dll", "MeowgicTower.dll", "MeowgicSpellForge.dll",
    "MeowgicNemesis.dll", "MeowgicPergaminhos.dll",
]


def here():
    return os.path.dirname(os.path.abspath(__file__))


def root_dir():
    h = here()
    # repo: ../mod ; pacote .run: a propria pasta contem BepInExPack/ e plugins/
    if os.path.isdir(os.path.join(h, "BepInExPack")):
        return h
    return h if os.path.isdir(os.path.join(h, "mod")) else os.path.dirname(h)


def pack_dir():
    r = root_dir()
    cand = os.path.join(r, "BepInExPack")
    if os.path.isfile(os.path.join(cand, "winhttp.dll")):
        return cand
    return os.path.join(r, "mod", "BepInExPack")


def find_game():
    user = os.path.expanduser("~")
    cands = [
        os.path.join(user, ".local/share/Steam/steamapps/common/Meowgic"),
        os.path.join(user, ".steam/steam/steamapps/common/Meowgic"),
        os.path.join(user, ".var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/common/Meowgic"),
        "/mnt/SteamLibrary/steamapps/common/Meowgic",
    ]
    try:
        for base in ("/run/media", "/media"):
            if os.path.isdir(base):
                for u in os.listdir(base):
                    cands.append(os.path.join(base, u, "x", "SteamLibrary/steamapps/common/Meowgic"))
    except OSError:
        pass
    flat = []
    for c in cands:
        flat.append(c.replace("/x/", "/"))
    for c in flat:
        if os.path.isfile(os.path.join(c, "Meowgic.exe")):
            return c
    # libraryfolders.vdf
    import re
    for vdf in (
        os.path.join(user, ".local/share/Steam/steamapps/libraryfolders.vdf"),
        os.path.join(user, ".steam/steam/steamapps/libraryfolders.vdf"),
    ):
        if os.path.isfile(vdf):
            try:
                txt = open(vdf, encoding="utf-8", errors="ignore").read()
            except OSError:
                continue
            for p in re.findall(r'"path"\s*"([^"]+)"', txt):
                cand = os.path.join(p.replace("\\", "/"), "steamapps/common/Meowgic")
                if os.path.isfile(os.path.join(cand, "Meowgic.exe")):
                    return cand
    return ""


def locate_dll(name):
    h, r = here(), root_dir()
    for cand in (os.path.join(h, "plugins", name), os.path.join(h, name), os.path.join(r, "mod", name),
                 os.path.join(r, "mod-solo-magias", name), os.path.join(r, "mod-bots", name),
                 os.path.join(r, "mod-procedural", name), os.path.join(r, "mod-torre", name),
                 os.path.join(r, "mod-criador-magias", name), os.path.join(r, "mod-nemesis", name),
                 os.path.join(r, "mod-pergaminhos", name)):
        if os.path.isfile(cand):
            return cand
    return ""


def do_install(game, log):
    if not game or not os.path.isfile(os.path.join(game, "Meowgic.exe")):
        log("ERRO: Meowgic.exe nao encontrado em: " + (game or "(vazio)"))
        return False
    log("Instalando em: " + game)
    pack = pack_dir()
    bepinex = os.path.join(game, "BepInEx")
    plugins = os.path.join(bepinex, "plugins")
    if not os.path.isfile(os.path.join(bepinex, "core", "BepInEx.dll")):
        if not os.path.isfile(os.path.join(pack, "winhttp.dll")):
            log("ERRO: BepInExPack nao encontrado.")
            return False
        log("BepInEx nao encontrado - instalando pack base...")
        os.makedirs(os.path.join(bepinex, "core"), exist_ok=True)
        os.makedirs(plugins, exist_ok=True)
        for f in ("winhttp.dll", "doorstop_config.ini", ".doorstop_version"):
            src = os.path.join(pack, f)
            if os.path.isfile(src):
                shutil.copy2(src, os.path.join(game, f))
        shutil.copytree(os.path.join(pack, "BepInEx", "core"),
                        os.path.join(bepinex, "core"), dirs_exist_ok=True)
    else:
        log("BepInEx ja instalado - reutilizando.")
        os.makedirs(plugins, exist_ok=True)
    ok = 0
    for name in MOD_DLLS:
        src = locate_dll(name)
        if src:
            shutil.copy2(src, os.path.join(plugins, name))
            ok += 1
            log("  OK  " + name)
        else:
            log("  AVISO: " + name + " nao encontrado (pulando)")
    log("Mods copiados: %d de 8" % ok)
    log("")
    log("IMPORTANTE (Proton): WINEDLLOVERRIDES=\"winhttp=n,b\" %command%")
    log("nas Opcoes de Inicializacao da Steam, e 'Desativar Steam Input'")
    log("em Propriedades > Controle (com controle Xbox).")
    log("Pronto - abra o Meowgic pela Steam!")
    return ok > 0


def do_uninstall(game, log):
    if not game or not os.path.isfile(os.path.join(game, "Meowgic.exe")):
        log("ERRO: selecione a pasta correta do jogo.")
        return
    plugins = os.path.join(game, "BepInEx", "plugins")
    for name in MOD_DLLS:
        try:
            os.remove(os.path.join(plugins, name))
        except OSError:
            pass
    log("Mods removidos de BepInEx/plugins (BepInEx mantido).")


def run_gui():
    import tkinter as tk
    from tkinter import filedialog, messagebox

    root = tk.Tk()
    root.title(TITLE)
    root.geometry("620x430")
    tk.Label(root, text="Meowgic Meoultimate Edition 1.1", font=("TkDefaultFont", 13, "bold")).pack(anchor="w", padx=12, pady=(10, 2))
    tk.Label(root, text="Pasta do jogo (onde está Meowgic.exe):").pack(anchor="w", padx=12)
    pathvar = tk.StringVar(value=find_game())
    row = tk.Frame(root)
    row.pack(fill="x", padx=12, pady=4)
    tk.Entry(row, textvariable=pathvar).pack(side="left", fill="x", expand=True)

    def browse():
        d = filedialog.askdirectory(title="Selecione a pasta do Meowgic")
        if d:
            pathvar.set(d)

    tk.Button(row, text="Procurar...", command=browse).pack(side="left", padx=6)
    logbox = tk.Text(root, height=13, state="disabled")
    logbox.pack(fill="both", expand=True, padx=12, pady=8)

    def log(msg):
        logbox.config(state="normal")
        logbox.insert("end", msg + "\n")
        logbox.see("end")
        logbox.config(state="disabled")

    btns = tk.Frame(root)
    btns.pack(fill="x", padx=12, pady=(0, 10))

    def install():
        log("Instalando...")
        ok = do_install(pathvar.get().strip(), log)
        messagebox.showinfo("Pronto", "Instalação concluída!" if ok else "Falha - veja o log.")

    def uninstall():
        do_uninstall(pathvar.get().strip(), log)
        messagebox.showinfo("Pronto", "Mods removidos.")

    tk.Button(btns, text="Desinstalar mods", command=uninstall).pack(side="left")
    tk.Button(btns, text="Instalar / Atualizar", command=install).pack(side="left", padx=8)
    tk.Button(btns, text="Fechar", command=root.destroy).pack(side="left")
    log("Selecione a pasta do Meowgic (detectada automaticamente se encontrada).")
    if pathvar.get():
        log("Pasta detectada: " + pathvar.get())
    root.mainloop()
    return 0


def run_cli():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    game = args[0] if args else find_game()
    if "--uninstall" in sys.argv:
        do_uninstall(game, print)
        return 0
    if not game:
        print("Meowgic nao encontrado. Uso: gui-install.py [/caminho/para/o/Meowgic]")
        return 1
    ok = do_install(game, print)
    return 0 if ok else 1


if __name__ == "__main__":
    if os.environ.get("DISPLAY"):
        try:
            sys.exit(run_gui())
        except Exception:
            pass  # sem display util: cai para o terminal
    sys.exit(run_cli())
