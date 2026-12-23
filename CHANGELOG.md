# Changelog

## v1.4.0 — 2026-12-22

- **O app agora se chama Magic Screen** (antes Escrever na Tela): janela, editor, barra de ferramentas, README e descrição do repositório renomeados. O arquivo continua `EscreverNaTela.exe` por compatibilidade com a atualização automática das versões anteriores.
- Atualizador mais robusto: espera com `ping` (o `timeout` falha em janela oculta), até 60 tentativas de substituição, registro em `%TEMP%\magic-screen-update.log`, conferência do arquivo baixado e fechamento garantido do processo antes de trocar o executável.

## v1.3.1 — 2026-12-22

- O ícone novo agora também vai no arquivo `EscreverNaTela.exe` (Explorer, área de trabalho e atalhos), compilado com o `app.ico` do repositório.
- README ganhou o ícone do app no topo.

## v1.3.0 — 2026-12-22

- **Ícone novo do app**: caneta dourada desenhando um coração de faíscas sobre azul-marinho, embutido no programa (janela, barra de tarefas e Alt+Tab) e em `app.ico` para o executável.

## v1.2.0 — 2026-12-22

- **Atualização automática**: ao abrir, o app verifica a release mais nova no GitHub (`artuSants/magic-screen`); havendo versão nova, pergunta e, confirmando, baixa o `EscreverNaTela.exe`, se substitui e reabre atualizado. Botão **🔄 Atualizações** na janela principal para verificar na mão.
- GitHub Actions (`.github/workflows/release.yml`): quando a versão no `Program.cs` muda na `main`, compila o executável no Windows e publica a release automaticamente.

## v1.1 — 2026-12-22

- Barra de ferramentas do modo desenho sempre por cima da camada transparente: os botões recebem clique normalmente.
- Botões de print renomeados para deixar claro o que fazem: **Print p/ editor**, **Copiar print** (Ctrl+C) e **Salvar print** (Ctrl+S), capturando a tela + os desenhos.
- Novo botão **🖼 Só o desenho**: salva somente os traços, com fundo transparente e recortado no desenho.
- Atalhos (Esc, Ctrl+Z, Ctrl+C, Ctrl+S) também funcionam com o foco na barra de ferramentas.
- Projeto publicado no GitHub, com `atualizar-e-abrir.bat` para baixar a versão nova e recompilar num clique só.

## v1.0 — 2026-12-22

- Primeira versão: desenhar/escrever sobre a tela ao vivo (caneta, marca-texto, linha, seta, caixa, círculo, texto e borracha), modo interagir clicando através dos desenhos, captura de área e de tela inteira estilo Ferramenta de Captura, colar/abrir imagem, editor com as mesmas ferramentas, copiar e salvar como PNG/JPG/BMP e atalhos globais Ctrl+Shift+D/S/T.
