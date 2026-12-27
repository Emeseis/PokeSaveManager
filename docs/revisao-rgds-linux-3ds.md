# PokéSaveManager no RG DS · revisão de 26/12/2026

> Registro histórico. Para o suporte atual, consulte o [README](../README.md) e os [testes dos saves Nano](nano-save-cache.md).

Escopo proposto para o próximo ciclo, mantendo Gen 1–5 e a interface atual. Incluir X/Y, Omega Ruby/Alpha Sapphire, Sun/Moon e Ultra Sun/Ultra Moon. Não incluir Let's Go, demos ou outras plataformas por coincidência de geração. Atualizar AGENTS.md e README quando a ampliação entrar em implementação, indicando capacidades por jogo.

## Evidência e limites

- [testado] Linux, SDK .NET 11.0.101, workload Android 37.2.31, PKHeX.Core 26.12.2. Os 250 testes Release do Core passaram. O sandbox bloqueou o socket do VSTest e a primeira compilação parou de avançar. Em cópia limpa de HEAD fora do sandbox, Release terminou com zero erros e dois avisos. apksigner confirmou v3. aapt confirmou minSdk 29, target 34, arm64-v8a e MainActivity. APK inclui libe_sqlite3.so ARM64. Isso não valida a assinatura para atualizar instalações anteriores.
- [adb: getprop; dumpsys display] anbernicrgds, Core 1.5.2, displays 0 e 2. [adb: test -d; stat -c %s] Um main de 483328 bytes sob /sdcard/azahar-nano/sdmc/Nintendo 3DS/*/*/title/00040000/*/data/00000001/main. Tamanho compatível com ORAS. Nenhum conteúdo lido. RetroArch/saves existe. Drastic/saves e drastic-nano ausentes nessa leitura. Manter caminhos antigos e a exclusão de Drastic/backup.
- [testado] Sonda temporária com SaveUtil.TryGetSaveFile, nome lógico main, Write em memória e nova leitura de x.sav e moon.sav. Mesmos tipos, checksums válidos antes e depois. Não houve comparação de identidade byte a byte. Para os quatro formatos, consulta das propriedades de instâncias novas da biblioteca.

| Formato | Bytes | Boxes | Máx. espécie | Máx. golpe | Máx. habilidade |
|---|---:|---:|---:|---:|---:|
| SAV6XY | 415232 | 31 | 721 | 617 | 188 |
| SAV6AO | 483328 | 31 | 721 | 621 | 191 |
| SAV7SM | 441856 | 32 | 802 | 719 | 232 |
| SAV7USUM | 445440 | 32 | 807 | 728 | 233 |

Usar os limites do save concreto. Um máximo numérico não garante que a entrada exista ou seja válida para aquela versão. A validação de ORAS e USUM com partidas reais continua pendente. Nenhum deploy, operação na interface do aparelho ou escrita em saves ocorreu nesta revisão.

## 1 · Linux e integração do aparelho

Comandos locais a partir da raiz, sem instalação no RG DS

```sh
dotnet test tests/PokeSaveManager.Core.Tests/PokeSaveManager.Core.Tests.csproj -c Release
dotnet build src/PokeSaveManager.Android/PokeSaveManager.Android.csproj -c Release -t:SignAndroidPackage
```

- README e scripts/deploy.ps1, scripts/sync-sprites.ps1. PowerShell ausente aqui. Oferecer entrada Bash ou Python para build/teste e fluxo separado para dispositivo. Validar JDK, SDK, workload, assinatura, pacote e APK recém-gerado. Evitar o fallback para o primeiro APK da pasta nas linhas 38–40. Conferir certificado da instalação antes de atualizar. Não desinstalar como solução automática para troca de chave.
- AndroidManifest.xml e csproj. XA4211 e XA1006 indicam compilação API 37 com target 34. Manter 34 como referência inicial do aparelho, avaliar mudança de target em teste isolado com armazenamento, SAF, insets, foco e botão Voltar. Não há erro de ABI. Testar descoberta pelo Nano com a Activity atual antes de acrescentar LEANBACK_LAUNCHER.
- deploy.ps1:59–124 instala e concede acesso antes de verificar displays, usa 2 ou 0 e escreve três propriedades do Nano. Separar inventário de instalação, permissão e abertura. Confirmar modelo, versão, edição, tela e estado anterior. Exigir aprovação e reversão por operação. Preferir abertura pelo Nano. Não automatizar setprop com base apenas no serviço ativo. Conferir foco por display, menu_active, cc.active, entrada e visibilidade física. A referência local de 24/12 validou essas telas no diagnóstico.
- Infrastructure/GamepadInputHelper.cs:54–59 inverte X/Y em relação ao README e à medição física de 19 etapas. Corrigir no helper e conferir PartyBoxFragment:252–266, PidIvLiveFragment:203, Bag, Bank, Trainer e SearchablePickerDialog. Esperado X para PID e Y para mover. MainActivity:495 processa gatilhos analógicos. Não há leitura explícita de HAT_X/Y. Medir primeiro a navegação padrão do Android. Se falhar, centralizar transições, repetição e reset ao perder foco, evitando duplicar eventos de teclado. Testar também editor e diálogos, que recebem entrada em janelas próprias. Manter gatilhos digitais.
- Exercitar troca de foco, teclado, retorno do SAF e recriação de Activity com SessionDraftStore, edição em clone e troca pendente. Confirmar cancelamento e recuperação sem salvar automaticamente. Validar SQLite/WAL e acesso a pastas com a identidade do app. A leitura ADB não demonstra permissão do app.

## 2 · Descoberta e proteção dos dados

- Saves/SaveDiscoveryService.cs:6–45,149 e SaveFileLoader.cs:36–39,121. Adicionar plataforma 3DS e busca restrita ao padrão observado. Aceitar main exato nesse contexto, limitar tamanho antes de ler, deduplicar aliases /sdcard e /storage/emulated/0. Não varrer a raiz de armazenamento. Permitir seleção manual via SAF. O teto atual de 2 MiB comporta os quatro formatos.
- Admitir apenas os quatro tipos adicionais depois da identificação pelo PKHeX. Preservar o tratamento Gen 4/5. Isolar saves inválidos, truncados ou com checksums incorretos de qualquer escrita. Mostrar jogo, treinador e origem distinguível no resultado. Primeiro marco somente leitura, com bloqueio também nos serviços de mutação, Bank, Trade e restauração.
- Saves/SaveBackupService.cs:199–236 já verifica hash, formato, versão e caminho quando disponíveis. UI/Saves/SavesFragment.cs:317,369–397 lista por nome e data e admite destino por nome para origem desconhecida. Vários arquivos main podem pertencer ao mesmo jogo. Exigir vínculo confiável para restauração direta de main. Exportar para cópia se faltar origem. Não renomear o main ativo. Preservar .bak, hash do original, temporário no mesmo diretório e substituição atômica. Reabrir e validar a saída antes da substituição. Fechar o emulador antes do teste, sem retomada por save state.
- Testar dois main homônimos, inclusive da mesma versão, mudança externa durante edição, recuperação de interrupção e cópia SAF. Usar apenas fixtures ou cópias isoladas. Conferir que o emulador carrega o progresso de uma cópia editada antes de liberar escrita direta.

## 3 · Cobertura funcional por versão

| Área e referência | Mudança e teste de aceitação |
|---|---|
| Runtime/PkhexRuntimeInfo:23, Editing/PokemonEditorModel:714,840, Search/SearchService:15–16,265–335 | Remover tetos globais 649/559/164 e lista de origens antiga. Usar contexto do jogo para itens, habilidades, ataques, formas e origens. Testar entradas exclusivas de ORAS e USUM no par anterior. |
| Editing/PidIvLiveGenerator:288, UI/Editor/PidIvLiveFragment:147 | Formatos 6/7 cairiam em RollGen34. Bloquear até existir estratégia própria. Preservar EncryptionConstant, PID, shiny, natureza, habilidade e dados de encontro conforme origem. Distinguir IV real de Hyper Training em Gen 7. Testar Apply/Cancel e Undo. |
| Legality/LegalizationService, PkmDiffer, LegalityFixService | Validar análise antes de permitir reparos. Cobrir memórias, treinador atual, região, relearn moves, encontros fixos e formas. Exibir alterações e impedir perda silenciosa no rebuild. |
| Bank/PokemonBankService:244,422,748–755, BankFragment:374 | O contexto desconhecido cai em Gen5. Mapear PK6 e PK7 explicitamente e rejeitar desconhecidos. Testar depósito, leitura, JSON, duplicatas, retirada e falha de gravação sem perder a entrada. |
| Generation/PokemonTransferService, TradeService, TradeEvolutionService, TradeSaveTransaction | Reaproveitar conversor e diário de transação. Validar compatibilidade por destino mesmo na mesma geração, itens, ovos, formas, evoluções, dados do treinador e transferência progressiva 5→6→7. Bloquear retorno incompatível. Tratar Virtual Console como decisão separada. |
| TrainerInfoService, TrainerBadgeData:95, BagService | Mapear Kalos e Hoenn de ORAS. Modelar progresso de Alola sem presumir oito insígnias. Conferir IDs exibidos, dinheiro, BP, bolsos, limites e itens-chave por título. |
| EncounterService:499–534, PokemonInsertionService:14–26, MysteryGiftService:813 | Substituir fallback PK5 e listas de versões. Adicionar catálogos e cartões WC6/WC7 com validação de slots, versão e compatibilidade. |
| PokedexService, RecordsService, RtcService, FeebasService | Implementar capacidades específicas de Pokédex e registros. Ocultar operações sem equivalente validado. Não aplicar regras de RSE a ORAS pelo nome da região. |
| BatchEditorService:109,684, PreservePkmTypes.xml:37–38, AdvancedSearchFragment:478 | PK6/PK7 já preservados. Ampliar filtros, testes reflexivos, prévia e validação no APK Release. Conferir regras por versão e rollback. |
| Sprites/SpritePaths, Assets/sprites/a, scripts/sync-sprites.ps1:48 | Faltam os 158 arquivos base a_650.png a a_807.png. Ampliar sincronização, inventariar formas, itens e insígnias, conferir licença e capitalização no Linux. Manter fallback offline. |

## 4 · Ordem de entrega

1. Validar Linux, foco, X/Y e navegação com Gen 1–5. Manter os testes existentes verdes antes de alterar as expectativas.
2. Inverter as expectativas de X e Moon em SaveFileLoaderTests:89–103, manter Scarlet rejeitado e testar também formatos fora do escopo da geração 7. Adicionar ORAS e USUM sintéticos e cópias autorizadas. Descoberta e leitura primeiro.
3. Priorizar ORAS para Party/Box, edição em clone, análise de legalidade e exportação verificada. Repetir nos quatro formatos. Só depois validar escrita direta e recuperação.
4. Habilitar por capacidade Trainer, Bag, Bank, Trade, geração, reparos e Tools. Executar testes de regressão em Release no aparelho com cópias. Deixar o redesenho visual para uma etapa independente.
