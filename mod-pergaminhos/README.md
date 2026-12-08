# Meowgic — Pergaminhos Perdidos

Mod BepInEx (`MeowgicPergaminhos.dll`): rolos de pergaminho brilhantes e
flutuantes perdidos pelas fases, com histórias de **magos-gatos que andaram
por aquelas terras antes de você** — inspiradas em *O Senhor dos Anéis*,
*As Crônicas de Nárnia*, *Harry Potter*, *Warcraft* e *Warhammer Fantasy*.

## Como funciona

- **Aparecem no caminho:** a cada cena, `ScrollsPerScene` (padrão 3) rolos
  nascem adiante do jogador (distância/ângulo sorteados por RNG, 10–35 m,
  com snap no chão). São fáceis de achar: pergaminho com faixa vermelha,
  flutuando e girando com um brilho quente.
- **Pegar → equipar → ler:** perto de um rolo, **Interagir** (E no teclado,
  **X no Xbox** com o mod de joystick) pega o pergaminho: ele é **equipado**
  (uma miniatura do rolo grudada na câmera, canto inferior direito) e a
  janela de leitura abre em estilo pergaminho. **Interagir/Esc** fecha e
  guarda no diário.
- **Diário (J):** relê qualquer pergaminho coletado, vê idioma/lidos
  (`lidos X/15`) e pode apagar o progresso salvo.
- **15 histórias originais** (3 por universo), sorteadas **sem repetição**
  (deck embaralhado): Miau-dalf e o Dedal de Ouro, a Feiticeira e o poste de
  lâmpada de Nárnia, o diário que pedia petisco (HP), o xamã que ouvia a
  terra ronronar (Warcraft), o culto do Rato Cinzento (Warhammer)… sempre
  escritas como se outro mago-gato tivesse cruzado aquela fase antes de você.
- **Progresso salvo** entre sessões (`PlayerPrefs`), desligável no config.
- Os avisos (dica de pegar e avisos de coleta) ficam à **esquerda** da tela,
  fora da barra de mana (baixo-centro). O marcador permanente "J: diário"
  foi **removido do canto da mana** na v1.1.0 — o diário continua na tecla J.

## Instalação

```bash
./build.sh      # recompila contra BepInEx 5 + DLLs do jogo
./install.sh    # copia para BepInEx/plugins
./install.sh --uninstall
```

Linux/Proton: Opções de Inicialização da Steam =
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (igual aos outros mods).
Config: `BepInEx/config/com.local.meowgic.pergaminhos.cfg`. Diários:
**J** (configurável), pegar/ler: **Interagir** — no Xbox, **X** (mod de
joystick). Log: `[Pergaminhos] rolo perdido criado ...`.

## Limitações honestas

- Os pergaminhos são **props locais** (não são itens de rede do jogo):
  em coop, cada cliente vê os seus rolos e lê as suas histórias — nada
  dessincroniza a partida, mas também nada é compartilhado.
- Eles nascem relativos à sua posição/rumo: ficam no caminho, não em
  pontos fixos do mapa — cada cena/expedição sorteia novos lugares.
- O rolo nasce a 10–35 m; se cair numa parede sem chão válido em 10
  tentativas, tenta o próximo ciclo (0,6 s depois).
- Compilado e instalado; confira em partida: rolo brilhando adiante,
  **E/X** pega+equipa+abre a leitura, **J** reabre pelo diário.
