# Meowgic — geração procedural de fases (viabilidade de mod)

Engenharia reversa de `Assembly-CSharp.dll` (IL em `/tmp/opencode/meowgic/out.il`).
Conclusão: **o jogo já é procedural**; um mod BepInEx pode controlar/expandir
o gerador existente sem reimplementá-lo.

## Arquitetura existente

- Só 2 cenas Unity (`level0`, `level1`). A fase é um **prefab de level**
  instanciado por `GeneratorLevelBuilder.Awake()` a partir de
  `LevelPrefabDatabase` (ScriptableObject): listas `prefabs`, `prefabsRandom`,
  `prefabsPVP`. Todas as cópias nascem inativas; o balão
  (`HotAirBalloon.DoUpdate`) ativa `GeneratorLevelBuilder.GetLevel(-1)`.
- `GameLogic.Level` (NetworkVariable): id < `Max()` → `Levels[id]`; senão
  `LevelsRandom[GetNote() % count]`. `NextLevel()` incrementa e chama `NewSeed()`.
- `GameLogic.Seed` (NetworkVariable): `_NewSeedServer()` sorteia
  `Random.Range(1,100)` — **só 99 seeds possíveis** por configuração.

### Fluxo de geração (`GeneratorPathBuilder`, por prefab de level)

1. `OnEnable` → `StartCoroutine(Build())`. Se `GetSeed()==0`, aborta.
2. `seed = testSeed>0 ? testSeed : GetSeed()`; `random = new System.Random(seed)`.
3. Sequência de caminhos: `sequence[]` (`GeneratorPathSequence.Randomize`) ou
   seleção de `start[]`/`paths[]`/`end[]` respeitando `CanUse()` (repeat/chance).
4. `GeneratorPath.Build(parent, random, pos, ang, onComplete)`:
   `Length = Next(lengthMin,lengthMax+1)*lengthMultiplier`; encadeia tiles
   (`BuildSegment` → `Next()` -> `Instantiate(tile)`, `GeneratorSocket.Find`
   por tipo In/Out/Quest, reverse 180° se `canReverse`, offsets/rotação/escala
   aleatórios). Obstáculos (`GeneratorObstacle` com `id`/`max`) são filtrados
   por grupo após montar.
5. Decoração: `decorCount` instâncias de `GeneratorDecor` (gameMode Any/Single/Coop)
   espalhadas no bounds dos tiles gerados.
6. Inimigos: `GeneratorEnemy` dos tiles (cap `maxEnemies`/`randomEnemies` por
   path; cap global `MaxEnemies`) viram `GeneratedEnemy`, que faz
   `Instantiate(prefab)` **local** quando o jogador mais próximo está dentro de
   `distance` (e destrói ao afastar).

## Implicações para mod

- **Determinismo = sincronização**: tiles são `Object.Instantiate` local (não
  networked). Clientes geram a mesma fase porque recebem a mesma
  `Seed`/`Level` (NetworkVariables) e rodam o mesmo `Build` com
  `System.Random(seed)`. Qualquer mudança fora dessas variáveis exige o mod
  com config idêntica em **todos** os clientes, senão cada um vê um mapa.
- **Seed customizada no host funciona até em cliente vanilla**: basta o
  servidor sobrescrever o NetworkVariable `Seed` (postfix em
  `_NewSeedServer`) com qualquer int — o cliente sem mod replica o valor e
  gera igual. Isso também expande o espaço de layouts de 99 para ~2³¹.
- Campos públicos ajustáveis em runtime (cópias inativas em
  `GeneratorLevelBuilder.Levels`): `GeneratorPathBuilder.testSeed`, `Length`,
  `MaxEnemies`, `EnemyDistance`, `decorCount`; `GeneratorPath.lengthMin/Max`,
  `lengthMultiplier`, `maxEnemies`, `randomEnemies`, offsets/rotação/escala;
  `GeneratorTile.chance`/`repeat`/`canReverse`. Ajustar em postfix de
  `Awake` (antes do `OnEnable` que dispara o `Build`).
- **Tiles novos em runtime**: clonar hierarquia de `GeneratorTile` existente
  (obtida das cópias inativas via `GetComponentsInChildren`), adicionar
  `GeneratorSocket`/`GeneratorEnemy`/`GeneratorObstacle` e anexar ao array
  `GeneratorPath.All` por reflexão.
- **Não-viável só com BepInEx**: assets permanentes (nova cena/prefab no
  disco) exigiriam Unity Editor 2022.3.62f3 para gerar AssetBundle; possível
  carregar bundle via `AssetBundle.LoadFromFile`, mas é toolchain pesada e
  desnecessária para o MVP.
- Manter `start`/`end` e o socket `Quest` finais: o balão de loot
  (`HotAirBalloon`/`LootModeActivation`) depende do fim do caminho gerado.

## MVP sugerido (nesta ordem)

1. **Seed + parâmetros**: campo de seed (aleatória/dia/custom) sobrescrevendo
   `Seed` no servidor; toggles de `MaxEnemies`/`EnemyDistance`/`decorCount`/
   comprimento para solo; escolha de level (`Level`) incluindo modo random.
2. **Remix de tiles (solo)**: embaralhar `chance`/`repeat`, importar tiles de
   outros `GeneratorPath`/`Levels` para o `All[]`.
3. **Tiles autorais clonados** em runtime com sockets/inimigos próprios.

## Adendo v1.1 — o que travava a aleatoriedade (confirmado nos assets)

Leitura de `sharedassets1.assets` (UnityPy + typetrees gerados da
`Assembly-CSharp.dll` do jogo) dos 9 `GeneratorPathBuilder` e do log de jogo:

| Level | Modo | `sequence` | `start/paths/end` | testSeed |
|---|---|---|---|---|
| Level1 | misto | 11 entries | 1/15/0 | 0 |
| Level2_Library | sequence | 16 entries | 0/0/0 | 0 |
| Level3_Swamp | sequence | 6 entries | 0/0/0 | 0 |
| Level4_Castle | sequence | 8 entries | 0/0/0 | 0 |
| Level5_Desert | paths | 0 | 6/9/2 | 0 |
| LevelRandom_Desert | paths | 0 | 2/7/1 | 0 |
| LevelRandom_Swamp | paths | 0 | 2/12/1 | 0 |
| LevelPVP_Library/Desert | sequence | 1 entry | 0/0/0 | 0 |

Travamentos encontrados (nenhum é `testSeed` — é 0 em todos):

1. **Paths fora da hierarquia do builder**: os GOs de `GeneratorPath` são roots
   separados no prefab (ex.: `library_platform start`), referenciados pelos
   arrays do builder. Buscar com `GetComponentsInChildren(builder)` = 0 paths
   (v1.0 do mod — fatores por path nunca aplicados).
2. **Sequência fixa**: entries com 1 único path (shuffle é no-op) ou
   `noRandom=true` dominam; `GeneratorPathSequence.Randomize` só embaralha
   dentro do entry. Em modo sequence o `Build` ainda sobrescreve
   `builder.Length` com a contagem da sequência (ignora override de Length).
3. **Paths curtos/single-tile**: amostra `lengthMin=lengthMax=1`, `All` com 1
   tile ⇒ a seed muda flips/rotação/decoração/inimigos, não o trajeto.
4. **Janela de aplicação**: em `Awake` (v1.0) os tweaks só rodavam na 1ª
   ativação da cópia e mudanças de menu nunca reaplicavam; seed trocada com o
   level já construído só vale no próximo `NewSeed`/ativação.

Correção v1.1: prefixo em `OnEnable` (antes do `Build`), originais capturados
e restaurados a cada ativação, paths coletados dos arrays
(`sequence[].path`/`start`/`paths`/`end`), embaralhamento determinístico da
sequência pela seed efetiva (com opção de manter início/fim e de truncar),
remix de tiles determinístico pela seed, guarda para `testSeed!=0` e log
diagnóstico por ativação.
