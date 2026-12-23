<p align="center">
  <img src="magic-screen-icon.png" alt="Ícone do Magic Screen" width="160">
</p>

# ✨ Magic Screen (v1.4)

Ferramenta de captura estilo Windows, com o diferencial de **desenhar/escrever por cima da tela ao vivo**. (Antes chamado Escrever na Tela.)

## Como abrir

1. Clone o repositório (ou baixe o código pelo botão **Code → Download ZIP** do GitHub):

   ```
   git clone https://github.com/artuSants/magic-screen.git
   ```

2. Dentro da pasta, dê dois cliques em **`compilar-e-abrir.bat`**.
   - Ele usa o compilador `csc.exe` que já vem no Windows — não precisa instalar nada.
   - Na primeira vez ele gera o `EscreverNaTela.exe` na mesma pasta e já abre o app.
   - Nas próximas, pode abrir direto pelo `EscreverNaTela.exe` (dá pra fixar na barra de tarefas).
3. Se o Windows mostrar algum aviso ao rodar o `.bat`, é porque ele compila um programa localmente. O código-fonte inteiro está em `Program.cs`, dá pra ler tudo — o app não acessa a internet nem envia nada pra lugar nenhum.

## Como atualizar

**Automático:** ao abrir, o app verifica sozinho se saiu uma versão nova nas releases do GitHub. Se saiu, ele pergunta se quer atualizar — confirmando, baixa o `EscreverNaTela.exe` novo, se substitui e reabre já atualizado. Também dá pra verificar na mão pelo botão **🔄 Atualizações** da janela principal.

Cada versão nova que chega na branch `main` é compilada e publicada como release automaticamente pelo GitHub Actions (`.github/workflows/release.yml`).

Jeito manual (pra quem clonou o código): dê dois cliques em **`atualizar-e-abrir.bat`** — ele faz `git pull`, recompila e abre o app atualizado.

## O que dá pra fazer

### Desenhar na tela (o diferencial)
- Botão **✏ Desenhar na tela** ou atalho global **Ctrl+Shift+D**.
- Uma camada transparente cobre a tela inteira (todos os monitores) e você rabisca por cima de qualquer programa.
- Ferramentas: caneta, marca-texto, linha, seta, caixa, círculo, texto e borracha (apaga o traço clicado).
- Cores prontas + cor personalizada, espessura do traço, desfazer (Ctrl+Z) e limpar.
- A **barra de ferramentas** fica no topo da tela, sempre por cima da camada de desenho: é só clicar nos botões normalmente (ferramenta, cor, espessura). O desenho acontece no resto da tela.
- **🖱 Interagir com a tela**: os desenhos continuam visíveis, mas os cliques passam para os programas de baixo (dá pra rolar a página, clicar, etc.). Atalho global **Ctrl+Shift+T** alterna entre interagir e desenhar.
- **Print do desenho** (tela + rabiscos juntos), de três jeitos:
  - **📸 Print p/ editor**: fotografa a tela com os desenhos e abre no editor (os traços continuam editáveis/desfazíveis lá).
  - **📋 Copiar print (Ctrl+C)**: copia a tela + desenhos direto pra área de transferência, sem sair do modo desenho. Aí é só colar com Ctrl+V onde quiser.
  - **💾 Salvar print (Ctrl+S)**: salva PNG/JPG/BMP direto.
- **🖼 Só o desenho**: salva somente os traços, com fundo transparente e recortado no desenho (salve em PNG pra manter a transparência).
- **Esc** fecha o modo desenho.

### Capturar área (estilo Ferramenta de Captura)
- Botão **📸 Capturar área** ou atalho global **Ctrl+Shift+S**.
- A tela congela e escurece; arraste o retângulo, solte e a imagem abre no editor. Esc cancela.
- **🖥 Tela inteira** captura tudo de uma vez.

### Colar e abrir imagem
- **📋 Colar imagem (Ctrl+V)** na janela principal: pega a imagem da área de transferência (ex.: um print do Win+Shift+S) e abre no editor.
- **📂 Abrir imagem**: edita um arquivo PNG/JPG/BMP/GIF existente.
- No editor também dá pra **colar uma nova imagem** por cima (Ctrl+V), substituindo a atual.

### Editor
- Mesmas ferramentas de desenho sobre a imagem.
- **Copiar (Ctrl+C)**, **Salvar como (Ctrl+S)** em PNG/JPG/BMP, desfazer (Ctrl+Z), Esc fecha.

## Atalhos

| Atalho | Ação |
|---|---|
| Ctrl+Shift+D | Desenhar na tela (global, funciona com o app minimizado/atrás) |
| Ctrl+Shift+S | Capturar área (global) |
| Ctrl+Shift+T | Alternar interagir/desenhar (global) |
| Ctrl+C | Copiar imagem (no desenho e no editor) |
| Ctrl+S | Salvar como |
| Ctrl+V | Colar imagem |
| Ctrl+Z | Desfazer último traço |
| Esc | Fechar/cancelar |

## Limitações conhecidas da v1

- Enquanto está no modo desenho, os cliques vão para a camada de desenho — use **Interagir com a tela** (Ctrl+Shift+T) quando quiser clicar nos programas sem apagar os rabiscos.
- A borracha apaga o traço inteiro clicado (não apaga pixel a pixel).
- O editor ajusta a imagem à janela (sem zoom manual ainda).
- Se algum atalho global já estiver em uso por outro programa, o app avisa na janela principal e os botões continuam funcionando.

## Mudanças na v1.1

- Barra de ferramentas do modo desenho agora fica sempre por cima da camada transparente, então os botões recebem clique normalmente (antes a camada podia ficar na frente).
- Botões de print renomeados pra deixar claro o que fazem: **Print p/ editor**, **Copiar print**, **Salvar print**.
- Novo botão **🖼 Só o desenho**: salva só os traços com fundo transparente, recortado.
- Atalhos (Esc, Ctrl+Z/C/S) também funcionam com o foco na barra de ferramentas.

## Ideias pra v2 (pedir pro Muse)

- Ícone na bandeja do sistema + iniciar com o Windows
- Borrão/pixelar pra esconder dados sensíveis no print
- Zoom no editor, recortar a imagem, redimensionar
- Numerinhos de passo (1, 2, 3...) pra tutoriais
- OCR: copiar o texto da captura
