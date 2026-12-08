# Alternativa sem mod: layout do Steam Input (só joystick, emulando teclado)

Se você não quiser o BepInEx, dá para jogar o Meowgic "só no joystick" com um
layout do Steam Input que traduz o Xbox Series para as teclas que o jogo já lê.
Perde-se a magnitude analógica (andar devagar encostando no stick), mas funciona
em qualquer máquina Steam sem tocar nos arquivos do jogo.

## Passo a passo (Steam, ±3 minutos)

1. Conecte o joystick Xbox (USB ou Bluetooth) e abra a página do **Meowgic** na Steam.
2. Clique no ícone de **controle** (ou Engrenagem → *Propriedades → Controle*).
3. Em *Substituir a configuração do jogo*, escolha **Editar** → modelo **"Gamepad"**.
4. Configure:
   | Entrada do Xbox | Saída |
   |---|---|
   | Stick esquerdo | **D-pad / botões direcionais → W A S D** (ação *Joystick Move* com comportamento *Directional Buttons*, ou 4 botões separados W/A/S/D) |
   | Stick direito | **Mouse** (comportamento *Joystick Move* → eixo do mouse; sensibilidade conforme o gosto) |
   | A | **Espaço** (pulo — confira em Opções → Controles qual é o `KeyJump` atual) |
   | X | tecla do `KeyInteract` atual |
   | Y | tecla do `KeyUse` atual |
   | B | tecla do `KeyDrop` atual |
   | L3 (click esquerdo) | tecla do `KeySprint` atual |
   | LB | tecla do `KeyPointer` atual |
   | RB | tecla do `KeyUse` atual (junto com Y) |
   | R3 (click do stick direito) | tecla do `KeyView` atual (trocar câmera 1ª/3ª pessoa) |
   | Share/View | tecla do `KeyPushToTalk` atual |
5. Deadzone do stick esquerdo: *Comportamento do joystick → Dead Zone Inner* ≈ **0,18**.
6. Salvar como layout pessoal/local e lançar o jogo.

> Não misture este layout com o mod BepInEx ligado: os dois traduzindo entrada
> geram movimento duplicado. Com o mod, deixe o Steam Input do Meowgic em
> "Desativar Steam Input" (ou padrão) — quem lê o Xbox é o mod, via XInput.
