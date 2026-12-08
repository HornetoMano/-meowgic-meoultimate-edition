# Meowgic — Magias de Fantasia no Player Solo

Mod BepInEx que faz as magias de fantasia do Meowgic funcionarem jogando **sozinho
(player solo)**, mesmo sem servidor de rede e sem depender do chat de voz.

## Por que as magias falham no solo hoje

Engenharia reversa de `Assembly-CSharp.dll` — a cadeia da magia é:

```
microfone → DissonanceVoskSubscriber (via DissonanceComms/rede)
          → VoskSpeechToText → SpellRecognizer (LastSpell)
          → ControllerPlayerCharacter.HandleMagicWand
            (exige varinha equipada, CanControl, botao magico se PushToSpell, stamina)
          → FireFireball / Fly / Push / Spark...
```

No solo/offline essa cadeia quebra em três pontos:

1. **`GameLogic.Ready()` exige rede** (`NetworkManager` rodando servidor/conectado)
   e `SpellRecognizer.Update()` retorna cedo se `!Ready()` — o reconhecedor de voz
   nem inicializa.
2. **O áudio só chega ao Vosk pela rede do Dissonance** — sem sessão/servidor,
   nenhum frame de microfone é entregue ao reconhecedor.
3. **Sem microfone não há conjuração** — mesmo com tudo ligado, quem joga em
   contexto silencioso/solo fica sem as magias de fantasia.

## O que o mod faz (3 frentes)

| Frente | Como | Detalhe |
|---|---|---|
| Libera o reconhecedor no solo | Patch em `GameLogic.Ready()` | `true` quando ≤1 jogador na sessão (config `ForceReadyInSolo`) |
| Voz sem rede | Feed direto `UnityEngine.Microphone` → reamostragem p/ 16 kHz → DSP → `DissonanceVoskSubscriber.OnVoskFrameCaptured` → Vosk | Mesmo caminho do jogo, sem Dissonance. Desliga sozinho se o Dissonance estiver subscrito (co-op intacto). **DSP (v1.6.0):** AGC (ganho automático p/ RMS ~0,09), passa-altas de 90 Hz, noise gate, soft-clipping anti-distortion e dispositivo selecionável (`MicDeviceIndex`) — o log mostra nome e taxa real do mic em uso. Ajustes em `MicAmplify`/`MicAgcEnabled`/`MicHighPassHz`/`MicNoiseGate` no `.cfg` |
| Conjuração por teclas | Grava o nome em `CPC.LastSpell` + janela em `MagicFX.IsMagicButton()` | Passa pela pipeline real do jogo (stamina, FX, `FireFireball`, rede interna) — não é um atalho separado |

### Auto-magia em você (chapéus cosméticos) + regen de vida

Verificado no jogo (tabela de localização PT-BR + assets):

| Nome PT (pergaminho) | Magia (`Fireball.spell`) | Chapéu |
|---|---|---|
| **Minerador** | `dig the tunnel` | capacete de minerador (`FireballMiner`/`MinerHat`) |
| **Traje formal** | `dress for tea` | cartola formal (`FireballTophat`) |
| **Sombreiro** | `dance with the cactus` | sombreiro mariachi (`FireballSombrero`) |
| **Realeza** | `you are royal now` | coroa (`FireballCrown`) |
| **Feliz natal** | `merry christmas` | chapéu de Papai Noel (`FireballSanta`) |
| **Caubói** | `saddle the sunset` | chapéu de caubói (`FireballCowboy`) |
| **Chapéu viking** | `awaken the viking` | elmo viking (`FireballViking`) — e **botão de reanimação** (`KP-`) quando morto |

Essas magias são projéteis que equipam o chapéu **em quem é atingido**
(`FireballActivateHat.hat` → `ControllerPlayerCharacter._ActivateHat`) — mirando
para frente no solo, ele nunca acertava você. Agora, com `SelfCastCosmeticHats=true`:

- **KP7/KP8/KP9/KP0/KPEnter/KP.** aplicam o chapéu direto em você (minerador / traje formal / sombreiro / realeza / feliz natal / caubói), sem custo;
- conjurar por **voz/tecla normal** também equipa o chapéu em você (patch em `HandleMagicWand`).

**Regen de vida (v1.4.0)**: `HealthRegenEnabled=true`, `HealthRegenPercentPerSecond=1`
(vida máx. = 100 ⇒ **+1 HP/s**, via `AddHealth` — não revive morto, não passa do
máximo), **só depois de `HealthRegenDelaySeconds=4`s sem tomar dano**. Todo dano
recebido é logado (`[SoloMagias] dano recebido: -X (via Classe.Metodo, hp=...)`)
para diagnostics da fonte do dano.

### Teclas padrão (reconfiguráveis no `.cfg`)

| Tecla | Magia |
|---|---|
| — (sem tecla) | Slots de magia (`fireballs[0..9]`): **teclado numérico principal (1–9, 0) removido na v1.7.0** — nascem `None` e quem tinha 1–9/0 salvo no `.cfg` é migrado automaticamente na carga. Religável editando `Magia1…Magia0` no `.cfg` |
| `F1` fly · `F2` stop · `F3` push · `F4` spark · `F5` wand surprise me · `F6` meow | Utilitárias embutidas |
| `KP7` minerador · `KP8` traje formal · `KP9` sombreiro · `KP0` realeza · `KPEnter` feliz natal · `KP.` caubói | **Auto-magia**: chapéu equipado em você |
| `KP-` chapéu viking (`awaken the viking`) | Vivo: elmo viking em você. **Morto (hp ≤ 0): REANIMA** — botão em tela + `Revive()` oficial do jogo (+100 HP no lugar, sem warp); com `ReviveBotsToo=true` reanima bots mortos juntos |
| — (automático) | **Regen: +1%/s após 4 s sem dano** (máx. 100 ⇒ +1 HP/s) |

conjure por voz/microfone, pelas utilitárias F1–F6 ou religue qualquer tecla nos slots `Magia1…Magia0` no `.cfg`. (O numpad KP7… continua valendo para as auto-magias.)

**Cast com retry (v1.4.0):** apertar a tecla grava `LastSpell` e o mod reafirma por
até 2,5 s se o jogo não tiver consumido na primeira tentativa (pausa, frame,
varinha equipada em seguida). Se não sair, aparece aviso em tela + log com o
motivo provável (sem varinha / stamina insuficiente / jogo pausado) — sem varinha
na mão o jogo não conjura, como no original.

**Friendly fire desligado** (`NoFriendlyFire=true`): magia de jogador (sua ou dos bots) não causa dano/queimadura em jogador — chapéu cosmético continua aplicando; monstro/ambiente seguem normais.

Regras mantidas do jogo: precisa da **varinha equipada**, stamina é cobrada
(`FreeSpells=true` no config zera isso), e magias do **Supporter Pack (DLC)**
continuam fora da lista de teclas.

## Instalar / usar

```bash
./build.sh    # recompila (mcs + DLLs do jogo + BepInEx)
./install.sh  # copia MeowgicSoloMagias.dll para BepInEx/plugins
./install.sh --uninstall
```

Linux/Proton: nas Opções de Inicialização da Steam use
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (mesma exigência do mod de joystick;
no Windows não precisa).

Config gerada na 1ª execução: `BepInEx/config/com.local.meowgic.solomagias.cfg`
— `Enabled`, `ForceReadyInSolo`, `DirectMicFeed`, `MicAmplify`, `HotkeyCasting`,
`FreeSpells` e todas as teclas.

## Arquivos

- `src/MeowgicSoloMagias.cs` — fonte completa (comentada, em PT)
- `MeowgicSoloMagias.dll` — compilado
- `build.sh` / `install.sh`

Coexiste com o mod de joystick (`../mod/`) — instalados juntos, o solo pode ser
jogado 100% no controle + teclas de magia, ou com voz pelo microfone direto.
