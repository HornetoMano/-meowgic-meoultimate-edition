# Padrões de joystick Xbox Series em jogos da Steam — síntese da pesquisa

Base: `steam_xbox_games.json/.csv/.db` (74 títulos consultados via Steam Storefront API,
campo `controller_support` + categorias 28/18). **62 com suporte a controle** (49 *full*,
13 *partial*); o Meowgic (4252290) está entre os 12 **sem** suporte declarado.

> Nota de método: a Steam não tem metadado "modelo Xbox Series". Jogos com suporte
> nativo a gamepad leem o controle como **XInput** — Xbox One, Xbox Series X|S e Elite
> apresentam-se identicamente ao jogo. Logo, *full/partial controller support* na
> loja ⇒ compatível com joystick Xbox Series (USB, Bluetooth ou receptor sem fio).

## O que os jogos *full support* fazem igual (extraído dos títulos da base)

Exemplos representativos da base: ELDEN RING, Cyberpunk 2077, Hogwarts Legacy,
HELLDIVERS 2, Expedition 33, It Takes Two, Forza Horizon 5, God of War,
Spider-Man Remastered, Black Myth: Wukong, Resident Evil 4, Portal 2.

| Ação | Padrão dominante no Xbox | Por quê |
|---|---|---|
| **Mover** | **Stick esquerdo analógico** (magnitude = velocidade: encostar = andar devagar, empurrar = correr) | É o eixo que o mod injeta em `MovementAxis` |
| **Câmera / mira** | **Stick direito analógico** | É o que o mod injeta em `GetAxis("Mouse X/Y")` |
| **Pular / confirmar** | **A** (`buttonSouth`) | Convenção universal Xbox |
| **Voltar / cancelar** | **B** (`buttonEast`) | Ícone vermelho à direita |
| **Interagir / pegar** | **X** (`buttonWest`) | Ação contextual |
| **Usar / especial** | **Y** (`buttonNorth`) | Ação secundária |
| **Correr (sprint)** | **L3** (click do stick esquerdo) **ou** empurrar o stick até a borda (magnitude ≥ ~0.9) | Ambos implementados, configurável |
| **Itens / menus rápidos** | **D-pad** (8 direções) | Alternativa digital ao stick esquerdo |
| **Gatilhos** | LT/RT analógicos para ações graduais (acelerar, mirar) | No Meowgic não há ação gradual de movimento; RT fica livre além do mapeamento de "usar" |
| **Pausa** | Menu (Start) | — |
| **Tela de ajuda** | View (Select/Back) / Share (série X\|S) | No Meowgic: Share = push-to-talk (voz é a mecânica central) |

### Deadzone e curva (consenso técnico)

- **Deadzone radial** (pela magnitude do vetor, não por eixo): **0.125–0.20** é a faixa
  usada por Unity Input System (`StickDeadzoneProcessor` padrão ≈ 0.125/0.925) e pela
  documentação do Steam Input ("make the deadzone configurable").
- Deadzone por eixo quebra o movimento circular (diagonais "quadradas") — o mod usa radial.
- Sensibilidade da câmera separada para X e Y, com opção de inverter Y (o próprio
  Meowgic já tem `InvertedCamera`/`Sensitivity` em PlayerPrefs para o mouse; o mod
 _joga_ o stick direito nesse mesmo caminho, `lookSpeedX/Y`).

### Steam Input × suporte nativo

Dois caminhos coexistem na base pesquisada:

1. **Nativo (XInput/Input System)** — o jogo lê o Xbox direto. É o caminho do mod:
   `Unity.InputSystem.Gamepad.current` ⇒ `XInputController` no Windows/Proton.
2. **Steam Input emulando teclado/mouse** — para jogos sem suporte (caso do Meowgic
   hoje): um layout `.vdf` mapeia stick esquerdo→WASD, stick direito→mouse,
   botões→teclas. Funciona, mas perde magnitude analógica de movimento e pode
   duplicar entrada se misturado com o mod. Guia em `mod/steam-input/README.md`.

## Decisões tomadas para o Meowgic (a partir dos padrões acima)

| Ação no Meowgic (chave remapeável) | Botão Xbox Series | Como o mod injeta |
|---|---|---|
| `KeyMoveForward/Back/Left/Right` | Stick esquerdo (+ D-pad) | Postfix em `UpdateAxis()` |
| câmera (`Mouse X/Y`) | Stick direito | Postfix em `GetAxis()` |
| `KeyJump` | A (`buttonSouth`) | Postfix em `get_ShouldJump` (respeita grounded/coyote) |
| `KeySprint` | L3 e/ou stick na borda | Postfix em `get_IsSprintingKey` |
| `KeyInteract` | X (`buttonWest`) | Postfix em `Input.GetKey/GetKeyDown` |
| `KeyUse` | Y (`buttonNorth`) / RB | Idem |
| `KeyDrop` | B (`buttonEast`) | Idem |
| `KeyView` | R3 (click do stick direito) | Idem — trocar 1ª/3ª pessoa; RB ficou só no `KeyUse` (v1.1 do mod de joystick) |
| `KeyPointer` | LB | Idem |
| `KeyPushToTalk` | Share (`selectButton`) | Idem |

Voz/magia por microfone **não** é alterada: o mod só troca *movimentação*,
monitorando as mesmas `KeyCode` que o jogo já lê via `RemapKeyboardKey.Key(...)`
— ou seja, remapeamentos feitos no menu de opções do Meowgic continuam valendo.
