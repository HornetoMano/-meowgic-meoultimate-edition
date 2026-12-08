# Meowgic — Torre Infinita (Andares)

Mod BepInEx (`MeowgicTower.dll`) que transforma a progressão de expedições do
jogo num modo roguelite de **andares infinitos**: cada expedição completa é o
próximo andar, com dificuldade e recompensa escalando — até você morrer.

## Como funciona

- **Andar** = ativação de um level pelo balão (`GeneratorPathBuilder.OnEnable`,
  1× por expedição). A 1ª é o andar 1; cada próxima ativação sobe um andar.
- **Escalamento por andar** (originais do prefab restaurados a cada ativação,
  depois escalados — idempotente, sem compor fatores):
  - `MaxEnemies` do builder: `original + (andar-1) × EnemiesPerFloor` (teto `MaxEnemiesCap`);
  - `EnemyDistance`: diminui `EnemyDistanceShrinkPerFloor` m por andar (mín. 10 m);
  - `lengthMin/Max` dos caminhos: ×`1 + LengthGrowthPerFloor×(andar-1)` (teto 3×);
  - **Ouro**: `LootModeActivation.rewardGold` ×`1 + GoldPerFloor×(andar-1)` (teto 20×), aplicado antes do `AddMoney` do balão.
- **Morte encerra a run**: HP caindo para ≤ 0 salva o recorde (`BestFloor` no
  `.cfg`), zera o contador e a próxima expedição recomeça no andar 1.
- **HUD** no canto superior esquerdo: `TORRE — Andar N (recorde: M)` (v1.1: HUD/menu
  grudados no jogador — o `Update`/`OnGUI` do plugin BepInEx para após a troca de cena).
- Menu **`F8`**: todos os parâmetros de escalamento + botão *Reiniciar run*.
  A torre **não precisa de ativação manual**: a run começa sozinha na 1ª expedição.

O jogo já cicla infinitamente os levels aleatórios depois da campanha
(`GameLogic.NextLevel/NextNote` + nova seed a cada balão); o mod só adiciona
contador, escalamento e fim de run sobre esse loop. PVP fica de fora.

## 🛒 Loja de buffs (a cada 10 andares)

Ao começar um andar **10, 20, 30…**, a **loja de buffs** abre sozinha
(**Home** abre/fecha; também pelo menu F8). Paga com o **ouro do jogo**
(`GameLogic.GetMoney()/AddMoney(-preço)`) e os efeitos são **temporários
(60–120 s)**, aplicados nos campos reais do gato e revertidos ao expirar
(recomprar renova a duração; HUD mostra os ativos com contagem):

| Buff | Efeito | Duração | Preço base |
|---|---|---|---|
| Elixir de Vida | +50 de vida máxima temporária (`SetHealth` com teto `defaultHealth+50`; o excesso é cortado ao expirar) | 120 s | 150 |
| Fúria Arcana | +50% de dano (`Fireball.damage` ×1,5, só dano > 0) | 90 s | 200 |
| Leque de Projéteis | +2 projéteis por magia (`Fireball.count +2`) | 60 s | 250 |
| Cajado Interior | mana ×2 (`maxMagicStamina`), regen ×3, barra cheia | 90 s | 120 |
| Botas do Vento | +30% velocidade (`walkSpeed/sprintSpeed` ×1,3) | 120 s | 100 |

Preço = base × (1 + tier×0,5) × multiplicador do config (andar 10 = ×1,0;
20 = ×1,5; 30 = ×2,0…). Buffs morrem com a run (morte) e não atravessam a
troca de fase. Em coop, os efeitos nos templates de magia valem no host —
jogue como host/solo para a loja valer por inteiro.

## Correções de spawn de mobs (v1.2.1)

- **Raio de ativação não cai mais para 10 m** (`EnemyMinDistanceMeters`,
  padrão 25): com raio minúsculo os mobs piscavam para dentro/fora da tela
  e renasciam com vida cheia ao você recuar (o jogo destrói o monstro fora
  do raio e o recria ao voltar).
- **Mob ferido não despawn mais:** `GeneratedEnemy.Clear` é pulado enquanto
  o inimigo estiver vivo com vida < máxima de quando nasceu — nada de
  reset ao kitar para trás. Mob intacto/morto segue o ciclo vanilla.
- **Andar não conta duas vezes** quando o mesmo builder é re-ligado em
  seguida (rebuild da mesma fase), e os "originais" de escalamento são
  recapturados quando um ID de objeto é reusado após troca de cena.

## Coop

Andar/seed/level são NetworkVariables (sincronizam). Os parâmetros de geração
(inimigos/comprimento) são locais por cliente — **todos precisam do mod com a
mesma config**. O ouro multiplicado vale no servidor (onde roda o `AddMoney`);
clientes sem o mod veriam o valor base no seu balão local.

> **Atenção com o mod procedural:** os dois mods ajustam os mesmos campos do
> builder (`MaxEnemies`, `EnemyDistance`, comprimentos) em prefixos no mesmo
> `OnEnable`. Combinados, vale o que rodar por último nesse campo — prefira
> um dos dois para esses parâmetros (a seed customizada do procedural e o
> embaralhamento de sequência convivem bem com a torre).

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins
./install.sh --uninstall
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).
Config: `BepInEx/config/com.local.meowgic.torre.cfg`. Menu: `F8`.

## Limitações honestas

- "Andar" aqui é a progressão de expedições (loop existente do jogo), não uma
  torre vertical única — essa variante (caminho em espiral para cima com os
  tiles existentes) ficou como próximo passo possível, com risco de quebra no
  encadeamento de sockets.
- Voltar ao hub sem completar a expedição também conta como próximo andar na
  ativação seguinte (não há como distinguir "completou" de "saiu" só pela
  ativação) — exceto pela morte, que encerra a run.
- Saúde/velocidade dos monstros não escalam (só quantidade, distância de spawn
  e comprimento); escalar stats exigiria mexer nos clones locais de
  `GeneratedEnemy` por cliente.
- Validado aqui: carga dos 5 mods juntos sem erros e config gerada. Em
  partida, confira no log: `[Torre] andar N ('Level...'): MaxEnemies ...` e
  `[Torre] recompensa do andar N: ouro ...`.
