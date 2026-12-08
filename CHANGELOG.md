# Meowgic Meoultimate Edition 1.14

Histórico de mudanças e adições do pacote de mods do **Meowgic**
(Steam AppID 4252290). A versão atual é a **1.14**.

> **Versionamento:** a cada mudança, o último número incrementa
> (… → 1.12 → 1.13 → 1.14 → 1.15 …) e o título desta lista é atualizado junto.
> A 1.1 sucede a 1.08 (1.09 não foi publicada).
> **Instaladores:** a cada atualização, recompilar SEMPRE o instalador
> Windows (`.exe`) e o Linux (`.run` + `install-linux.sh`) — ver
> `installer/README.md`.

Mods que compõem o pacote:

| Mod | Pasta | Tecla principal |
|---|---|---|
| **Meowgic Meoultimate Edition** (joystick Xbox) | `mod/` | — (automático) · HUD: F11 |
| Magias de fantasia no player solo | `mod-solo-magias/` | 1–0, F1–F6 |
| Bots companheiros + painel de magias | `mod-bots/` | Insert, F10 |
| Gerador procedural de fases | `mod-procedural/` | F9 |
| Torre infinita (andares) + loja de buffs | `mod-torre/` | F8, Home |
| Criador de magias | `mod-criador-magias/` | F7 |
| **Nemesis (clone obscuro)** | `mod-nemesis/` | F12 |
| **Pergaminhos Perdidos** | `mod-pergaminhos/` | J (diário) |

---

## 1.14 — atual

### 🐛 Orb de mana ainda sumindo ao spawnar clone

- O prefixo de `Menu.GameUI` só bloqueava `GameUI(true)`; o
  `ActiveStart` do clone também podia chamar `GameUI(false)` (e refez a
  UI via `RequestNetworkVariablesUpdate`), derrubando o orb de mana/itens
  do jogador mesmo com o `Inventory.Clear` neutralizado. Agora **qualquer**
  `GameUI` é ignorado na janela de spawn (bots e Nemesis) e a UI do
  jogador é **restaurada** (`GameUI(true)`) ~1 s após o spawn do clone.
- **Bots e casts:** no log da sessão os bots conjuravam normalmente — o
  "pararam de castar" era o sintoma da mesma janela (UI/inventário
  mexidos no spawn zeravam o contexto de cast). Sem a interferência, o cast
  volta ao normal (o pipeline `FireFireball` não foi tocado nesta correção).

---

## 1.13

### 🐛 Mana/itens sumindo, marcador de vida e bots de queda

Causa raiz (confirmada no IL): o `ActiveStart()` de **todo clone**
(bot/Nemesis) chama `Inventory.Clear()` — inventário é **singleton
global**, então apagar o do clone apagava **o seu** — mais
`Menu.GameUI(true)` e `RequestNetworkVariablesUpdate`, que derrubavam a
UI (círculo de mana/itens) e faziam o `UpdateVariables` recalcular as
cores a partir do `PlayerCustomization` global (marcador de vida bugado).

- **Prefixos em `Inventory.Clear` e `Menu.GameUI(true)`** neutralizados
  só durante a janela de spawn do clone (bots e Nemesis) — seu
  inventário e sua UI ficam intactos;
- **Bots nunca morrem de queda:** `ADamage` de queda bloqueado só para
  bots/clone obscuro + anti-queda dispara **imediato** ao sair do chão
  sobre o vazio (teleporta para perto de você antes do kill-plane), com
  `Revive()` de emergência se ainda assim morrer.

---

## 1.12

### 👤 Nemesis com 10% de chance de aparecimento

- O agendamento garantido por RNG de tempo virou **chance**: a cada
  `SpawnCheckSeconds` (padrão 30 s) o mod rola `SpawnChancePercent`
  (padrão **10%**) — acertou, o clone obscuro aparece; errou, reagenda.
  Na prática, ~10× menos frequente que antes. Após sumir/morrer, respiro
  RNG de 120–300 s antes de voltar a rolar. **F12** continua invocando
  na hora (ignora a chance).

---

## 1.11

### 🐛 Correção: travamento/slowdown ao spawnar o Nemesis

- **Causa 1 (item bugado na mão + círculo de mana sumindo):** ao registrar
  o clone, o mod copiava `wand`/`hat`/`colorHat` do jogador via
  `NetworkVariable.SetValue` — o jogo reage trocando a varinha/chapéu do
  clone (`MagicWand.Set` + FX), o que travava/reparentava o item segurado e
  derrubava a UI do jogador. Agora copia **só a pele** (`colorSkin`).
- **Causa 2 (hitch/slowdown):** `ForceVisible` chamava `hands.Active(false)`
  **todo frame** (o jogo refazia as mãos sem parar) e varria **todos os
  renderers do prefab** a cada 1 s. Agora as mãos desligam **uma vez no
  spawn** e a varredura só toca a **lista da skin**, a cada 3 s (com
  `skin.Layer(0)` barato todo frame).
- Sintoma esperado corrigido: ao aparecer o Nemesis, o jogo **não trava
  mais**, o círculo de mana/itens continuam visíveis e o item na sua mão
  não buga.

---

## 1.1

### 🔍 Auditoria de conflitos (8 mods juntos)

- **Procedural × Torre (builder):** os dois escalam `MaxEnemies`/
  `lengthMin/Max` no mesmo `OnEnable`. O procedural agora captura os
  originais **no início do prefixo** (antes da torre escalar) e guarda
  referência viva do objeto — nunca restaura para valor já escalado, e ID
  reusado após troca de cena recaptura. (A torre já tinha a mesma guarda.)
- **Bots × Nemesis:** bots não miram mais no clone obscuro (ele entra no
  `AllEnemies()` por ser jogador) — detecção por nome `NEMESIS`/jogador,
  sem gastar casts nele.
- **Solo × Nemesis (friendly-fire):** a compensação de dano numérico do
  Nemesis agora usa chave unificada `owner:N:InstanceID` e o solo registra
  o projétil compensado (`MarkCompensated`) — um projétil entre jogadores
  é compensado **uma vez só**, e o bloqueio de efeito/queimadura do solo
  continua valendo.
- **Sem conflito:** patches em `UpdateAxis/GetAxis` são por instância
  (cada mod ignora os outros personagens) e em `ActiveUpdate` apenas leem;
  `IsMagicButton` (solo × criador) e `GetKey*` (joystick) são aditivos.

### 👤 Nemesis agressivo + pergaminhos sem marcador na mana

- **Nemesis mais agressivo** (`AggressiveMode`, padrão ligado): rajada de
  `CastVolleyCount` magias por cast (padrão 3, stamina por tiro), persegue
  até 3× o alcance de cast e **cola no jogador** (sem strafe de recuo),
  mira com erro quase zero, primeiro cast 0,7 s após aparecer, intervalo
  1,7 s/95%, velocidade ×1,18, virada 300°/s e 1ª visita mais cedo
  (30–90 s). Desligar volta ao comportamento anterior.
- **Pergaminhos:** removido o marcador "J: diário • lidos X/15" do canto
  inferior direito (sobre o círculo de mana). O diário continua na tecla J.

---

## 1.08

### ✏️ Renomeação

- "Clone preto" vira **"clone obscuro"** em todo o pacote: nome do plugin
  do Nemesis (BepInEx), mensagens em tela/log ("O clone obscuro caiu!",
  spawn), READMEs e changelog. Só texto — o gato continua o mesmo.

---

## 1.07

### 🏆 "VOCÊ VENCEU!" ao derrotar o Nemesis

- Ao derrubar o Nemesis em combate, um banner grande e centralizado
  («VOCÊ VENCEU!») surge com fade de entrada/saída (5 s), acompanhado da
  dica do loot («O clone obscuro caiu! Pegue o Pergaminho de Magia que ele
  derrubou.»). Sumir por tempo ou banir com F12 **não** conta como vitória.

---

## 1.06

### 🎮 Ícones Xbox na tela de controles do jogo

- Com o controle conectado, os rótulos de tecla da **tela de controles
  (Settings)** do próprio jogo ganham os **ícones Xbox por cima**: mover →
  stick esquerdo, pular → **A**, correr → **L3**, interagir → **X**, usar →
  **Y**, soltar → **B**, trocar câmera → **R3**, ponteiro → **LB**,
  push-to-talk → **Share** (com o glifo acendendo ao apertar o botão).
- Implementação por overlay IMGUI sobre o retângulo de cada
  `KeyboardKeyBinding` (o jogo recarrega o texto da tecla todo frame, então
  nada é escrito no `UI.Text` dele). Ações sem mapeamento no controle
  (ex.: `KeyMagicwand`, `KeyCrouch`) mantêm o rótulo de teclado.
  Config: `ShowXboxIconsInGameControls` (padrão ligado).

---

## 1.05

### 🎮 Controle no menu principal do jogo

- No **menu principal** (título), o controle navega pelos botões do jogo
  (`Menu.buttons`) via seleção do `EventSystem`: **D-pad ▲▼ ou flick do
  stick** sobe/desce entre os botões (com wrap, só nos visíveis) e
  **A/RT confirma** o selecionado (`onClick.Invoke()`), selecionando o
  primeiro botão ao abrir. Loga `menu principal detectado` uma vez por abertura.
- O tick de menu agora roda também do `Update()` do plugin (cena inicial),
  com guarda de frame contra tick duplo.
- Settings aberto a partir do principal volta ao cursor virtual (a
  navegação por seleção é só para os botões principais); os demais menus
  (pausa, settings, menus dos mods) seguem com stick = cursor, A = clique.

---

## 1.04

### 🐛 Correções (playtest)

- **Nemesis invisível (causa raiz):** o spawn sorteava um ponto até 15 m
  atrás do jogador com raycast de 30 m — em tile flutuante nascia no ar e
  caía para sempre (3.934 reposicionamentos num único log). Agora nasce
  **na altura do jogador com chão validado** (≤2,5 m abaixo; fallback ao
  lado, como os bots), o resgate só dispara sobre o vazio (cooldown 2 s,
  log a cada 10 s) e a varredura de visibilidade roda a cada 1 s com log
  da layer da skin no spawn.
- **Bots morrendo de queda:** anti-queda **sempre ativo** nos dois modos —
  intercepta a queda sobre o vazio cedo (6 m abaixo do jogador sem chão
  ou queda rápida no ar, bem antes do kill-plane) e, se a queda ainda
  matar, `Revive()` no lugar. Queda nunca é instakill de bot. (Bot parado
  num andar abaixo, com chão, não é resgatado.)
- **Figuras dos botões não apareciam:** o HUD agora é **grudado no jogador**
  (além do objeto persistente), o estado "oculto por F11" é resetado a
  cada conexão, o painel ficou maior e o primeiro desenho é logado
  (`painel de botoes desenhado`) para diagnóstico.
- **Controle no menu:** com menu aberto (cursor visível/pausa), o joystick
  **não move mais o gato nem gira a câmera** nem dispara ações — o stick
  direito vira o cursor via `WarpCursorPosition` do InputSystem (com
  detecção de origem Y) + `SetCursorPos` escalado, A/RT clica e o D-pad rola.
- **Teclado numérico removido (solo-magias v1.7.0):** os slots de magia
  **1–9, 0 nasceram sem tecla** (`None`) e quem tinha 1–9/0 salvo no `.cfg`
  é migrado automaticamente na carga. (O numpad KP7… das auto-magias fica.)

---

## 1.03

### 📝 Apresentação oficial do mod

- Descrição de apresentação do pacote adicionada ao topo do `README.md`
  (título, proposta e destaques dos 8 mods) — é o texto usado na página
  do repositório/Release.

---

## 1.02

### 🏷️ Renomeação

- O pacote passa a se chamar **Meowgic Meoultimate Edition** (antes:
  Meowstick Meoultimate, na 1.01). GUID/configurações inalterados.

### 🤖 Bots — parkour preciso nos pulos

Nova opção `PreciseParkourMode` (padrão ligado, menu Insert) para os bots
**pularem escadas e quebra-cabeças sem errar e sem morrer**:

- degrau/parede baixa à frente → pula na hora, raspando o degrau (nada de
  reação de 0,12–0,35 s nem os 25% de "esquecer" do modo humanizado);
- buraco à frente (sem chão a 0,75 m, com chão a 1,6–2,2 m) → pula calculado
  da borda, em vez de parar travado na guarda de plataforma;
- no ar, segue **reto até pousar** (sem strafe/virada fora da plataforma);
- **resgate anti-vazio:** queda rápida ou 18 m abaixo do jogador →
  reposicionado perto do líder em vez de morrer;
- virada do trajeto fica rápida e a velocidade, estável (a mira e o strafe
  de combate continuam humanizados).

---

## 1.01

### 🎮 Joystick — renomeado para Meowstick Meoultimate

**Adições**

- **Figuras dos botões ao conectar o controle:** HUD no canto inferior
  esquerdo desenhando os botões no **padrão Xbox Series** — letra colorida
  em botão escuro com anel colorido (A verde, B vermelho, X azul,
  Y amarelo), LB/RB/R3 em pastilha, glifos pixel-desenhados de **Menu (☰)**
  e **Share** (seta saindo da bandeja), os dois sticks desenhados com seu
  deslocamento real e o botão acendendo ao ser apertado. Aparece ao
  conectar (**F11** liga/desliga; pode ficar só por alguns segundos).
- **Menu com o joystick:** com um menu aberto (cursor do jogo visível ou
  pausa), o **stick direito vira o cursor do mouse** (via `user32` sob
  Proton/Wine), **A/RT clica** e o **D-pad rola** listas — menus e painéis
  dos mods navegáveis só no controle. Velocidade e liga/desliga no config.
- **Start/Menu = Esc** (pausa/abrir menus e soltar o cursor).

**Correções**

- **Troca de câmera no clique do R3** (`KeyView`): saiu do RB — que também
  disparava o *Usar* ao mesmo tempo — para o **click do stick direito**.
  RB ficou só no *Usar* (junto com Y).
- **Pulo** agora respeita **coyote-time** e **plataforma móvel** (antes só
  `IsGrounded`, perdendo o pulo na borda).
- **Corrida pela borda** usa a **magnitude crua** do stick (antes comparava
  o vetor já reescalado pela deadzone e o limiar quase nunca batia).
- **Log de conexão** só na transição (antes repetia a cada 10 s para sempre),
  mostrando o nome do aparelho.
- Build passou a referenciar `IMGUIModule`/`TextRenderingModule`.

### 👤 Nemesis — novo mod

Um clone **totalmente preto** do gato principal que caça o jogador com as
**magias de ataque** do jogo e surge em **intervalos aleatórios (RNG)**.

**Adições**

- **Clone do gato principal:** spawna via `NetworkInstantiate` do prefab do
  jogador (mesma técnica dos bots), **copia a aparência** do jogador
  (pele/chapéu/varinha via `NetworkVariable`s) e pinta **tudo de preto**,
  com nome `NEMESIS`.
- **Só magias de ataque:** filtra `fireballs[]` por dano > 0 — sem cosméticos
  de chapéu (`FireballActivateHat`), sem DLC (`SupporterPack`) e sem cura
  (dano −5). Mira com erro pequeno, stamina real via `AddStamina`.
- **Aparições por RNG:** 1ª visita após sorteio de 45–120 s; próximas após
  120–300 s (configurável), surgindo atrás do jogador a ~15 m, com aviso de
  6 s. Fica 90 s ou até ser derrotado; **F12** invoca/bane na hora.
- **IA de duelo:** mantém ~7 m do alvo strafando, pula obstáculos, não cai
  de plataforma, tem visão de linha (LoS) e, se o jogador fugir/morrer,
  caça os inimigos da fase. Vida = gato + bônus (padrão 160), regen
  configurável, HUD com vida atual.
- **Loot — Pergaminho de Magia:** ao ser **derrotado**, derruba um
  pergaminho roxo-negro no lugar da morte (some em 60 s). Pegar com
  Interagir: abre a leitura da página do grimório dele, **aprende** uma
  magia de ataque aleatória (`usedSpells`), **conjura ela na hora** (no
  inimigo mais perto ou para a frente) e concede **+75 de ouro**.
- **Convivência com o mod solo:** detecta o `NoFriendlyFire` do
  `mod-solo-magias` e compensa o dano numérico das magias nos dois sentidos
  (o anti-friendly-fire bloquearia o dano do clone, que é um "jogador").

**Correções**

- **Visibilidade:** preto puro (0,0,0) sumia no escuro — agora pretos muito
  escuros porém legíveis, **olhos vermelhos**, **luz roxa grudada** nele,
  nome em vermelho, skin forçada na layer 0 **todo frame** (como os bots)
  e renderers reabilitados na varredura.
- **Spawn validado** (cápsula + visada: nada de nascer dentro de parede) e
  **recuperação** se cair para baixo do mundo ou travar longe.

### 📜 Pergaminhos Perdidos — novo mod

**Adições**

- **Pergaminhos físicos no mundo:** rolos brilhantes flutuando/girando com
  luz quente (3 por fase por padrão), nascendo adiante do jogador em
  posições sorteadas por RNG com snap no chão.
- **Pegar → equipar → ler:** perto de um rolo, **Interagir (E / X no Xbox)**
  pega o pergaminho: ele é **equipado** (miniatura grudada na câmera) e a
  janela de leitura estilo pergaminho abre. Interagir/Esc fecha.
- **Diário (J):** relê qualquer pergaminho coletado, com contador de
  lidos e botão de apagar o progresso salvo.
- **15 histórias originais de magos-gatos** que andaram por aquelas fases
  antes do jogador — 3 por universo: *O Senhor dos Anéis*, *As Crônicas de
  Nárnia*, *Harry Potter*, *Warcraft* e *Warhammer Fantasy* — sorteadas
  sem repetição (deck embaralhado).
- **Progresso salvo** entre sessões (`PlayerPrefs`), desligável no config.
- Avisos de coleta reposicionados para a **esquerda** da tela, fora da
  barra de mana (baixo-centro) — o mesmo vale para o pergaminho do Nemesis.

### 🏰 Torre Infinita — loja de buffs e correções de spawn

**Adições**

- **Loja de buffs a cada 10 andares:** abre sozinha ao começar o andar
  10, 20, 30… (**Home** abre/fecha; botão no menu F8). Paga com o **ouro do
  jogo** (`GameLogic.GetMoney()/AddMoney`), com preço escalando por tier.
- **5 buffs temporários (60–120 s)**, aplicados nos campos reais do gato e
  revertidos ao expirar (recomprar renova; HUD com contagem regressiva):

  | Buff | Efeito | Duração | Preço base |
  |---|---|---|---|
  | Elixir de Vida | +50 de vida máxima temporária | 120 s | 150 |
  | Fúria Arcana | +50% de dano das magias | 90 s | 200 |
  | Leque de Projéteis | +2 projéteis por magia | 60 s | 250 |
  | Cajado Interior | mana ×2 + regeneração ×3, barra cheia | 90 s | 120 |
  | Botas do Vento | +30% de velocidade | 120 s | 100 |

**Correções de spawn de mobs**

- **Piso de 25 m** no raio de ativação (`EnemyDistance`): com o raio
  encolhendo até 10 m, os mobs piscavam para dentro/fora da tela e
  renasciam com vida cheia ao recuar (o jogo destrói o monstro fora do
  raio e o recria ao voltar).
- **Mob ferido não despawna mais:** o `Clear()` do `GeneratedEnemy` é
  pulado enquanto ele estiver vivo com vida < máxima — nada de reset ao
  kitar para trás.
- **Andar não conta duas vezes** quando o mesmo builder é re-ligado em
  seguida (rebuild da mesma fase), e os valores originais de escalamento
  são recapturados quando um ID de objeto é reusado após troca de cena.

### 📚 Documentação

- READMEs de todos os mods novos/atualizados (Nemesis, Pergaminhos, Torre
  com loja de buffs), mapa de controles atualizado (R3 = câmera) no
  `README.md` raiz, `research/PATTERNS.md` e no layout Steam Input.
- Este `CHANGELOG.md` criado.

### Notas de compatibilidade da 1.01

- A renomeação para **Meowstick Meoultimate** mantém o mesmo GUID
  (`com.local.meowgic.xboxjoystick`) — seu `.cfg` atual é preservado.
- Solo/host recomendado para Nemesis e efeitos da loja (spawn via
  `NetworkInstantiate` e templates de magia são do host).
- Linux/Proton: `WINEDLLOVERRIDES="winhttp=n,b" %command%` e **Desativar
  Steam Input** neste jogo com o mod ligado (evita entrada duplicada de WASD).

---

## Base — mods que já vinham no pacote

Funcionalidades das versões anteriores, mantidas na 1.01:

- **Joystick Xbox (v1.0):** stick esquerdo = mover (analógico, deadzone
  radial), stick direito = câmera, A = pular, L3/borda = correr,
  X = interagir, Y/RB = usar, B = soltar, LB = ponteiro, Share =
  push-to-talk — com fallback legacy `JoystickButton0..9` e respeito aos
  remapeamentos do menu do jogo.
- **Solo magias (`mod-solo-magias`):** magias de fantasia no player solo —
  `Ready()` liberado sem rede, microfone direto 16 kHz → Vosk (AGC/gate),
  teclas 1–9/0 e F1–F6 pela pipeline real do jogo, auto-magias de chapéu,
  regen de vida, anti-friendly-fire configurável e botão de reanimação.
- **Bots companheiros (`mod-bots`):** gatos-jogador via
  `NetworkInstantiate` que seguem você, lutam com IA humanizada (mira com
  erro, strafe, separação) e conjuram de verdade; menu Insert e painel
  lateral de magias (F10).
- **Gerador procedural (`mod-procedural`):** seed customizada replicada
  (menu F9), parâmetros de geração (caminhos/inimigos/decor) e
  embaralhamento da sequência de levels sobre a geração procedural vanilla.
- **Torre infinita (`mod-torre`, base):** cada expedição = próximo andar,
  com inimigos/distância/comprimento/ouro escalando por andar e recorde
  salvo; morrer encerra a run.
- **Criador de magias (`mod-criador-magias`):** cria magias novas in-game
  (menu F7) clonando templates `Fireball`, salvas em
  `custom-spells.json`, com tecla própria e frase de voz.
- **Pesquisa (`research/`):** base de dados de 74 jogos da Steam com
  suporte a joystick Xbox, padrões extraídos dos *full support* e a
  engenharia reversa completa do input do Meowgic.
