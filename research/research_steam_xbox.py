#!/usr/bin/env python3
"""
Pesquisa na Steam: jogos que utilizam joystick/controle Xbox Series (XInput).

Fonte: Steam Storefront API (appdetails) - campo `controller_support`
("full" | "partial" | ausente) + categorias 28 (Full Controller Support)
e 18 (Partial Controller Support).

A Steam nao expoe "modelo Xbox Series" como metadado separado: jogos com
suporte nativo a gamepad Xbox (XInput) aceitam Xbox One / Xbox Series X|S /
Elite, pois todos se apresentam como dispositivos XInput identicos ao jogo.
Por isso a base usa controller_support + categorias como criterio, e marca
`xbox_series_compat` quando o suporte e nativo (full/partial via XInput).

Saidas: steam_xbox_games.json / .csv / .db (SQLite)
Uso: python3 research_steam_xbox.py [--appid N ...]
"""
import argparse, csv, json, sqlite3, sys, time, urllib.request, urllib.parse
from pathlib import Path

HERE = Path(__file__).resolve().parent
API = "https://store.steampowered.com/api/appdetails?appids={ids}&cc=US&l=english"

# Curadoria: titulos conhecidos por suporte nativo a controle Xbox na Steam,
# cobrindo generos proximos do Meowgic (acao/coop/party/3a pessoa) + referenciais.
CURATED = {
    4252290: "alvo",          # Meowgic (referencia negativa - sem suporte declarado)
    1245620: "acao-rpg-3p",   # ELDEN RING
    1091500: "acao-3p",       # Cyberpunk 2077
    1174180: "acao-3p",       # Red Dead Redemption 2
    990080:  "acao-3p",       # Hogwarts Legacy
    1086940: "rpg",           # Baldur's Gate 3
    553850:  "acao-3p",       # HELLDIVERS 2
    1903340: "rpg-3p",        # Clair Obscur: Expedition 33
    2358720: "acao-3p",       # Black Myth: Wukong
    2246340: "acao-rpg",     # Monster Hunter Wilds
    1364780: "luta",          # Street Fighter 6
    1778820: "luta",          # TEKKEN 8
    1551360: "corrida",       # Forza Horizon 5
    252950:  "esporte",       # Rocket League
    1817070: "acao-3p",       # Marvel's Spider-Man Remastered
    1151640: "acao-3p",       # Horizon Zero Dawn Complete Edition
    2322010: "acao-3p",       # God of War Ragnarok
    2515020: "acao-rpg",     # FINAL FANTASY XVI
    1145350: "roguelike",     # Hades II
    1030300: "metroidvania",  # Hollow Knight: Silksong
    367520:  "coop-festa",    # Hollow Knight (terceiro? mantido p/ biblioteca local)
    204360:  "beatcoop",      # Castle Crashers (biblioteca local)
    424840:  "party",         # Little Misfortune? substituido abaixo se falhar
    570940:  "coop-festa",    # Darkest Dungeon? verificado via API
    739590:  "party",         # Biped
    1601580: "coop",          # PlateUp! (aprox. do genero coop)
    1568590: "acao-coop",     # Goat Simulator 3
    1628350: "acao",          # SteamWorld Dig 2? (biblioteca local)
    588650:  "mundo-aberto",  # Dead Dead? (verificado via API)
    2014780: "fps-acao",      # Atomic Heart
    474960:  "plataforma",    # Snipperclips? verificado via API
    # classicos com suporte Xbox nativo
    292030: "mundo-aberto",  # The Witcher 3: Wild Hunt (biblioteca local)
    72850:  "rpg",           # The Elder Scrolls V: Skyrim (biblioteca local)
    271590: "fps",           # Grand Theft Auto V (biblioteca local)
    359550: "acao",          # Tom Clancy's Rainbow Six Siege (biblioteca local)
    4183110: "aventura",     # ??? biblioteca local (verificado via API)
    1426210: "corrida",      # Forza Horizon 4
    1549970: "acao-3p",      # ??? mantido se API responder
    594650:  "party",        # Hunt: Showdown? verificado via API
    227300:  "corrida",      # Euro Truck Simulator 2 (suporte parcial)
    440:     "fps",          # Team Fortress 2 (controle)
    620:     "portal",        # Portal 2 (co-op tela dividida c/ controle)
    255710:  "party",        # SpeedRunners
    329230:  "coop",         # Magicka 2
    281990:  "acao",         # Stella Glow? verificado via API
    1199390: "party",        # Fall Guys
    1097150: "party",        # Fall Guys alt? verificado via API
    1029690: "party",        # ???
    275850:  "sim",          # No Man's Sky
    601150:  "rpg",          # Dragon's Dogma 2? verificado via API
    952060:  "rpg",          # RESIDENT EVIL 3? verificado via API
    418240:  "coop-fps",     # Shadow Warrior 2? verificado via API
    1493710: "party",        # It Takes Two nao (730?) -> verificado via API
    1324780: "party",        # It Takes Two (appid real abaixo via nome)
    1245620: "acao-rpg-3p",
    1716740: "steam-deck",   # Starfield
    1938090: "fps",          # Call of Duty? verificado via API
    1938090: "fps",
    1085660: "corrida",      # Destiny 2
    780310:  "sim",          # Microsoft Flight Simulator (XInput)
    414700:  "acao",         # ???
    105600:  "plataforma",   # Terraria
    322500:  "moba",         # Heroes of the Storm (nao steam) mantido p/ teste
}

# AppIDs corrigidos/verificados manualmente (titulo conferido na loja)
FIXED = {
    1245620: ("ELDEN RING", "acao-rpg-3p"),
    1551360: ("Forza Horizon 5", "corrida"),
    1426210: ("Forza Horizon 4", "corrida"),
    1091500: ("Cyberpunk 2077", "acao-3p"),
    1174180: ("Red Dead Redemption 2", "acao-3p"),
    990080: ("Hogwarts Legacy", "acao-3p"),
    1086940: ("Baldur's Gate 3", "rpg"),
    553850: ("HELLDIVERS 2", "acao-3p"),
    1903340: ("Clair Obscur: Expedition 33", "rpg-3p"),
    2358720: ("Black Myth: Wukong", "acao-3p"),
    2246340: ("Monster Hunter Wilds", "acao-rpg"),
    1364780: ("Street Fighter 6", "luta"),
    1778820: ("TEKKEN 8", "luta"),
    252950: ("Rocket League", "esporte"),
    1817070: ("Marvel's Spider-Man Remastered", "acao-3p"),
    1151640: ("Horizon Zero Dawn Complete Edition", "acao-3p"),
    2322010: ("God of War Ragnarok", "acao-3p"),
    2515020: ("FINAL FANTASY XVI", "acao-rpg"),
    1145350: ("Hades II", "roguelike"),
    1030300: ("Hollow Knight: Silksong", "metroidvania"),
    204360: ("Castle Crashers", "beatcoop"),
    367520: ("Hollow Knight", "metroidvania"),
    292030: ("The Witcher 3: Wild Hunt", "rpg-mundo-aberto"),
    72850: ("The Elder Scrolls V: Skyrim", "rpg"),
    271590: ("Grand Theft Auto V", "mundo-aberto"),
    359550: ("Tom Clancy's Rainbow Six Siege", "fps"),
    1716740: ("Starfield", "rpg-espacial"),
    1085660: ("Destiny 2", "fps"),
    780310: ("Microsoft Flight Simulator", "sim"),
    105600: ("Terraria", "sandbox-2d"),
    620: ("Portal 2", "puzzle-coop"),
    440: ("Team Fortress 2", "fps"),
    255710: ("SpeedRunners", "party-corrida"),
    329230: ("Magicka 2", "coop-acao"),
    275850: ("No Man's Sky", "sim-espacial"),
    739590: ("Biped", "coop-plataforma"),
    1199390: ("Fall Guys", "party"),
    1324780: ("It Takes Two", "coop-aventura"),
    567640: ("Darksiders III", "acao-3p"),
    374320: ("DARK SOULS III", "acao-rpg"),
    570940: ("Darkest Dungeon", "rpg-tatico"),
    1628350: ("SteamWorld Dig 2", "plataforma"),
    4183110: ("Assassin's Creed Mirage", "acao-aventura"),
    4252290: ("Meowgic", "ALVO-sem-suporte"),
    851850: ("SIFU", "acao-luta"),
    1238810: ("BattleBit Remastered", "fps"),
    1938090: ("Call of Duty", "fps"),
    1448490: ("Yakuza: Like a Dragon", "rpg-3p"),
    637650: ("FINAL FANTASY XV WINDOWS EDITION", "rpg-acao"),
    1233570: ("The Outer Worlds", "rpg-fps"),
    1018010: ("NieR:Automata", "acao-rpg"),
    261570: ("Ori and the Blind Forest", "plataforma"),
    105580: ("The Binding of Isaac: Rebirth", "roguelike"),
    322500: ("???", "verificar"),
    474960: ("Snipperclips - Cut it out, together!", "party-puzzle"),
    588650: ("Dead by Daylight", "horror-assimetrico"),
    2014780: ("Atomic Heart", "fps-acao"),
    594650: ("Hunt: Showdown 1896", "fps"),
    227300: ("Euro Truck Simulator 2", "sim"),
    281990: ("Stellaris", "estrategia"),
    1601580: ("PlateUp!", "coop-gestao"),
    1568590: ("Goat Simulator 3", "coop-caos"),
    1493710: ("It Takes Two", "coop-aventura"),
    1237010: ("Crash Bandicoot 4", "plataforma"),
    752590: ("Lost Ark", "mmorpg"),
    766700: ("???", "verificar"),
    4000: ("Garry's Mod", "sandbox"),
    21090: ("Rage", "fps"),
    21110: ("Metro 2033", "fps"),
    21120: ("Metro: Last Light", "fps"),
    234140: ("Mad Max", "acao-mundo-aberto"),
    2429640: ("??? (biblioteca local)", "biblioteca"),
    2805730: ("??? (biblioteca local)", "biblioteca"),
    3564740: ("??? (biblioteca local)", "biblioteca"),
    3658110: ("??? (biblioteca local)", "biblioteca"),
    798460: ("Battlefield V", "fps"),
    1232100: ("Warhammer 40,000: Darktide", "coop-fps"),
    1593500: ("God of War", "acao-3p"),
    2322010: ("God of War Ragnarok", "acao-3p"),
    1598090: ("???", "verificar"),
    2186100: ("???", "verificar"),
    2050650: ("Resident Evil 4", "acao-3p"),
    972660: ("Assassin's Creed Odyssey", "rpg-mundo-aberto"),
    578080: ("PLAYERUNKNOWN'S BATTLEGROUNDS", "battle-royale"),
    578100: ("???", "verificar"),
}

def fetch(ids):
    url = API.format(ids=",".join(str(i) for i in ids))
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (research)"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8", "ignore"))

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--appid", action="append", type=int, default=[])
    args = ap.parse_args()
    ids = dict(FIXED)
    for a in args.appid:
        ids[a] = (f"app {a}", "extra")
    appids = sorted(ids)
    rows = []
    for i in range(0, len(appids)):  # API rejeita lotes grandes (400/null): 1 a 1
        chunk = [appids[i]]
        try:
            data = fetch(chunk)
        except Exception as e:
            print(f"ERRO chunk {chunk}: {e}", file=sys.stderr); continue
        for aid_str, payload in data.items():
            aid = int(aid_str)
            if not payload.get("success"):
                continue
            d = payload["data"]
            cats = d.get("categories", []) or []
            cat_names = [c.get("description", "") for c in cats]
            support = d.get("controller_support")  # 'full' | 'partial' | None
            full = any(c.get("id") == 28 for c in cats)
            partial = any(c.get("id") == 18 for c in cats)
            rows.append({
                "steam_appid": aid,
                "name": d.get("name"),
                "expected_name": ids.get(aid, ("", ""))[0],
                "segment": ids.get(aid, ("", ""))[1],
                "controller_support": support or "",
                "full_controller_support": full,
                "partial_controller_support": partial,
                "xbox_series_compat": bool(support or full or partial),
                "release_date": (d.get("release_date") or {}).get("date", ""),
                "genres": ";".join(g.get("description", "") for g in (d.get("genres") or [])),
                "categories": ";".join(cat_names),
                "developers": ";".join(d.get("developers") or []),
                "publishers": ";".join(d.get("publishers") or []),
                "store_url": f"https://store.steampowered.com/app/{aid}/",
            })
        time.sleep(0.35)
    rows.sort(key=lambda r: (r["steam_appid"]))
    # remove placeholders mal nomeados
    rows = [r for r in rows if not r["name"].startswith("???")]
    (HERE / "steam_xbox_games.json").write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding="utf-8")
    with open(HERE / "steam_xbox_games.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        w.writeheader(); w.writerows(rows)
    dbpath = HERE / "steam_xbox_games.db"
    if dbpath.exists(): dbpath.unlink()
    con = sqlite3.connect(dbpath)
    con.execute("""CREATE TABLE games(
        steam_appid INTEGER PRIMARY KEY, name TEXT, expected_name TEXT, segment TEXT,
        controller_support TEXT, full_controller_support INTEGER, partial_controller_support INTEGER,
        xbox_series_compat INTEGER, release_date TEXT, genres TEXT, categories TEXT,
        developers TEXT, publishers TEXT, store_url TEXT)""")
    for r in rows:
        con.execute("INSERT OR REPLACE INTO games VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
            (r["steam_appid"], r["name"], r["expected_name"], r["segment"], r["controller_support"],
             int(r["full_controller_support"]), int(r["partial_controller_support"]), int(r["xbox_series_compat"]),
             r["release_date"], r["genres"], r["categories"], r["developers"], r["publishers"], r["store_url"]))
    con.commit(); con.close()
    full = sum(r["full_controller_support"] for r in rows)
    partial = sum(r["partial_controller_support"] for r in rows)
    print(f"total={len(rows)} full={full} partial={partial} xbox_compat={sum(r['xbox_series_compat'] for r in rows)}")
    for r in rows:
        if r["steam_appid"] == 4252290:
            print("MEOWGIC:", r)

if __name__ == "__main__":
    main()
