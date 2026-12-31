# AEON Hub — revisão de segurança (candidato 0.2.0)

Código separado para revisão. **Não é uma release de produção nem um laudo de que o alerta era falso positivo.**

O ZIP v0.1.2 identificado no log do Defender foi comparado byte a byte com os seis arquivos no commit `dbd1d0a5236baca4aec6eecc5dc69080bb06c3c1`.
SHA-256 do ZIP publicado: `74d8fa17d4f9b01f8aa39f1898c6c11ae4aa6241bc13bd35bf666df09e88b9eb`.
Os seis hashes corresponderam ao catálogo e ao código-fonte daquele commit. Isso não autentica o código nem comprova segurança.
O código anterior baixa e executa scripts, inclusive com política Bypass; tem uma rota de recuperação pelo branch mutável main, e os hashes estão na mesma origem dos arquivos. A verificação de hash não substitui assinatura ou análise antimalware.

Este candidato usa WinForms e .NET Framework do Windows, sem interpretar scripts, executar módulos, alterar registro, instalar, elevar privilégios ou criar processo residente. Mostra versões locais por marcadores, consulta o catálogo sob demanda, abre a página oficial de releases e calcula SHA-256 de arquivo escolhido pelo usuário. O catálogo é informativo; não é uma aprovação de segurança. A instalação automática continua suspensa até analisar o restante da cadeia, provisionar assinatura confiável e testar um instalador com rollback.

Compilação em Windows por meio do compilador C# do .NET Framework:
```
csc /nologo /target:winexe /platform:x64 /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /out:AEONHub.exe Hub.cs
```
Executar `AEONHub.exe --self-test` valida o parser e a lista de módulos; o teste não instala nada. Não execute o ZIP sinalizado, não configure exceções e não desligue as proteções do Windows. A revisão deve ser submetida a validação adicional antes de distribuição.
