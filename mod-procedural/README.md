# Meowgic — Gerador Procedural de Fases (seed customizada + parâmetros)

Mod BepInEx (`MeowgicProcedural.dll`) sobre o **gerador procedural que já vem
no jogo** (`GeneratorPathBuilder`/`GeneratorPath`/`GeneratorTile`): as fases
são montadas em runtime a partir de `GameLogic.Seed` (NetworkVariable) e
`GameLogic.Level`. Análise completa em `../research/meowgic-procedural-generation.md`.

## Como usar

1. Entre numa partida **solo (como host) ou coop**.
2. **`F9`** abre o menu:
   - **Seed**: ligar/desligar seed fixa, digitar qualquer inteiro, sortear uma
     nova, incrementar por level (`CustomSeed + Level`), aplicar agora
     (`SetNewSeed` → vale a partir do próximo `NewSeed`/fase). O menu mostra a
     seed/level atuais e a seed efetiva calculada.
   - **Parâmetros de geração**: nº de caminhos (`Length` ou truncamento da
     sequência), **embaralhar a sequência de caminhos** (determinístico pela
     seed, mantendo início/fim se ligado), fator de comprimento e de inimigos
     por caminho, inimigos aleatórios por caminho,
     `MaxEnemies`/`EnemyDistance`/`decorCount` globais, remix de pesos dos
     tiles (`chance` 1–4, determinístico pela seed). Aplicados em prefixo no
     `OnEnable` do builder (antes do `Build`), restaurando os originais do
     prefab a cada ativação — mudança de menu vale na próxima ativação.

**O que travava a aleatoriedade (v1.1.0, confirmado nos assets dos 9 builders):**
os paths **não são filhos do builder** na hierarquia (o v1.0 buscava com
`GetComponentsInChildren` e achava 0 — os templates ficam em roots separados e
são referenciados pelos arrays `sequence`/`start`/`paths`/`end`); 5 dos levels
usam `sequence[]` com ordem fixa (entries de 1 path ou `noRandom=true`), então
`Length` era recalculado e a macro-estrutura nunca mudava; vários paths têm
`lengthMin=lengthMax=1` e um único tile. A v1.1 coleta os paths pelos arrays,
embaralha a sequência pela seed e loga o diagnóstico completo por ativação
(`seed`, `testSeed`, tamanhos dos arrays, paths coletados).

Detalhe importante: a seed vanilla é sorteada só de 1–99; a customizada aceita
qualquer int ≠ 0 (0 abortaria a geração), expandindo o espaço de layouts.

## Coop — o que sincroniza e o que não

- **Seed (e Level) são NetworkVariables**: a seed fixa aplicada no host
  replica para todos — cliente **sem mod** gera a mesma fase.
- **Tiles são `Instantiate` local, não networked**: os demais parâmetros
  (tamanhos, inimigos, remix) precisam do mod com a **mesma config em todos
  os clientes**, senão cada um gera um mapa diferente (dessync visual/lógico).

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins
./install.sh --uninstall
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).
Config: `BepInEx/config/com.local.meowgic.procedural.cfg`. Menu: `F9`.

## Limitações honestas

- `Length` forçado é ignorado em levels com `sequence[]` (o `Build` recalcula
  `Length` a partir da sequência).
- Mudar parâmetro no meio da fase não regenera a fase atual — só a próxima
  ativação de level (a seed precisa de um novo `NewSeed`, ex.: próxima fase
  ou o botão "Aplicar seed agora" antes do balão).
- Tiles autorais novos (clonar tiles e anexar ao `GeneratorPath.All`) estão
  fora deste MVP; o remix atual só embaralha pesos (`chance`) dos tiles
  existentes. Ver roadmap na analysis.
- Validado aqui: carga junto aos outros 3 mods sem erros e config gerada.
  Conferir em partida: log `[Procedural] seed customizada aplicada: ...` e
  `[Procedural] level '...' ajustado: ...`.
