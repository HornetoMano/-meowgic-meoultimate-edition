# Meowgic Meoultimate Edition 1.13

**O pacote definitivo de mods para o Meowgic** — jogue só no controle
Xbox, conjure magias sem microfone, recrute bots que pulam qualquer
quebra-cabeça, suba a torre infinita comprando buffs com ouro, enfrente
seu próprio clone obscuro… e colete as histórias que outros magos-gatos
deixaram perdidas pelo caminho.

Pacote de mods BepInEx para o **Meowgic (Steam AppID 4252290)**:

- **🎮 Meowstick Meoultimate — joystick Xbox completo:** mover e olhar só
  no controle, câmera 1ª/3ª pessoa no **R3**, figuras dos botões no padrão
  **Xbox Series** ao conectar (F11 alterna), **menu principal navegável
  pelo controle** (D-pad/stick seleciona, A confirma) e menus pelo stick
  como cursor (A/RT clica, D-pad rola).
- **🪄 Magias no player solo:** voz direta via microfone (Vosk com AGC) ou
  teclas **1–0 / F1–F6** pela pipeline real do jogo — sem servidor.
- **🤖 Bots companheiros com parkour preciso:** seguem você, lutam com IA
  humanizada e **pulam escadas e quebra-cabeças sem errar** (menu Insert,
  painel de magias F10).
- **👤 O Nemesis:** clone **totalmente preto** de você que surge em
  intervalos aleatórios (RNG), te caça com magias de ataque e, derrotado,
  derruba um **Pergaminho de Magia** de loot (**F12** invoca/bane).
- **🏰 Torre infinita + loja de buffs:** cada expedição é um andar mais
  difícil; a cada **10 andares**, buffs temporários (vida, dano,
  projéteis, mana, velocidade) à venda por ouro.
- **📜 Pergaminhos Perdidos:** rolos brilhantes pelas fases com **15
  histórias originais de magos-gatos** (*Senhor dos Anéis*, *Nárnia*,
  *Harry Potter*, *Warcraft*, *Warhammer Fantasy*) — pegar, equipar, ler
  e reler no diário (**J**).
- **🎲 Fases procedurais + 🧙 Criador de magias:** seeds customizadas
  (F9) e magias novas criadas in-game (F7), aplicadas a cada partida.

> 📋 Lista completa de mudanças e adições: **[CHANGELOG.md](CHANGELOG.md)**

O mod de joystick (este pacote) faz o Meowgic ser jogável só no controle
Xbox Series X|S, sem depender de WASD/mouse para se mover e olhar.

## O que foi entregue

```
meowgic-xbox-mod/
├── README.md                  ← este arquivo
├── research/
│   ├── research_steam_xbox.py       scraper reproduzível (Steam Storefront API)
│   ├── steam_xbox_games.json/.csv/.db   BASE DE DADOS (74 títulos, SQLite incluso)
│   ├── PATTERNS.md                  padrões Xbox extraídos dos jogos full support
│   └── meowgic-input-analysis.md    engenharia reversa do input do Meowgic
└── mod/
    ├── src/MeowgicXboxJoystick.cs   fonte do mod (BepInEx 5 + Harmony)
    ├── MeowgicXboxJoystick.dll      compilado e TESTADO no jogo
    ├── BepInExPack/                 BepInEx 5.4.23.3 win-x64 (já incluído)
    ├── build.sh / install.sh        compilar / instalar-desinstalar
    └── steam-input/README.md        alternativa sem mod (layout Steam Input)
```

## Resultado da pesquisa (base de dados)

- Consulta via API da loja (`controller_support` + categorias 18/28) de 74 títulos
  curados (ação 3ª pessoa, coop, corrida, luta… próximos do Meowgic).
- **62/74 têm suporte a controle Xbox** — 49 *full*, 13 *partial*.
  O Meowgic está nos 12 **sem** suporte: confirmado na API
  (`controller_support` vazio; categorias só Single-player/Co-op/etc.).
- Padrão dominante nos *full* (Elden Ring, Hogwarts Legacy, It Takes Two,
  Expedition 33, Forza Horizon 5…): **stick esquerdo move (analógico),
  stick direito câmera, A pula, L3/borda corre**, deadzone radial 0,125–0,20.
  Detalhes em `research/PATTERNS.md`. Reprodutível com
  `python3 research/research_steam_xbox.py` (regenera json/csv/db).

## Por que o Meowgic não responde ao joystick hoje

Engenharia reversa de `Assembly-CSharp.dll` (Unity 2022.3.62f3, Mono):
`ControllerPlayerCharacter.UpdateAxis()` lê WASD via `Input.GetKey(Remap(...))`
e só sobrescreve com `GetAxis("Horizontal"/"Vertical")` no layout padrão —
e esses eixos do InputManager são **só teclado** (a/d, w/s). Câmera lê
`Mouse X/Y`, pulo lê `GetKeyDown(KeyJump)`. Zero leitura de gamepad.
Análise completa em `research/meowgic-input-analysis.md`.

## O mod — mapa de controles

| Xbox Series | Ação no Meowgic |
|---|---|
| Stick esquerdo (+ D-pad) | Mover (magnitude = velocidade) |
| Stick direito | Câmera / mira |
| **A** | Pular |
| **L3** ou stick até a borda | Correr |
| **X** | Interagir (`KeyInteract`) |
| **R3** (click do stick direito) | Trocar câmera 1ª/3ª pessoa (`KeyView`) |
| **Y / RB** | Usar (`KeyUse`) |
| **B** | Soltar item (`KeyDrop`) |
| **LB** | Ponteiro (`KeyPointer`) |
| **Share** (botão central X\|S) | Push-to-talk — magia por voz continua no microfone |
| **Start/Menu** | Pausa/Esc |

Ao conectar o joystick, um HUD (canto inferior esquerdo) desenha as
**figuras dos botões no padrão Xbox Series** — letra colorida em botão
escuro com anel colorido (A verde, B vermelho, X azul, Y amarelo), LB/RB/R3
em pastilha, glifos de Menu (☰) e Share desenhados, sticks com seu
deslocamento e o botão acendendo ao apertar (**F11** alterna). Nos menus
(cursor visível/pausa), o **stick direito vira o cursor do mouse** (A/RT
clica, D-pad rola) para mexer nos menus só no controle. Correções da
v1.1: câmera sai do RB (que também disparava *Usar*) para o **R3**, pulo
respeita coyote-time/plataforma móvel, corrida pela borda usa a magnitude
crua do stick e o log de conexão não fica repetindo a cada 10 s.

Configurável em `BepInEx/config/com.local.meowgic.xboxjoystick.cfg`
(deadzone 0,18, sensibilidade da câmera 3,0, modo de sprint, "só joystick"
ligado por padrão). Sem controle conectado, o mod não interfere (volta ao teclado).

## Como instalar (já instalado e testado nesta máquina)

O mod **já foi instalado** na pasta do jogo
(`…/SteamLibrary/steamapps/common/Meowgic/BepInEx/plugins/`) e o teste via Proton
confirmou no log: `patches aplicados (UpdateAxis, GetAxis, ShouldJump, IsSprintingKey,
Input.GetKey*)`.

Para usar, faltam 2 ajustes de 1 minuto na Steam:

1. **Linux/Proton** — Propriedades → Opções de Inicialização:
   ```
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```
   (sem isso o Proton não injeta o BepInEx; no Windows não precisa)
2. Propriedades → Controle → *Substituir configuração*: **Desativar Steam Input**
   (evita o Steam traduzir o Xbox para WASD e duplicar com o mod).

Depois é só conectar o Xbox (USB/Bluetooth) e lançar o Meowgic pela Steam.
Conferir em `Meowgic/BepInEx/LogOutput.log` a linha
`[XboxJoystick] gamepad detectado: …`.

Reinstalar/remover: `mod/install.sh` e `mod/install.sh --uninstall`.
Recompilar: `mod/build.sh` (usa `mcs` + DLLs do próprio jogo).

## Limitações honestas

- Não havia um joystick físico conectado durante o teste: carregamento,
  patches e config foram validados no jogo real; o *feel* (sensibilidade/deadzone)
  pode precisar de ajuste fino no `.cfg` — é para isso que ele existe.
- Sob Proton, `Gamepad.current` (Input System/XInput) é o caminho principal;
  se um Proton não enxergar o controle, os botões seguem via fallback legacy
  (`JoystickButton0..9`) e a alternativa é a rota Steam Input
  (`mod/steam-input/README.md`).
- Mod de cliente apenas; nada é enviado a servidor. Em co-op, o movimento
  continua sincronizado pelo ObjectNet do jogo como antes.

---

## 🧙 Novo: magias de fantasia no player solo (`mod-solo-magias/`)

Mod separado (mesmo BepInEx) para jogar sozinho com as magias funcionando:

- **Por quê falhava:** a magia depende de voz via rede — `GameLogic.Ready()`
  exige `NetworkManager` ativo e o microfone só chega ao Vosk pelo
  Dissonance (sessão de rede). Offline/solo e contexto silencioso quebravam tudo.
- **O que faz:** patch em `Ready()` (≤1 jogador), feed direto de microfone
  16 kHz → Vosk sem rede (desliga sozinho em co-op) e **teclas de conjuração**
  `1–9/0` (magias de `fireballs[]`) + `F1–F6` (fly/stop/push/spark/…) usando a
  pipeline real do jogo (`LastSpell` + stamina + varinha).
- **Correções (v1.4.0):** teclas `1–9/0` e `F1–F6` restauradas no `.cfg`
  (estavam `None`/numpad — por isso nada saía da mão); cast com retry de 2,5 s +
  aviso em tela quando não conjura (varinha/stamina/pausa); regen de vida
  1%/s após 4 s sem dano, com log da fonte de cada dano recebido.
- Detalhes, instalação e limitações: **`mod-solo-magias/README.md`**.
  Testado no jogo real: log `patches aplicados (Ready, IsMagicButton)`.

---

## 🤖 Novo: bots companheiros + painel de magias (`mod-bots/`)

- **Bots** gatos-jogador spawnados via `NetworkInstantiate` do prefab do jogador:
  seguem você em órbita, pulam obstáculos, miram no inimigo mais perto e
  conjuram de verdade (`FireFireball` + stamina). Menu com **`Insert`**
  (contagem 0–3, distância, velocidade, intervalo/chance de cast, regen).
  **IA humanizada (v1.3.0):** mira com erro/reação, virada limitada, strafe em
  combate, alvo grudento, separação entre bots e passeio com o líder parado.
- **Visibilidade (v1.2.1):** bots forçados na layer 0 como jogadores remotos
  (`ForceBotsVisible`) — sem isso nasciam “Active” na layer 15 e não apareciam
  na visão em 3ª pessoa.
- **Painel lateral** (`F10`): magias coletadas (`usedSpells` × `fireballs[]`)
  com ✓/○, nome em PT, atalho 1–0, progresso X/Y e o que a voz está ouvindo.
- Detalhes: **`mod-bots/README.md`**.

---

## 🎲 Novo: gerador procedural de fases (`mod-procedural/`)

O jogo já gera as fases proceduralmente (`GeneratorPathBuilder` + seed
replicada `GameLogic.Seed`); este mod expõe isso num menu (**`F9`**):

- **Seed customizada** (qualquer int, sorteio, incrementar por level): aplicada
  no servidor via `_NewSeedServer` e **replicada** — funciona até em coop com
  cliente sem mod. Expande o sorteio vanilla (1–99) para qualquer seed.
- **Parâmetros de geração**: nº de caminhos, fator de comprimento/inimigos,
  `MaxEnemies`/`EnemyDistance`/`decorCount` e remix de pesos dos tiles.
  Fora da seed, tiles não são networked — em coop exigem o mod com a mesma
  config em todos os clientes.
- **Destravar a aleatoriedade (v1.1.0):** os paths vivem fora da hierarquia do
  builder e a sequência dos levels de campanha é fixa (entries de 1 path ou
  `noRandom`) — o mod agora coleta os paths pelos arrays do builder, embaralha
  a sequência pela seed e reaplica os ajustes a cada ativação de level.
- Detalhes e limitações: **`mod-procedural/README.md`**; engenharia reversa em
  `research/meowgic-procedural-generation.md`. Testado: carga junto aos outros
  mods sem erros, config gerada.
- **Torre infinita (`mod-torre/`, menu `F8`):** cada expedição completa é o
  próximo andar — inimigos, distância de spawn, comprimento e ouro escalam por
  andar; morrer encerra a run (recorde salvo). A cada 10 andares abre a
  **loja de buffs temporários** (vida/dano/projéteis/mana/velocidade por
  60–120 s, pagos em ouro). Ver `mod-torre/README.md`.
- **Criador de magias (`mod-criador-magias/`, menu `F7`):** cria magias novas
  in-game clonando templates `Fireball` existentes (dano, contagem, explosão,
  tipo, efeitos, chapéu), salvas em `custom-spells.json` e aplicadas a cada
  partida — com tecla própria e frase de voz. Ver `mod-criador-magias/README.md`.

---

## 👤 Novo: o Nemesis — clone obscuro que te caça (`mod-nemesis/`)

Sim, dá para ter um "nemesis" no Meowgic: o mesmo spawn dos bots
(`NetworkInstantiate` do prefab do jogador) cria um gato idêntico a você —
este mod copia sua aparência e **pinta tudo de preto** (pelagem, manchas,
pele, chapéu e olhos), equipa-o **só com magias de ataque** (`fireballs[]`
com dano > 0, sem cosméticos de chapéu e sem DLC) e o faz caçar você com
strafe e pulo de obstáculos.

Ele aparece em **intervalos sorteados por RNG** (1ª visita 45–120 s;
depois 120–300 s entre visitas — configurável), surge atrás de você com
aviso ("Um gato preto te observa das sombras..."), fica `ActiveSeconds`
(90 s) ou até ser derrotado, e some. **`F12`** invoca/bane na hora; HUD
mostra a vida dele. Vida = gato + bônus (padrão 160). Convive com o
anti-friendly-fire do mod solo (compensa o dano numérico nos dois sentidos
quando aquele modo está ligado). Derrotado, derruba um **Pergaminho de
Magia** (loot): pegar com Interagir aprende+conjura uma magia de ataque
aleatória e dá +75 de ouro para a loja da torre.

Detalhes e limitações: **`mod-nemesis/README.md`**.

---

## 📜 Novo: Pergaminhos Perdidos (`mod-pergaminhos/`)

Rolos brilhantes flutuando pelo caminho (3 por fase, posições RNG): passar
perto e apertar **Interagir** (E / **X no Xbox**) **equipa** o pergaminho
(miniatura na câmera) e abre a leitura em janela de pergaminho. São
**15 histórias originais de magos-gatos** que andaram por aquelas fases
antes de você — 3 por universo: *Senhor dos Anéis*, *As Crônicas de Nárnia*,
*Harry Potter*, *Warcraft* e *Warhammer Fantasy* — sorteadas sem repetição,
relidas pelo diário (**J**) e com progresso salvo entre sessões.

Detalhes e limitações: **`mod-pergaminhos/README.md`**.
