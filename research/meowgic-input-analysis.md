# Meowgic (4252290) — como a entrada de movimento funciona hoje

Engenharia reversa de `Meowgic_Data/Managed/Assembly-CSharp.dll` (Unity 2022.3.62f3, Mono).
Ferramentas: `ikdasm` (IL completo em `/tmp/opencode/meowgic/out.il` durante a análise).

## Ficha do jogo

- Unity 2022.3.62f3, **Mono** (`MonoBleedingEdge/`, `Meowgic.exe` + `UnityPlayer.dll`) ⇒ aceita BepInEx 5.
- Steam: AppID **4252290**, Lazy Turtle Games, lançado 20/jul/2026. Sem categoria de
  controller na loja (confirmado via API na base de dados).
- Input usado pelo jogador: **Legacy Input** (`UnityEngine.Input.GetKey/GetAxis`).
  `Unity.InputSystem.dll` (v1.14) existe no build, mas o código do jogador não lê gamepad.

## Cadeia de movimento (`ControllerPlayerCharacter`)

```
ActiveUpdate() → HandleMovementInput()
                    ├─ UpdateAxis()                  ← onde o WASD vira vetor
                    ├─ GetAxis("Vertical")   → MovementAxis.y
                    └─ GetAxis("Horizontal") → MovementAxis.x
               → HandleMouseLook()  (GetAxis("Mouse X/Y") × lookSpeedX/Y)
               → HandleJump()       (get_ShouldJump)
               movimenta CharacterController com moveDirection
```

### `UpdateAxis()` (o ponto cirúrgico)

```csharp
MovementAxis        = MoveTowards(MovementAxis, ActiveMovementAxis, dt*10);
TargetMovementAxis  = MoveTowards(TargetMovementAxis, Vector2.zero, dt*20); // decai
if (GetKey(Remap("KeyMoveForward"))) TargetMovementAxis.y =  1;
if (GetKey(Remap("KeyMoveBack")))    TargetMovementAxis.y = -1;
if (GetKey(Remap("KeyMoveLeft")))    TargetMovementAxis.x = -1;
if (GetKey(Remap("KeyMoveRight")))   TargetMovementAxis.x =  1;
// opostos simultâneos → zera o eixo
ActiveMovementAxis = MoveTowards(ActiveMovementAxis, TargetMovementAxis, dt*10);
// BUG/limitação: só no layout padrão (KeyMove* == Default) ele sobrescreve com
// Input.GetAxis("Horizontal"/"Vertical") — e esses eixos do InputManager são
// somente teclado (a/d, w/s, sem bindings de joystick; ver globalgamemanagers).
```

Conclusão: **fora do Steam Input emulando WASD, o joystick não move o gato.**
Se o jogador remapear qualquer tecla de movimento no menu, nem o fallback de
`GetAxis` acontece.

### Outros pontos de leitura relevantes

| Método | Lê | Efeito |
|---|---|---|
| `get_ShouldJump()` | `GetKeyDown(Remap("KeyJump"))` + `IsGrounded()`/coyote/platform | Pulo |
| `get_IsSprintingKey()` | `GetKey(Remap("KeySprint"))` **ou** `PlayerPrefs "HoldSprint"==1` | Corrida (com stamina) |
| `HandleMouseLook()` | `GetAxis("Mouse X")`, `GetAxis("Mouse Y")` × `lookSpeedX/Y`, depois `Sensitivity` (PlayerPrefs, padrão 50→0,5) e `InvertedCamera` | Câmera 1ª/3ª pessoa |
| `GetAxis(string)` | `Horizontal/Vertical`→`MovementAxis`; resto→`Input.GetAxis` (exceto modo cheat/freeFly) | Fonte única de eixos |
| `HandleInteract`, `HandleMagicWand` etc. | `GetKey(Remap("KeyInteract"/"KeyUse"/"KeyDrop"/"KeyPointer"/"KeyView"/"KeyPushToTalk"))` | Interações e voz |

Campos privados usados pelo mod (via reflexão): `MovementAxis`,
`ActiveMovementAxis`, `TargetMovementAxis` (`Vector2`), método `IsGrounded()`.

## Estratégia do mod (sem editar DLLs do jogo)

1. **BepInEx 5 + Harmony** carregando `MeowgicXboxJoystick.dll` de `BepInEx/plugins/`.
2. Postfix em `UpdateAxis`: substitui os três vetores pelo stick esquerdo
   (deadzone radial + D-pad), mantendo o `MoveTowards(dt*10)` de suavização.
3. Postfix em `GetAxis("Mouse X/Y")`: valor do stick direito × sensibilidade
   (ou soma com o mouse, conforme config).
4. Postfixes em `get_ShouldJump` / `get_IsSprintingKey`: A e L3/borda do stick.
5. Postfixes em `Input.GetKey/GetKeyDown(KeyCode)`: quando a tecla conferida é a
   remapeada de `KeyInteract/KeyUse/KeyDrop/KeyView/KeyPointer/KeyPushToTalk`,
   aceita também o botão Xbox correspondente. Cache de 1,5 s das `KeyCode`
   (lidas de `RemapKeyboardKey.Key()`), para respeitar remapeamentos do menu.
6. Leitura dopad: `UnityEngine.InputSystem.Gamepad` (XInput sob Proton cobre
   Xbox Series X|S/One/Elite). Fallback de botões: `KeyCode.JoystickButton0..9`
   (0=A, 1=B, 2=X, 3=Y, 4=LB, 5=RB, 6=View, 7=Menu, 8=L3, 9=R3).

## Riscos/limitações conhecidos

- Se o Steam Input estiver em modo *emulação de teclado*, WASD+stick duplicam:
  usar "Desativar Steam Input" neste jogo com o mod ligado (ver `install.sh`).
- `Gamepad.current` sob Proton depende do Proton enxergar o XInput; se vier
  `null`, botões ainda funcionam (fallback legacy) e os sticks ficam parados —
  nesse caso usar a rota Steam Input (`mod/steam-input/README.md`).
- Atualização do jogo pode renomear campos/métodos: o mod procura
  `ControllerPlayerCharacter`/`UpdateAxis`/etc. por reflexão e loga falha
  em `BepInEx/LogOutput.log` em vez de crashar.
