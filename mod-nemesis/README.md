# Meowgic — Nemesis (clone preto)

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
- **Visibilidade corrigida:** preto puro (0,0,0) sumia no escuro das
  fases — agora são pretos muito escuros porém legíveis, **olhos
  vermelhos** (brilhantes por padrão), **luz roxa grudada** nele, nome
  `NEMESIS` em vermelho, skin forçada na layer 0 **todo frame** (como os
  bots) e renderers reabilitados na varredura. O spawn também é validado
  (nada de nascer dentro de parede ou sem visada) e, se ele cair para
  baixo do mundo ou travar longe, é reposicionado atrás de você.
- **Só conjura ataque:** filtra `fireballs[]` por `damage > 0` (cura é `-5`,
  fica fora), sem `FireballActivateHat` (chapéus cosméticos) e sem
  `SupporterPack` (DLC). Mira no seu peito com erro pequeno, mantendo
  ~7 m de distância e strafando; se você fugir/morrer, ele caça inimigos.
- **Aparece por RNG:** 1ª visita após sorteio de 45–120 s; próximas após
  sorteio de 120–300 s (configurável). Surge atrás de você, a ~15 m, com
  aviso de 6 s ("Um gato preto te observa das sombras..."). Fica até
  `ActiveSeconds` (90 s), morrer para suas magias, ou você apertar **F12**
  (invoca/bane na hora).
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
