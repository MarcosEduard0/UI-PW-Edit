# UI Edit — Perfect World

Editor WPF de janelas e objetos de interface do Perfect World. Requer Windows e .NET Framework 4.8. Há compilações x86 e x64, cada uma com suas próprias DLLs FreeImage. A versão x64 é indicada para Windows de 64 bits, principalmente ao trabalhar com muitas imagens.

## Utilização

1. Execute `UIEdit/bin/x64/Release/UIEdit.exe` para 64 bits ou `UIEdit/bin/Release/UIEdit.exe` para 32 bits, mantendo as DLLs da mesma pasta junto ao executável. Não misture DLLs das duas arquiteturas.
2. Use os botões `…` para selecionar as pastas **extraídas** de `interface.pck` e `surfaces.pck`.
3. Selecione um XML na barra lateral. O arquivo abre em uma aba temporária de prévia, indicada em itálico. Navegar para outro arquivo reutiliza essa aba. Editar, pressionar Ctrl+S ou dar duplo clique no arquivo/aba faz a aba permanecer aberta. As abas mantidas têm texto e histórico de desfazer independentes; o asterisco indica alterações não salvas. Desfazer ou cancelar uma edição não transforma a aba novamente em temporária.

- **Tema:** use Claro/Escuro no topo. A prévia mantém fundo escuro para preservar o contraste das cores originais do jogo. Tema e estado fixado da barra lateral são lembrados ao encerrar normalmente o aplicativo.
- **Barra lateral:** clique no alfinete para fixar/desafixar. Quando desafixada, passe o mouse ou clique em `Dialogs & Assets` para abri-la sobre o editor.
- **Salvar / Cancelar:** ficam sempre no topo e são habilitados quando a aba atual tiver alterações. Ctrl+S também mantém uma prévia aberta mesmo sem alterações, sem regravar o arquivo nesse caso. Cancelar restaura a última versão salva nesta sessão. Salvar todos grava as abas alteradas nos respectivos arquivos.
- **Fechar:** o `×` e Ctrl+W fecham a aba atual; o botão Fechar abas fecha todas. Havendo alterações, é possível salvar, descartar ou cancelar o fechamento. Cancelar ou uma falha de salvamento ao fechar todas mantém todas as abas abertas. O aplicativo também pede confirmação ao sair com alterações.
- **Zoom:** use `−`, `+`, `1:1`, Ajustar ou `Ctrl` + roda do mouse. A escala vai de 10% a 400%, com barras de rolagem. O zoom altera apenas a visualização.
- **Textos (`LABEL`):** dimensões omitidas usam tamanho automático conforme o conteúdo e a fonte. Valores explícitos de `Width` e `Height` são respeitados; uma largura definida com altura omitida permite ajustar a altura às linhas do texto. Esse cálculo é exclusivo da prévia e não acrescenta atributos ao XML.
- **Imagens:** TGA e DDS são decodificados diretamente em memória, inclusive nas molduras e nos botões, sem gerar PNGs em `surfaces`. O cache de imagens decodificadas mantém até 64 MiB ou 256 entradas e verifica alterações de tamanho/data dos arquivos. Verificar novamente limpa esse cache para forçar a releitura. O original tem prioridade; um PNG já existente só é usado como alternativa quando o TGA/DDS estiver ausente. PNGs antigos não são apagados automaticamente.
- **Efeitos GFX:** referências `.gfx` são ignoradas na prévia, sem imagens de erro nem mensagens no console, inclusive quando o arquivo estiver ausente. As referências permanecem no XML e os demais controles continuam sendo renderizados.
- **Caminhos com `&`:** a prévia aceita `&` literal nos atributos dos XMLs do jogo, incluindo nomes de pastas, e preserva entidades XML existentes como `&amp;`. A adaptação acontece apenas na cópia lida pelo parser; o texto do editor e o conteúdo salvo mantêm a escrita original.
- **Console / Erros:** mostra problemas do XML e imagens ausentes, com arquivo, objeto, linha e caminho resolvido. Um duplo clique leva à linha. Após corrigir/copiar uma imagem, use Verificar novamente. A verificação considera também imagens de hover/pressionado e aceita os PNGs alternativos de arquivos TGA/DDS.

Os controles já suportados pelo renderizador original continuam sendo usados na prévia; ela não executa a interface dentro do jogo.

## Atalhos

| Atalho | Ação |
| --- | --- |
| Ctrl+S | Salvar aba atual e mantê-la aberta |
| Ctrl+Shift+S | Salvar todas as abas alteradas |
| Ctrl+W | Fechar aba atual |
| Ctrl+Tab / Ctrl+Shift+Tab | Próxima / anterior aba |

## Compilação e testes

Abra `UIEdit.sln` no Visual Studio com as ferramentas de desenvolvimento desktop .NET e o targeting pack do .NET Framework 4.8. Compile a configuração Release com a plataforma `x64` para 64 bits ou `x86` para 32 bits.

As DLLs x64 ficam em `Library/x64`. A origem, as licenças e o procedimento de reprodução estão em [Library/x64/README.md](Library/x64/README.md). Para prepará-las novamente usando o pacote oficial com SHA-256 verificado:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build\setup-freeimage-x64.ps1
```

O cache de 64 MiB limita apenas as referências mantidas no cache. A prévia em tela, o WPF e os buffers temporários também consomem RAM. A leitura de PNG também exigia pixels decodificados em memória; a versão x64 oferece mais espaço de endereçamento, sem prometer ganho automático de velocidade.

Para compilar e executar os testes locais com controles WPF reais:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\run-smoke.ps1 -Configuration Release -Platform x64
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\run-smoke.ps1 -Configuration Release -Platform x86
```

O script usa o MSBuild do Visual Studio e o compilador do .NET Framework. Os testes verificam a arquitetura efetiva do processo e geram arquivos sintéticos e capturas na subpasta `smoke` da saída selecionada, sem alterar dados do jogo nem as preferências do usuário. Cobrem temas, abas, histórico de desfazer, cancelamento, gravação UTF-16LE, confirmação de fechamento, falhas de salvamento, imagens ausentes, leitura TGA/DDS em memória, transparência, cache, zoom e layout compacto.
