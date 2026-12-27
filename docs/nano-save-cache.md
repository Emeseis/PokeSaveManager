# Saves Nano no RG DS · leitura, horários e segurança da gravação

Investigação de 27/12/2026 no GammaOS Core 1.5.2, Android 14, arm64.

## Validação do PSM no aparelho

[testado] O usuário confirmou a primeira abertura correta de Platinum em duas tentativas. Para Emerald e Omega Ruby, a verificação inicial foi pelo tempo de jogo. O teste posterior incluiu a exibição dos horários na lista.

[adb: logcat -s PokeSaveManager:I] Antes da correção, duas varreduras encontraram três saves e apenas um horário. Depois da correção, as varreduras das 16h20 e das 16h22 encontraram os três horários em duas aberturas consecutivas.

[adb: content query com includePending=1] Platinum e Omega Ruby tinham registros pendentes, sem data nem tamanho. Emerald já tinha uma entrada publicada. Após a correção, os três registros estavam publicados. O PSM pede ao Android para indexar uma vez por varredura cada save reconhecido com registro ausente ou pendente. O aplicativo não escreve em `IS_PENDING`.

## Divergência entre a montagem emulada e o arquivo do Platinum

- [adb: id -un, ps, getenforce] O ADB já executava como root e o Magisk estava ativo. O PSM executava com usuário de aplicativo. O SELinux estava em modo permissivo. Isso caracteriza a unidade testada.
- [adb: stat, sha256sum] Depois de sair do DraStic, o Platinum em `/data/media/0` tinha conteúdo mais recente que o mesmo caminho relativo em `/storage/emulated/0`. O alias `/sdcard` também retornava o conteúdo antigo. As leituras coincidiram depois da reabertura do PSM. A causa exata da invalidação não foi isolada.
- [testado] Um arquivo sintético de 512 KiB em Download foi criado pela montagem emulada com bytes A e lido para preencher o cache. O ADB substituiu os bytes por B na camada inferior, no mesmo arquivo e sem mudar o tamanho. O leitor nativo descartou os privilégios de root antes de abrir o arquivo pela montagem emulada e executou como usuário shell. O teste não usou o processo do PSM.

| Operação após a alteração | Resultado nas três execuções |
| --- | --- |
| Leitura comum | A |
| Leitura com `O_RDONLY \| O_DIRECT` | B |
| Nova leitura comum | A |
| `fstat` e `statx(AT_STATX_FORCE_SYNC)` | Horário de A |

[testado] O leitor e o arquivo sintético foram removidos e a ausência de ambos foi confirmada. Nenhum save pessoal foi usado no teste sintético.

## Implementação e validação no RG DS

O PSM configura o leitor arm64 antes da recuperação das sessões. A leitura usa o caminho público com `O_DIRECT`, um buffer alinhado a 16 KiB e limite de 2 MiB. A aplicação compara duas leituras independentes. Uma falha ou divergência impede a substituição. A lista mantém `Play time` e ordena pelos horários disponíveis, conforme a seção sobre MediaStore.

[testado] Os testes do Core simulam dados divergentes, verificam a cópia de segurança, a restauração e a troca, e confirmam o bloqueio de uma substituição quando o original muda depois do backup.

### Gravação, restauração e conflitos no aparelho

[testado] Em 27/12/2026, um APK temporário em Release arm64 usou o Core e o leitor `O_DIRECT` da revisão `7cd3b76`. Os emuladores estavam fechados. O diagnóstico usou apenas cópias de [arquivos de teste](../tests/PokeSaveManager.Core.Tests/TestFiles/) e uma pasta própria de backups. Nenhum save pessoal foi aberto ou alterado nesse ensaio.

| Jogo | Geração | Tamanho em bytes | Destino isolado |
| --- | --- | ---: | --- |
| Emerald | 3 | 131072 | `.srm` em subpasta de teste do RetroArch |
| Platinum | 4 | 524288 | `.sav` na mesma subpasta de teste |
| X | 6 | 415232 | `main` em árvore 3DS simulada |
| Moon | 7 | 441856 | `main` em outro título da árvore simulada |

[testado] As horas de jogo serviram como marcadores das versões. Os quatro jogos passaram pelas mesmas etapas.

1. **Leitura e gravação.** A leitura comum ainda mostrava 20 h após uma gravação externa de mesmo tamanho. O Core abriu a versão de 21 h, preservou essa versão no backup automático e gravou a edição de 22 h. A reabertura confirmou o tempo e os checksums.
2. **Restauração.** O Core restaurou os bytes de 21 h, confirmou os checksums e guardou a edição de 22 h em outro backup. Cada backup ficou vinculado ao caminho de origem, inclusive os dois arquivos chamados `main`.
3. **Conflito.** Com a sessão de 21 h aberta e uma edição de 24 h em memória, uma gravação externa mudou o arquivo para 23 h. A leitura comum ainda retornava 21 h. O Core recusou as quatro gravações, manteve as edições em memória e preservou a versão externa sem criar backups adicionais.

[adb: cmp, find] Os quatro arquivos finais e os oito backups coincidiram byte a byte com as versões esperadas. Não restaram arquivos `.tmp`. [adb: content query, pm list packages, appops get] A limpeza removeu os 38 arquivos de teste, as duas árvores temporárias, os 52 registros do MediaStore e o APK de diagnóstico. O acesso a arquivos já estava permitido para o diagnóstico. Nenhuma concessão adicional foi necessária.

### O que falta validar

- Exercitar a gravação, a seleção do backup, a restauração e o aviso de conflito pela interface do PSM com toque e controle físico. Conferir foco e cancelamento.
- Carregar cópias editadas e restauradas nos emuladores correspondentes, usando o save do jogo e sem retomar um estado antigo. Platinum usou a pasta isolada do RetroArch neste ensaio. A gravação na pasta do DraStic Nano continua sem confirmação.
- A cobertura de gravação no aparelho se limita aos quatro títulos da tabela. A exibição do horário de Omega Ruby foi confirmada separadamente.

Para repetir os testes, use apenas cópias isoladas, mantenha os emuladores fechados durante as edições e obtenha autorização para cada alteração no RG DS.

### Referência técnica

O [daemon FUSE do Android](https://android.googlesource.com/platform/packages/providers/MediaProvider/+/refs/heads/master/jni/FuseDaemon.cpp) trata `O_DIRECT` na camada FUSE e pode remover essa opção na camada inferior do volume primário. A referência descreve o AOSP e não identifica a revisão exata do firmware testado.

## Extensão ao RetroArch Nano e ao Azahar Nano

[testado] O usuário confirmou duas primeiras aberturas corretas com Platinum no PSM. Para os demais emuladores, o teste no RG DS usou um leitor nativo sem root, buffer alinhado a 16 KiB e leituras de 128 KiB até EOF. A preparação das versões sintéticas A e B usou o ADB. O leitor não acessou saves pessoais.

| Pasta ou grupo de teste | Tamanhos em bytes |
| --- | --- |
| ROMs/gb, ROMs/gbc e ROMs/gba | 32768, 65584, 131072 |
| RetroArch/saves | 131088 |
| azahar-nano/psm-test | 415232, 483328, 441856, 445440 |

[testado] Nas oito amostras, antes da alteração as quatro leituras retornaram A. Depois da alteração na camada inferior, a sequência comum, direta, direta, comum retornou A, B, B, A em duas execuções. A limpeza foi confirmada. O teste do Azahar usou uma pasta isolada fora dos títulos.

[testado] O Core foi testado com arquivos de GB, GBC, GBA e exemplos de XY, ORAS, SM e USUM em estruturas de título simuladas. Os testes cobrem tamanho desatualizado, abertura, gravação, backup, restauração e falha de leitura. O SAF continua usando documentos sem caminho local.

## Horário via MediaStore

[testado] No RG DS com GammaOS Core 1.5.2, um APK de diagnóstico separado, sem root e com acesso a todos os arquivos já permitido pelo sistema, consultou três amostras sintéticas. O ADB simulou uma gravação de mesmo tamanho pela camada inferior. O teste não usou saves pessoais. Os horários abaixo são locais em 27/12/2026.

| Amostra | Horário via caminho e O_DIRECT | Horário real de B | MediaStore com descritor aberto antes da nova varredura |
| --- | --- | --- | --- |
| drastic-nano/saves, .sav | 16:08:10 | 16:08:18 | 16:08:18 |
| ROMs/gba, .srm | 16:08:11 | 16:08:18 | 16:08:18 |
| azahar-nano/psm-test, main | 16:08:11 | 16:08:18 | 16:08:18 |

[testado] A consulta a MediaStore.Files por caminho exato só encontrou as amostras depois da primeira chamada a MediaScannerConnection.scanFile. Após a gravação de B, DATE_MODIFIED ainda indicava A. ContentResolver.openFileDescriptor com modo de leitura e Os.fstat no descritor retornaram o horário de B, e a leitura desse descritor retornou B. Uma segunda varredura atualizou DATE_MODIFIED. Outra consulta confirmou o resultado. Após remover os arquivos, foi necessário reindexar os três caminhos para eliminar os registros residuais. A ausência dos registros, das amostras e do APK temporário foi confirmada.

O PSM mantém O_DIRECT como origem dos bytes, backups e verificações. A descoberta consulta o descritor do MediaStore em segundo plano. Quando falta o registro ou o MediaStore o marca como pendente, solicita uma varredura do arquivo já reconhecido e aguarda até dois segundos. Isso modifica o índice do Android. Após a varredura exige uma única entrada publicada no caminho exato. A lista omite a data se o descritor vier da mesma montagem emulada, se a hora mudar durante a leitura ou se o tamanho ou o hash divergir da leitura direta. Saves sem horário ficam no fim da lista com Play time. O teste do Azahar foi feito fora da árvore de títulos. A data é a última modificação do arquivo e pode refletir uma edição pelo PSM.
