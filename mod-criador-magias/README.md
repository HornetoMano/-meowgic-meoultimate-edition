# Meowgic — Criador de Magias (in-game)

Mod BepInEx (`MeowgicSpellForge.dll`) para **criar magias novas dentro do jogo**,
montadas sobre os templates que o jogo já tem: uma magia é uma entrada de
`ControllerPlayerCharacter.fireballs[]` (componente `Fireball` + componentes de
efeito do prefab). O mod clona um template, ajusta os campos públicos e anexa o
clone no fim do `fireballs[]` do jogador — a conjuração passa pela pipeline real
(`LastSpell` → `HandleMagicWand` → `FireFireball`).

## Como usar

1. Entre numa partida **com a varinha na mão** (o jogo exige para conjurar).
2. **`F7`** abre o criador:
   - **Nome**: frase de voz da magia (ex.: `triple fireball`) — minúsculas, como as do jogo;
   - **Base**: template existente para clonar (a lista vem dos `fireballs[]` do seu jogador; os componentes de efeito — teleguiada, trovão, chapéu etc. — vêm da base escolhida);
   - **Parâmetros**: dano, custo de stamina, nº de projéteis, velocidade, vida, raio/força de explosão, impulso, tipo (FIRE/AIR/ICE/WATER/NONE) e flags (`explodeOnCollision`, `canBurn`, `canFrost`, `canLevitate`, `teleport`, `damageOwner`);
   - **Chapéu** (opcional): nome do `FireballActivateHat.hat` (ex.: `viking`, `miner`, `tophat`, `crown`, `santa`, `cowboy`, `sombrero`) — adiciona o componente se a base não tiver;
   - **Tecla**: *Capturar tecla* e apertar qualquer tecla do teclado (padrão: nenhuma — use o botão **Usar** ou a voz).
3. **CRIAR MAGIA** salva a definição em `BepInEx/config/custom-spells.json` e
   aplica na hora. As magias salvas são recriadas automaticamente a cada partida
   (na detecção do jogador) e aparecem no painel lateral de magias do mod de bots.
4. Conjurar: pela **tecla atribuída**, pelo botão **Usar**, ou por **voz** (a
   frase é registrada no `SpellRecognizer.Init` — criada antes do reconhecedor
   inicializar numa partida nova, entra na gramática do Vosk).
   Se a pipeline normal não consumir a magia em ~1,2 s (varinha/loop), o mod faz
   **disparo direto de fallback** via `FireFireball` (log `[Forge] disparo direto`),
   cobrando a stamina na mão — e loga diagnóstico de cada tentativa
   (índice no array, stamina, varinha). Os clones ficam **ativos sob um container
   inativo** (como os templates originais): o `_FireballServer` instancia o
   template sem reativar o objeto, então template inativo = projétil invisível.

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins
./install.sh --uninstall   # remove DLL, .cfg e custom-spells.json
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).

## Limitações honestas

- **Coop**: o clone vai no **fim** do `fireballs[]`. Para o disparo replicado
  funcionar nos outros clientes, todos precisam deste mod com as **mesmas
  definições na mesma ordem** (o `custom-spells.json` pode ser compartilhado).
  Cliente sem o mod recebe um índice inexistente ao replicar o disparo.
- A voz só reconhece magias criadas **antes** do `SpellRecognizer.Init` da
  partida; criadas depois, funcionam por tecla/botão Usar.
- Efeitos são os componentes que já existem nos templates (projétil, explosão,
  teleguiada da base, chapéu via `hat`, etc.) — mesh/efeito visual totalmente
  novo exigiria AssetBundle via Unity Editor.
- Magia utilitária (não-projéctil: cura, dash…) não é template `Fireball`; isso
  seria outro mod interceptando o `HandleMagicWand` por nome.
- Validado aqui: carga dos 6 mods juntos sem erros. Em partida, confira no log:
  `[Forge] fireballs[] reconstruido: N originais + M criadas.` e
  `[Forge] magia criada: '...'`.
