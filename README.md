# UI Edit — Perfect World

Editor WPF de janelas e objetos de interface do Perfect World. Requer Windows e .NET Framework 4.8. O aplicativo é compilado em x86 para usar a biblioteca FreeImage incluída no repositório.

## Utilização

1. Execute `UIEdit/bin/Release/UIEdit.exe`, mantendo as DLLs da mesma pasta junto ao executável.
2. Use os botões `…` para selecionar as pastas **extraídas** de `interface.pck` e `surfaces.pck`.
3. Selecione um XML na barra lateral. Cada arquivo abre em uma aba, com texto e histórico de desfazer independentes. O asterisco indica alterações não salvas.

- **Tema:** use Claro/Escuro no topo. A prévia mantém fundo escuro para preservar o contraste das cores originais do jogo. Tema e estado fixado da barra lateral são lembrados ao encerrar normalmente o aplicativo.
- **Barra lateral:** clique no alfinete para fixar/desafixar. Quando desafixada, passe o mouse ou clique em `Dialogs & Assets` para abri-la sobre o editor.
- **Salvar / Cancelar:** ficam sempre no topo e são habilitados quando a aba atual tiver alterações. Cancelar restaura a última versão salva nesta sessão. Salvar todos grava as abas alteradas nos respectivos arquivos.
- **Fechar:** use o `×` da aba ou Fechar aba. Arquivos alterados pedem confirmação antes de fechar; o mesmo vale ao sair do aplicativo. Uma falha de salvamento mantém a edição aberta.
- **Zoom:** use `−`, `+`, `1:1`, Ajustar ou `Ctrl` + roda do mouse. A escala vai de 10% a 400%, com barras de rolagem. O zoom altera apenas a visualização.
- **Textos (`LABEL`):** dimensões omitidas usam tamanho automático conforme o conteúdo e a fonte. Valores explícitos de `Width` e `Height` são respeitados; uma largura definida com altura omitida permite ajustar a altura às linhas do texto. Esse cálculo é exclusivo da prévia e não acrescenta atributos ao XML.
- **Console / Erros:** mostra problemas do XML e imagens ausentes, com arquivo, objeto, linha e caminho resolvido. Um duplo clique leva à linha. Após corrigir/copiar uma imagem, use Verificar novamente. A verificação considera também imagens de hover/pressionado e aceita os PNGs alternativos de arquivos TGA/DDS.

Os controles já suportados pelo renderizador original continuam sendo usados na prévia; ela não executa a interface dentro do jogo.

## Atalhos

| Atalho | Ação |
| --- | --- |
| Ctrl+S | Salvar aba atual |
| Ctrl+Shift+S | Salvar todas as abas alteradas |
| Ctrl+W | Fechar aba atual |
| Ctrl+Tab / Ctrl+Shift+Tab | Próxima / anterior aba |

## Compilação e testes

Abra `UIEdit.sln` no Visual Studio com as ferramentas de desenvolvimento desktop .NET e o targeting pack do .NET Framework 4.8. Compile a configuração Release.

Para compilar e executar os testes locais com controles WPF reais:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\run-smoke.ps1 -Configuration Release
```

O script usa o MSBuild do Visual Studio e o compilador do .NET Framework. Os testes geram arquivos sintéticos e capturas em `UIEdit/bin/Release/smoke`, sem alterar dados do jogo nem as preferências do usuário. Cobrem temas, abas, histórico de desfazer, cancelamento, gravação UTF-16LE, confirmação de fechamento, falhas de salvamento, imagens ausentes, conversão TGA, zoom e layout compacto.
