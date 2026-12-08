# Meowgic — Bots Companheiros + Painel de Magias Coletadas

Mod BepInEx (`MeowgicBots.dll`) com duas coisas:

1. **Bots gatos companheiros** — gatos-jogador de verdade no mundo (spawnados
   pelo mesmo caminho de rede do jogador: `NetworkInstantiate` do prefab do
   jogador), que seguem você, pulam obstáculos, miram nos inimigos e conjuram.
2. **Menu lateral de magias coletadas** — painel fixo no canto direito
   mostrando suas magias de `fireballs[]` marcadas conforme já foram
   conjuradas (`usedSpells` do jogo), com nome em PT quando há tradução
   conhecida, tecla de atalho (1–0) e o que o reconhecedor de voz está ouvindo.

## Como usar

1. Entre numa partida **solo (como host) ou coop** — bot precisa do
   `NetworkManager` como servidor local.
2. **`Insert`** abre o menu de configuração dos bots:
   - contagem alvo (0–3), manter automático, adicionar/remover bot por botão
   - seguir o líder + distância da órbita, raio de passeio, velocidade
   - conjuração: intervalo, alcance, chance %; regen dos bots (%/s)
   - tudo salva no `.cfg` automaticamente ao mudar
3. **`KP+`** liga/desliga o painel lateral de magias coletadas.
4. No painel: `✓` = magia já coletada/conjurada, `○` = ainda não; rodapé com
   progresso `Coletadas: X/Y` e a magia que a voz está ouvindo agora.

Cada bot nasce com **aparência aleatória** (`RandomizeBotAppearance`, padrão ligado): pelagem/estrelas/corpo/olhos em matiz aleatório, pele, chapéu e varinha sorteados — log `[Bots] aparencia aleatoria de ...`.

**Visibilidade na 3ª pessoa (v1.2.1):** o bot spawnado via `NetworkInstantiate`
é “Active” para o host, e o jogo põe a skin do jogador Active na **layer 15**
(escondida da própria câmera; jogador remoto/Passive fica na layer 0) — por
isso o bot sumia na sua visão em 3ª pessoa. O mod agora força o visual de
jogador remoto (`ForceBotsVisible`, padrão ligado): `skin.Layer(0)` + mãos
desligadas todo frame (para `Respawn`/`EnableRagdoll`/toggle do bot não
esconderem de novo) e varredura de renderers presos na 15 (chapéu/nome/corpo)
a cada 2 s — log `[Bots] visibilidade de Bot ...: skin layer 15 -> 0 ...`.

Os bots são nomeados **Bot Bolota / Bot Mimi / Bot Luna**, têm câmera e
microfone desligados (não disputam com a sua visão/voz) e conjuram pela
pipeline real (`FireFireball` + custo de stamina), mirando no inimigo mais
perto — sem inimigo por perto, às vezes usam um chapéu cosmético neles mesmos.

**IA humanizada (v1.3.0, `HumanLikeAI`, padrão ligado):** em vez de mira
perfeita instantânea, o bot vira com velocidade limitada (`TurnSpeedDegPerSec`),
precisa encarar o alvo por `AimSettleSeconds` antes de conjurar, erra a mira em
±`AimErrorDegrees` (com antevisão parcial de alvo em movimento), só conjura com
linha de visada, mantém o mesmo alvo por 2,5–5 s, faz **strafe** em combate
(troca de lado a cada 1–3 s, mantendo distância de conforto), pula obstáculo com
tempo de reação (e às vezes não pula), não anda para fora de plataforma/borda,
separa-se dos outros bots/jogador, varia a velocidade e passeia quando você
fica parado. Desligar volta ao comportamento anterior (mira instantânea).

**Parkour preciso (`PreciseParkourMode`, padrão ligado):** para os pulos em
escadas e quebra-cabeças não errarem mais, o bot pula **calculado**: degrau/parede
baixa detectado a 0,35 m de altura → pula na hora, raspando o degrau; buraco sem
chão a 0,75 m com chão a 1,6–2,2 m → pula da borda; no ar, segue **reto para a
frente até pousar** (sem strafe/virada que o jogue fora da plataforma); e se
mesmo assim cair no vazio, é **resgatado para perto do líder** em vez de morrer.
**Anti-queda sempre ativo (v1.4.0):** nos dois modos, queda sobre o vazio é
interceptada **cedo** (6 m abaixo de você sem chão, ou queda rápida no ar) —
bem antes do plano de morte do jogo — e, se a queda ainda assim matar, o bot
é **reanimado no lugar** (`Revive()`): queda **nunca** é instakill de bot.
Bot parado num andar abaixo de você (com chão) não é resgatado. Sem o atraso de reação e sem os 25% de
"esquecer de pular" do modo humanizado; a mira/strafe de combate continuam
humanizados. Desligar no menu (Insert) volta aos pulos humanos.

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins (reusa o BepInEx dos outros mods)
./install.sh --uninstall
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).
Config: `BepInEx/config/com.local.meowgic.bots.cfg`.

## Limitações honestas

- Spawn depende do ObjectNet estar como host — no menu principal o botão só
  avisa no log (`entre numa partida`); nada quebra.
- Troca de cena (hub → expedição) derruba os bots da cena anterior; com
  `AutoMaintainBotCount=true` eles renascem sozinhos na nova cena.
- IA simples de propósito (órbita + mira no inimigo mais perto): sem pathfinding —
  obstáculo alto ele pula; parede complexa pode travar até você se afastar.
- Validado aqui: carga dos 3 mods juntos sem erros e config gerada. O spawn/IA
  em partida precisa do seu teste jogando (log: `[Bots] bot registrado: ...`).
