# FreeImage para o UI Edit x64

Esta pasta contém as dependências exclusivas da compilação x64. As DLLs x86 originais continuam em `Library/`.

- `FreeImage.dll`: binário oficial x64 da FreeImage 3.18.0, extraído de `FreeImage/Dist/x64/FreeImage.dll`.
- `FreeImageNET.dll`: wrapper C# fornecido no mesmo pacote, compilado para x64 com o compilador do .NET Framework 4.x. Os fontes do wrapper mantêm a identificação original de versão 3.15.1.0; não foram alterados.
- `license-*.txt`: licenças distribuídas pelo projeto FreeImage, copiadas também para a saída do UI Edit x64.

Origem oficial: https://sourceforge.net/projects/freeimage/files/Binary%20Distribution/3.18.0/FreeImage3180Win32Win64.zip/download

SHA-256 do ZIP utilizado:

```text
D546D5F3314DA5DBF6A6E5686585DA9B2A7FAD3DC6DA8F96F252348742247D8E
```

Para reproduzir a preparação das DLLs:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build\setup-freeimage-x64.ps1
```

O script verifica o SHA-256, extrai o binário nativo e as licenças, e compila os fontes oficiais do wrapper para x64. O ZIP e os fontes temporários ficam em `UIEdit/obj/dependencies`, fora do controle de versão.
