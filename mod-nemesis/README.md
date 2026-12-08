# Meowgic — Nemesis (clone obscuro)

Mod BepInEx (`MeowgicNemesis.dll`): a cada visita, um clone **totalmente
preto** do seu gato surge nas sombras, te caça pela fase conjurando as
**magias de ataque** do jogo, e some (ou é derrotado). O intervalo entre
visitas é sorteado por **RNG** a cada ciclo.

## Dá pra ter um "nemesis" no Meowgic? Dá — e aqui está como

O jogo já prova isso em dois pontos (engenharia reversa de
`Assembly-CSharp.dll` + o `mod-bots`, que spawna gatos-companheiros):

1. **Spawn de clone:** `NetworkGameObject.NetworkInstantiate(playerPrefabToSpawn, pos)`
   cria um `ControllerPlayerCharacter` idêntico ao jogador (mesmo caminho dos
   bots). Ele nasce invisível (skin na layer 15), então forçamos o visual de
   jogador remoto (layer 0) como no mod-bots.
2. **Magias:** `FireFireball(owner, idx, pos, dir)` dispara qualquer magia de
   `fireballs[]` direto, sem voz/varinha (o que os bots já fazem).

Por cima disso, o nemesis:

- **Copia a sua aparência** (pele, chapéu, varinha — são `NetworkVariable`s
  `colorSkin/hat/colorHat/wand`, copiadas com `GetValue/SetValue`) e depois
  **pinta tudo de preto**: `color`, `colorStars`, `colorBody` e `colorEye`
  (olhos pretos também; `RedEyes=true` no config troca por vermelho-escuro).
  Nome na cabeça: `NEMESIS`.
- **Visibilidade corrigida (v1.2.0):** a causa real era o **spawn sobre o
  vazio** — o ponto atrás do jogador era sorteado com raycast de 30 m e, em
  tile flutuante, o Nemesis nascia no ar e caía para sempre (3.934
  reposicionamentos num log de sessão, nunca visível). Agora ele nasce
  **na altura do jogador, com chão validado a ≤2,5 m abaixo** (fallback ao
  lado, como os bots), o resgate só dispara sobre o vazio de verdade (com
  cooldown e log estrangulado) e a varredura de visibilidade roda a cada
  1 s (log `[Nemesis] visibilidade: skin layer X -> 0`). Pretos escuros
  porém legíveis, **olhos vermelhos**, **luz roxa grudada** nele e nome em
  vermelho continuam.
- **Modo agressivo (v1.5.0, `AggressiveMode` padrão ligado):** rajada de
  `CastVolleyCount` magias por cast (padrão 3, stamina por tiro), persegue
  sem abrir distância (cola em você), mira com erro quase zero, primeiro
  cast 0,7 s após aparecer, intervalo 1,7 s/95%, velocidade ×1,18 e
  virada 300°/s. Desligar volta ao duelo com strafe de conforto.
- **Só conjura ataque:** filtra `fireballs[]` por `damage > 0` (cura é `-5`,
  fica fora), sem `FireballActivateHat` (chapéus cosméticos) e sem
  `SupporterPack` (DLC). Se você fugir/morrer, ele caça inimigos.
- **aparece com 10% de chance:** a cada `SpawnCheckSeconds` (30 s) o mod
  rola `SpawnChancePercent` (padrão **10%**) — acertou, ele aparece;
  errou, reagenda. Após sumir/morrer há um respiro RNG de 120–300 s antes
  de voltar a rolar. Surge atrás de você, com chão validado, aviso de 6 s
  ("Um gato preto te observa das sombras..."). Fica até `ActiveSeconds`
  (90 s), morrer para suas magias, ou você apertar **F12** (invoca/bane na hora,
  ignorando a chance).
- **Vida:** `defaultHealth` do gato + `HealthBonus` (padrão +60 = 160),
  com regen configurável. HUD no canto: vida atual dele.
- **Loot — Pergaminho de Magia:** ao ser **derrotado** (não ao sumir/banir),
  ele derruba um pergaminho roxo-negro brilhante no lugar da morte
  (some em 60 s se ninguém pegar). Pegar com **Interagir (E/X)**: abre a
  leitura da página do grimório dele, **aprende** uma magia de ataque
  aleatória (`usedSpells`) e **conjurar ela na hora** (no inimigo mais
  perto ou para a frente), além de **+75 de ouro** (`AddMoney`) — o ouro
  cai bem na loja de buffs da torre a cada 10 andares.

## E o mod solo (anti-friendly-fire)?

O `mod-solo-magias` tem `NoFriendlyFire` que bloqueia magia "de jogador" em
jogador. Como o nemesis **é** um jogador para o jogo, ele não te machucaria
nem você machucaria ele por magia. Este mod detecta esse modo (lê
`CfgNoFriendlyFire` do mod solo por reflexão) e compensa no `HitFireball`:
aplica o dano numérico da magia uma vez por projétil nos dois sentidos,
via `Damage()` direto. Sem o mod solo, vale o dano vanilla.

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins
./install.sh --uninstall
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).
Config: `BepInEx/config/com.local.meowgic.nemesis.cfg`. Tecla: **F12**
(invoca/bane). Assistir no log: `[Nemesis] proximo aparecimento em ~Xs`.

## Limitações honestas

- Spawn exige **host** (`NetworkManager.IsRunningLogic`), como os bots:
  solo ou coop com você como host. Em coop, os clientes veem o nemesis
  (replica como jogador), mas a IA roda só no host.
- Ele é um jogador para o jogo: pode ser alvo de conquistas de PvP/coop
  (`ach_freeze`, `ach_healer` etc. olham o dono da magia) e inimigos podem
  bater nele como se fosse gente — é proposital, ele é um gato.
- A compensação do friendly-fire cobre o dano direto do projétil; efeitos
  de queimadura contínua (tick de `FireballThunder`) seguem bloqueados pelo
  mod solo quando ele está ligado.
- Compilado e instalado; confira em partida: ele surge atrás de você,
  conjura de verdade (log `[Nemesis] conjurou '...'`), e **F12** o bane.
