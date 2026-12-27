using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Legality;

public sealed record BatchLegalizationProgress(
    int Processed,
    int Total,
    string CurrentLabel);

public sealed record BatchLegalizationResult(
    int TargetCount,
    int ProcessedCount,
    int LegalizedCount,
    int StillFishyCount,
    int FailedCount,
    bool WasCancelled,
    IReadOnlyList<LegalityReportEntry> UpdatedEntries,
    IReadOnlyDictionary<PokemonSlotRef, LegalizationChanges> ChangesBySlot);

/// <summary>Legalizes Gen 1–7 Pokémon with a shared budget for preserving details and rebuilding.</summary>
public sealed class LegalizationService
{
    public const int DefaultTimeoutSeconds = 12;
    public const int DefaultBatchPerPokemonTimeoutSeconds = 5;

    public static bool SupportsSave(SaveFile save) =>
        save is SAV1 or SAV2 or SAV3 or SAV4 or SAV5 || ThreeDsSave.Supports(save);

    public static bool SupportsEntity(PKM pk) =>
        pk is PK1 or PK2 or PK3 or PK4 or PK5 or PK6 or PK7;

    public Task<LegalizationOutcome> LegalizeAsync(
        PKM pk,
        SaveFile sav,
        IProgress<string>? progress = null,
        CancellationToken ct = default,
        int? timeoutSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(pk);
        ArgumentNullException.ThrowIfNull(sav);

        return Task.Run(
            () => LegalizeInternal(pk, sav, progress, ct, timeoutSeconds ?? DefaultTimeoutSeconds),
            ct);
    }

    public Task<BatchLegalizationResult> LegalizeBatchAsync(
        SaveSession session,
        IReadOnlyList<LegalityReportEntry> entries,
        IProgress<BatchLegalizationProgress>? progress = null,
        CancellationToken cancellationToken = default,
        int perPokemonTimeoutSeconds = DefaultBatchPerPokemonTimeoutSeconds)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entries);

        return Task.Run(
            () => LegalizeBatchInternal(session, entries, progress, cancellationToken, perPokemonTimeoutSeconds),
            cancellationToken);
    }

    private BatchLegalizationResult LegalizeBatchInternal(
        SaveSession session,
        IReadOnlyList<LegalityReportEntry> entries,
        IProgress<BatchLegalizationProgress>? progress,
        CancellationToken ct,
        int perPokemonTimeoutSeconds)
    {
        var updatedList = entries.ToList();
        var targets = entries
            .Where(e => e.Status is LegalityStatus.Illegal or LegalityStatus.Fishy && !session.IsProtected(e.Slot))
            .OrderBy(static e => e.Status == LegalityStatus.Illegal ? 0 : 1)
            .ToList();

        var changesBySlot = new Dictionary<PokemonSlotRef, LegalizationChanges>();
        var processed = 0;
        var legalized = 0;
        var stillFishy = 0;
        var failed = 0;
        var cancelled = false;

        for (var i = 0; i < targets.Count; i++)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            var entry = targets[i];
            progress?.Report(new BatchLegalizationProgress(i, targets.Count, $"{entry.SpeciesName} ({entry.Location})"));

            LegalizationOutcome outcome;
            try
            {
                outcome = LegalizeInternal(entry.Pokemon, session.SaveFile, progress: null, ct, perPokemonTimeoutSeconds);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                break;
            }
            catch (Exception ex)
            {
                Trace.TraceError("Could not legalize a batch entry: {0}", ex);
                outcome = new LegalizationFailure(entry.Pokemon, "Could not legalize this Pokémon.");
            }

            processed++;
            if (outcome is not LegalizationSuccess success)
            {
                failed++;
                continue;
            }

            session.SetSlot(entry.Slot, success.Pokemon, EntityImportSettings.None);
            var stored = session.GetSlot(entry.Slot);
            var rebuiltEntry = LegalityReportService.BuildEntry(session, entry.Slot, stored);

            var idx = updatedList.FindIndex(e => e.Slot == entry.Slot);
            if (idx >= 0)
            {
                updatedList[idx] = rebuiltEntry;
            }

            switch (rebuiltEntry.Status)
            {
                case LegalityStatus.Legal:
                    legalized++;
                    var diff = PkmDiffer.Diff(entry.Pokemon, stored);
                    if (!diff.IsEmpty)
                    {
                        changesBySlot[entry.Slot] = diff;
                    }
                    break;
                case LegalityStatus.Fishy:
                    stillFishy++;
                    var fishyDiff = PkmDiffer.Diff(entry.Pokemon, stored);
                    if (!fishyDiff.IsEmpty)
                    {
                        changesBySlot[entry.Slot] = fishyDiff;
                    }
                    break;
                default:
                    failed++;
                    break;
            }
        }

        progress?.Report(new BatchLegalizationProgress(processed, targets.Count, cancelled ? "Cancelled" : "Done"));

        return new BatchLegalizationResult(
            TargetCount: targets.Count,
            ProcessedCount: processed,
            LegalizedCount: legalized,
            StillFishyCount: stillFishy,
            FailedCount: failed,
            WasCancelled: cancelled,
            UpdatedEntries: updatedList,
            ChangesBySlot: changesBySlot);
    }

    private static LegalizationOutcome LegalizeInternal(
        PKM pk,
        SaveFile sav,
        IProgress<string>? progress,
        CancellationToken ct,
        int budgetSeconds)
    {
        if (pk.Species == 0)
        {
            return new LegalizationFailure(sav.BlankPKM, "Invalid species.");
        }

        if (!SupportsSave(sav) || !SupportsEntity(pk))
        {
            return new LegalizationFailure(pk.Clone(), "Auto-Legalize is not supported for this save format.");
        }

        var budget = TimeSpan.FromSeconds(Math.Max(2, budgetSeconds));
        using var lockWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lockWait.CancelAfter(TimeSpan.FromSeconds(Math.Max(15, budgetSeconds * 2)));
        PkhexLegalityContext lockScope;
        try
        {
            lockScope = new PkhexLegalityContext(sav, lockWait.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new LegalizationTimeout(pk.Clone(), "Legalization budget exhausted waiting for PKHeX.");
        }
        using var context = lockScope;

        var timer = Stopwatch.StartNew();
        using var overall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        overall.CancelAfter(budget);

        var original = pk.Clone();
        var preserveBudget = budget / 2;
        var origLa = new LegalityAnalysis(original);
        var hasValidEncounterMatch = origLa.EncounterMatch is not EncounterInvalid;

        if (hasValidEncounterMatch)
        {
            // 1) Ajuste cirúrgico rápido sobre o próprio PKM mantendo detalhes originais.
            progress?.Report("Trying surgical fix (preserve-details)...");
            PKM? surgical = null;
            using var surgicalDeadline = CancellationTokenSource.CreateLinkedTokenSource(overall.Token);
            var surgicalTime = preserveBudget - timer.Elapsed;
            if (surgicalTime > TimeSpan.Zero)
            {
                surgicalDeadline.CancelAfter(surgicalTime);
                try
                {
                    surgical = TrySurgicalPreserveFix(original, sav, surgicalDeadline.Token, origLa);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Continue with the remaining budget.
                }
            }
            if (surgical is not null)
            {
                return new LegalizationSuccess(surgical)
                {
                    UsedPreserveMode = true,
                    Changes = PkmDiffer.Diff(original, surgical),
                };
            }
        }

        var set = new ShowdownSet(ShowdownParsing.GetShowdownText(original));

        if (hasValidEncounterMatch)
        {
            // 2) Pass 1: preserve-details buscando encontros compatíveis sem reconstruir do zero.
            var preserveOutcome = RunEncounterLoop(
                set,
                original,
                sav,
                progress,
                ct,
                preserveBudget - timer.Elapsed,
                preserveDetails: true);

            if (preserveOutcome is LegalizationSuccess preserveSuccess)
            {
                return preserveSuccess with
                {
                    UsedPreserveMode = true,
                    Changes = PkmDiffer.Diff(original, preserveSuccess.Pokemon),
                };
            }

            if (ct.IsCancellationRequested)
            {
                return preserveOutcome;
            }
        }

        // 3) Pass 2: fallback rebuild a partir do encontro legal compatível.
        progress?.Report("Rebuilding from compatible encounter (fallback)...");
        var rebuildBudget = budget - timer.Elapsed;
        var rebuildOutcome = RunEncounterLoop(
            set,
            original,
            sav,
            progress,
            ct,
            rebuildBudget,
            preserveDetails: false);

        return rebuildOutcome is LegalizationSuccess rebuildSuccess
            ? rebuildSuccess with
            {
                UsedPreserveMode = false,
                Changes = PkmDiffer.Diff(original, rebuildSuccess.Pokemon),
            }
            : rebuildOutcome;
    }

    private static PKM? TrySurgicalPreserveFix(PKM original, SaveFile sav, CancellationToken ct, LegalityAnalysis originalAnalysis)
    {
        var destType = sav.PKMType;
        var candidate = EntityConverter.ConvertToType(original.Clone(), destType, out _);
        if (candidate is null)
        {
            return null;
        }

        var la0 = original.GetType() == destType ? originalAnalysis : new LegalityAnalysis(candidate);
        if (la0.Valid && LegalityUiHelper.GetStatus(la0) == LegalityStatus.Legal)
        {
            candidate.RefreshChecksum();
            return candidate;
        }

        var enc = la0.EncounterMatch;
        if (enc is EncounterInvalid)
        {
            return null;
        }

        ApplySafeEncounterMetadataFixes(candidate, enc);

        for (var pass = 0; pass < 3; pass++)
        {
            ct.ThrowIfCancellationRequested();
            var la = new LegalityAnalysis(candidate);
            if (la.Valid && LegalityUiHelper.GetStatus(la) == LegalityStatus.Legal)
            {
                candidate.ResetPartyStats();
                candidate.RefreshChecksum();
                return candidate;
            }

            if (!ApplySurgicalStepFixes(candidate, la, enc, sav, ct))
            {
                break;
            }
        }

        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        var finalLa = new LegalityAnalysis(candidate);
        return finalLa.Valid ? candidate : null;
    }

    private static bool ApplySurgicalStepFixes(
        PKM candidate,
        LegalityAnalysis la,
        IEncounterable enc,
        SaveFile sav,
        CancellationToken ct)
    {
        var changed = false;

        if (!MoveResult.AllValid(la.Info.Moves))
        {
            Span<ushort> suggested = stackalloc ushort[4];
            la.GetSuggestedCurrentMoves(suggested);
            candidate.SetMoves(suggested);
            candidate.FixMoves();
            candidate.HealPP();
            changed = true;
        }

        if (candidate.Format >= 6 && !MoveResult.AllValid(la.Info.Relearn))
        {
            Span<ushort> suggestedRelearn = stackalloc ushort[4];
            la.GetSuggestedRelearnMovesFromEncounter(suggestedRelearn, enc);
            candidate.SetRelearnMoves(suggestedRelearn);
            changed = true;
        }

        var hasBallError = la.Results.Any(static r => r is { Judgement: Severity.Invalid, Identifier: CheckIdentifier.Ball });
        if (hasBallError && candidate.Format >= 3)
        {
            BallApplicator.ApplyBallLegalByColor(candidate, la, PersonalColorUtil.GetColor(candidate));
            changed = true;
        }

        var hasRibbonIssue = la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Ribbon });
        if (hasRibbonIssue && candidate.Format >= 3)
        {
            var args = new RibbonVerifierArguments(candidate, enc, la.Info.EvoChainsAllGens);
            RibbonApplicator.FixInvalidRibbons(in args);
            changed = true;
        }

        var hasHeldItemIssue = la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.HeldItem });
        if (hasHeldItemIssue && candidate.HeldItem != 0)
        {
            candidate.HeldItem = 0;
            changed = true;
        }

        var hasEvIssue = la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.EVs });
        if (hasEvIssue && candidate is not GBPKM)
        {
            ClampEvsToLegalBudget(candidate);
            changed = true;
        }

        var hasAbilityIssue = la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Ability });
        if (hasAbilityIssue && candidate.Format >= 3 && candidate.PersonalInfo.AbilityCount > 0)
        {
            var slot = ResolveLegalAbilitySlot(candidate, enc);
            candidate.RefreshAbility(slot);
            changed = true;
        }

        if (candidate is PK6 or PK7)
        {
            if (ApplyThreeDsSurgicalFixes(candidate, la, sav))
            {
                changed = true;
            }
        }

        var hasPidIssue = candidate.Format is 3 or 4
            && la.EncounterMatch is not EncounterInvalid
            && (!la.Info.PIDIVMatches || !la.Info.FrameMatches
                || la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.PID or CheckIdentifier.Encounter }));
        if (hasPidIssue)
        {
            if (TryRepairClassicPidIv(candidate, ct))
            {
                changed = true;
            }
        }

        if (candidate.HeldItem != 0 && !sav.HeldItems.Contains((ushort)candidate.HeldItem))
        {
            candidate.HeldItem = 0;
            changed = true;
        }

        return changed;
    }

    private static bool TryRepairClassicPidIv(PKM candidate, CancellationToken ct)
    {
        var suggestion = PidIvLiveGenerator.SuggestMethod(candidate);
        PIDType[] methods = suggestion.Method is PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_4
            ? [suggestion.Method, PIDType.Method_1, PIDType.Method_2, PIDType.Method_4]
            : [PIDType.Method_1, PIDType.Method_2, PIDType.Method_4];

        var shinyMode = candidate.IsShiny ? ShinyFilterMode.Force : ShinyFilterMode.Avoid;
        using var localCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        localCts.CancelAfter(TimeSpan.FromMilliseconds(1500));

        foreach (var method in methods.Distinct())
        {
            // Tenta preservar IVs primeiro; se nenhum seed existir, rola novos IVs preservando Nature/Gender/Ability.
            foreach (var keepIvs in new[] { true, false })
            {
                try
                {
                    var roll = PidIvLiveGenerator.Roll(
                        candidate,
                        new PidIvRollOptions
                        {
                            Method = method,
                            KeepNature = true,
                            KeepGender = true,
                            KeepAbility = false,
                            KeepIVs = keepIvs,
                            ShinyMode = shinyMode,
                        },
                        cancellationToken: localCts.Token);

                    if (roll is { Succeeded: true, Snapshot: { } snap })
                    {
                        PidIvLiveGenerator.ApplySnapshot(candidate, snap);
                        return true;
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return false;
                }
            }
        }

        return false;
    }

    private static LegalizationOutcome RunEncounterLoop(
        ShowdownSet set,
        PKM? existingPkm,
        SaveFile sav,
        IProgress<string>? progress,
        CancellationToken ct,
        TimeSpan timeout,
        bool preserveDetails)
    {
        var timer = Stopwatch.StartNew();
        var blank = sav.BlankPKM;
        if (ct.IsCancellationRequested)
            return new LegalizationFailure(existingPkm ?? blank, "Legalization cancelled.");
        if (timeout <= TimeSpan.Zero)
            return new LegalizationTimeout(existingPkm ?? blank, "Legalization budget exhausted.");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        var budgetCt = timeoutCts.Token;

        var destType = blank.GetType();

        var probe = blank.Clone();
        probe.Species = set.Species;
        probe.Form = set.Form;
        probe.CurrentLevel = set.Level;

        EncounterMovesetGenerator.OptimizeCriteria(probe, sav);

        var allVersions = GameUtil.GetVersionsWithinRange(probe)
            .Where(v => v.Context != EntityContext.None && v.Generation <= sav.Generation)
            .OrderBy(v => v == sav.Version ? 0 : 1)
            .ThenByDescending(static v => v.Generation)
            .ThenByDescending(static v => (int)v)
            .ToArray();

        var allowed = EncounterMutationUtil.GetSuggested(probe.Context, set.Level);
        var criteria = EncounterCriteria.GetCriteria(set, probe.PersonalInfo, allowed);
        var searchMoves = existingPkm is not null
            ? ReadOnlyMemory<ushort>.Empty
            : set.Moves.AsMemory();

        var encounters = GetAllEncounters(probe, searchMoves, sav.Version, allVersions);

        PKM? bestAttempt = null;
        PKM? bestFishyAttempt = null;
        var attemptCount = 0;

        foreach (var enc in encounters)
        {
            if (ct.IsCancellationRequested)
            {
                return new LegalizationFailure(
                    bestAttempt ?? existingPkm?.Clone() ?? blank,
                    "Legalization cancelled.");
            }

            if (timer.Elapsed >= timeout)
            {
                if (bestFishyAttempt is not null)
                {
                    return new LegalizationSuccess(bestFishyAttempt);
                }

                return new LegalizationTimeout(
                    bestAttempt ?? existingPkm?.Clone() ?? blank,
                    $"Legalization budget exhausted after {attemptCount} encounters.");
            }

            attemptCount++;
            if (enc.Generation > sav.Generation || !IsEncounterValid(set, enc))
            {
                continue;
            }

            progress?.Report($"Trying encounter {attemptCount}: {enc.GetType().Name}...");

            try
            {
                PKM? pk;
                if (preserveDetails && existingPkm is not null)
                {
                    pk = EntityConverter.ConvertToType(existingPkm.Clone(), destType, out _);
                    if (pk is null)
                    {
                        continue;
                    }

                    ApplySafeEncounterMetadataFixes(pk, enc);
                    for (var pass = 0; pass < 3; pass++)
                    {
                        var passLa = new LegalityAnalysis(pk);
                        if (passLa.Valid && LegalityUiHelper.GetStatus(passLa) == LegalityStatus.Legal)
                        {
                            break;
                        }

                        if (!ApplySurgicalStepFixes(pk, passLa, enc, sav, budgetCt))
                        {
                            break;
                        }
                    }
                }
                else
                {
                    var adjustedCriteria = AdjustCriteriaForEncounter(criteria, enc);
                    var raw = enc.ConvertToPKM(sav, adjustedCriteria);

                    if (raw.OriginalTrainerName.Length == 0)
                    {
                        raw.Language = sav.Language > 0 ? sav.Language : (int)LanguageID.English;
                        sav.ApplyTo(raw);
                    }

                    if (raw.IsEgg)
                    {
                        HatchEgg(raw);
                    }

                    pk = EntityConverter.ConvertToType(raw, destType, out _);
                    if (pk is null)
                    {
                        continue;
                    }

                    pk.ApplySetDetails(set);

                    // Em Gen 3/4, aplica correlação PID+IV APÓS ApplySetDetails para que IVs do Set
                    // não quebrem a correlação RNG do encontro.
                    if (enc.Generation is 3 or 4 && enc is not MysteryGift && enc is not IEncounterEgg)
                    {
                        ApplyClassicPidIvPostSet(pk, enc, set, budgetCt);
                    }

                    ApplyPostGenerationFixes(pk, sav, enc);
                }

                pk.ResetPartyStats();
                pk.RefreshChecksum();

                var la = new LegalityAnalysis(pk);
                if (la.Valid && pk.Species == set.Species)
                {
                    if (LegalityUiHelper.GetStatus(la) == LegalityStatus.Legal)
                    {
                        return new LegalizationSuccess(pk);
                    }

                    bestFishyAttempt ??= pk;
                    continue;
                }

                bestAttempt = pk;
            }
            catch (OperationCanceledException)
            {
                // Timeout por tentativa ou cancelamento será tratado na iteração seguinte.
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Failed to use encounter {0}: {1}", enc.GetType().Name, ex);
            }
        }

        if (bestFishyAttempt is not null)
        {
            return new LegalizationSuccess(bestFishyAttempt);
        }

        var fallback = bestAttempt ?? existingPkm?.Clone() ?? blank;
        if (ct.IsCancellationRequested)
            return new LegalizationFailure(fallback, "Legalization cancelled.");
        return timeoutCts.IsCancellationRequested
            ? new LegalizationTimeout(fallback, $"Legalization budget exhausted after {attemptCount} encounters.")
            : new LegalizationFailure(fallback, $"No legal encounter found after {attemptCount} attempt(s).");
    }

    private static void ApplySafeEncounterMetadataFixes(PKM pk, IEncounterable enc)
    {
        switch (enc)
        {
            case MysteryGift mg:
                if (mg.FatefulEncounter)
                {
                    pk.FatefulEncounter = true;
                }
                if (!string.IsNullOrEmpty(mg.OriginalTrainerName))
                {
                    pk.OriginalTrainerName = mg.OriginalTrainerName;
                    pk.TID16 = mg.TID16;
                    pk.SID16 = mg.SID16;
                }
                break;
            case IFixedNature { IsFixedNature: true } fn:
                if (pk.Format >= 5)
                {
                    pk.Nature = fn.Nature;
                }
                else
                {
                    pk.SetPIDNature(fn.Nature);
                }
                break;
        }

        if (pk.CurrentLevel < enc.LevelMin)
        {
            pk.CurrentLevel = enc.LevelMin;
            pk.EXP = Experience.GetEXP(enc.LevelMin, pk.PersonalInfo.EXPGrowth);
        }

        if (pk.Format >= 2)
        {
            if (pk.MetLevel > pk.CurrentLevel)
            {
                pk.MetLevel = pk.CurrentLevel;
            }

            if (pk.MetLevel < enc.LevelMin)
            {
                pk.MetLevel = enc.LevelMin;
            }
        }
    }

    private static void ApplyClassicPidIvPostSet(
        PKM pk,
        IEncounterable enc,
        ShowdownSet set,
        CancellationToken ct)
    {
        if (enc is EncounterTrade3 or EncounterTrade4PID or EncounterTrade4RanchGift or EncounterSlot3XD)
        {
            return;
        }

        var la = new LegalityAnalysis(pk);
        if (la.Info is { PIDIVMatches: true, FrameMatches: true } && pk.IsShiny == set.Shiny)
        {
            return;
        }

        var preferred = enc is EncounterSlot3 && enc.Version == GameVersion.E
            ? PIDType.Method_2
            : PIDType.Method_1;

        PIDType[] methods = [preferred, PIDType.Method_1, PIDType.Method_2, PIDType.Method_4];
        var keepNature = set.Nature != Nature.Random;
        var shinyMode = set.Shiny ? ShinyFilterMode.Force : ShinyFilterMode.Avoid;

        foreach (var method in methods.Distinct())
        {
            using var methodCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            methodCts.CancelAfter(TimeSpan.FromMilliseconds(method == preferred ? 1500 : 1000));

            try
            {
                var roll = PidIvLiveGenerator.Roll(
                    pk,
                    new PidIvRollOptions
                    {
                        Method = method,
                        KeepNature = keepNature,
                        KeepGender = set.Gender is not null,
                        KeepAbility = false,
                        KeepIVs = false,
                        ShinyMode = shinyMode,
                    },
                    cancellationToken: methodCts.Token);

                if (roll is { Succeeded: true, Snapshot: { } snap })
                {
                    PidIvLiveGenerator.ApplySnapshot(pk, snap);
                    return;
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Timeout por método: tenta o próximo método RNG clássico.
            }
        }
    }

    private static void ApplyPostGenerationFixes(PKM pk, SaveFile sav, IEncounterable enc)
    {
        if (enc is MysteryGift mg)
        {
            if (mg.FatefulEncounter)
            {
                pk.FatefulEncounter = true;
            }

            if (!string.IsNullOrEmpty(mg.OriginalTrainerName))
            {
                pk.OriginalTrainerName = mg.OriginalTrainerName;
                pk.TID16 = mg.TID16;
                pk.SID16 = mg.SID16;
            }
        }

        if (pk.CurrentLevel < enc.LevelMin)
        {
            pk.CurrentLevel = enc.LevelMin;
            pk.EXP = Experience.GetEXP(enc.LevelMin, pk.PersonalInfo.EXPGrowth);
        }

        if (pk.Format >= 2 && pk.MetLevel > pk.CurrentLevel)
        {
            pk.MetLevel = pk.CurrentLevel;
        }

        if (enc is IFixedNature { IsFixedNature: true } fn)
        {
            if (pk.Format >= 5) pk.Nature = fn.Nature;
            else pk.SetPIDNature(fn.Nature);
        }

        if (pk is not GBPKM)
        {
            ClampEvsToLegalBudget(pk);
        }

        var moveLa = new LegalityAnalysis(pk);
        var movesChanged = false;
        if (!MoveResult.AllValid(moveLa.Info.Moves))
        {
            Span<ushort> suggestedMoves = stackalloc ushort[4];
            moveLa.GetSuggestedCurrentMoves(suggestedMoves);
            pk.SetMoves(suggestedMoves);
            pk.FixMoves();
            movesChanged = true;
        }

        if (pk.Format >= 6 && !pk.FatefulEncounter)
        {
            Span<ushort> suggestedRelearn = stackalloc ushort[4];
            var relearnLa = movesChanged ? new LegalityAnalysis(pk) : moveLa;
            relearnLa.GetSuggestedRelearnMovesFromEncounter(suggestedRelearn, enc);
            pk.SetRelearnMoves(suggestedRelearn);
        }

        pk.HealPP();

        if (pk.Language <= 0)
        {
            pk.Language = sav.Language > 0 ? sav.Language : (int)LanguageID.English;
        }

        if (pk.HeldItem != 0 && !sav.HeldItems.Contains((ushort)pk.HeldItem))
        {
            pk.HeldItem = 0;
        }

        if (string.IsNullOrEmpty(pk.Nickname) || (!pk.IsNicknamed && pk.Species != enc.Species))
        {
            pk.SetDefaultNickname();
        }

        if (pk.Format >= 3)
        {
            var ribbonLa = movesChanged ? new LegalityAnalysis(pk) : moveLa;
            var args = new RibbonVerifierArguments(pk, enc, ribbonLa.Info.EvoChainsAllGens);
            RibbonApplicator.FixInvalidRibbons(in args);
            BallApplicator.ApplyBallLegalByColor(pk, ribbonLa, PersonalColorUtil.GetColor(pk));
        }

        if (pk is PK6 or PK7)
        {
            if (pk.EncryptionConstant == 0)
            {
                if (pk.Generation <= 5 && pk.PID != 0)
                {
                    pk.EncryptionConstant = pk.PID;
                }
                else
                {
                    pk.SetRandomEC();
                }
            }

            EnsureValidThreeDsRegion(pk, sav, force: false);
            var postLa = new LegalityAnalysis(pk);
            if (!postLa.Valid)
            {
                if (postLa.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Ability }) &&
                    pk.PersonalInfo.AbilityCount > 0)
                {
                    pk.RefreshAbility(ResolveLegalAbilitySlot(pk, enc));
                }

                if (ApplyThreeDsSurgicalFixes(pk, postLa, sav))
                {
                    var secondLa = new LegalityAnalysis(pk);
                    if (!secondLa.Valid)
                    {
                        ApplyThreeDsSurgicalFixes(pk, secondLa, sav);
                    }
                }
            }
        }

        pk.ResetPartyStats();
        pk.RefreshChecksum();
    }

    private static bool EnsureValidThreeDsRegion(PKM pk, SaveFile sav, bool force)
    {
        if (pk is not IRegionOrigin pkRegion)
        {
            return false;
        }

        if (!force && pkRegion.Country != 0)
        {
            return false;
        }

        byte consoleRegion;
        byte country;
        byte region;
        if (sav is IRegionOrigin savRegion && savRegion.Country != 0)
        {
            consoleRegion = savRegion.ConsoleRegion;
            country = savRegion.Country;
            region = savRegion.Region;
        }
        else
        {
            // Valid North America (USA / California) 3DS defaults accepted for all Gen 6–7 languages.
            consoleRegion = 1;
            country = 49;
            region = 7;
        }

        var changed = pkRegion.ConsoleRegion != consoleRegion ||
                      pkRegion.Country != country ||
                      pkRegion.Region != region;
        pkRegion.ConsoleRegion = consoleRegion;
        pkRegion.Country = country;
        pkRegion.Region = region;

        if (pk is IGeoTrack geo && pk.CurrentHandler == 1 && geo.Geo1_Country == 0)
        {
            geo.Geo1_Country = country;
            geo.Geo1_Region = region;
            changed = true;
        }

        return changed;
    }

    private static int ResolveLegalAbilitySlot(PKM candidate, IEncounterable enc)
    {
        var maxSlot = Math.Max(0, candidate.PersonalInfo.AbilityCount - 1);
        if (candidate.Format is 3 or 4)
        {
            return Math.Clamp((int)(candidate.PID & 1u), 0, maxSlot);
        }

        if (enc is IEncounterTemplate template)
        {
            switch (template.Ability)
            {
                case AbilityPermission.OnlyFirst:
                    return 0;
                case AbilityPermission.OnlySecond:
                    return Math.Min(1, maxSlot);
                case AbilityPermission.OnlyHidden:
                    return Math.Min(2, maxSlot);
                case AbilityPermission.Any12:
                    if (candidate.Format == 5)
                    {
                        return Math.Clamp((int)((candidate.PID >> 16) & 1u), 0, Math.Min(1, maxSlot));
                    }
                    return candidate.AbilityNumber == 2 ? Math.Min(1, maxSlot) : 0;
                case AbilityPermission.Any12H:
                    return candidate.AbilityNumber switch
                    {
                        4 when maxSlot >= 2 => 2,
                        2 when maxSlot >= 1 => 1,
                        _ => 0,
                    };
            }
        }

        return candidate.Format == 5
            ? Math.Clamp((int)((candidate.PID >> 16) & 1u), 0, maxSlot)
            : 0;
    }

    private static bool ApplyThreeDsSurgicalFixes(PKM candidate, LegalityAnalysis la, SaveFile sav)
    {
        var changed = false;

        if (candidate.EncryptionConstant == 0 ||
            la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.EC }))
        {
            if (candidate.Generation <= 5 && candidate.PID != 0)
            {
                candidate.EncryptionConstant = candidate.PID;
            }
            else
            {
                candidate.SetRandomEC();
            }
            changed = true;
        }

        if (candidate.MetDate is null &&
            la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Encounter or CheckIdentifier.Egg }))
        {
            candidate.MetDate = DateOnly.FromDateTime(DateTime.Today);
            changed = true;
        }

        if (la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Geography }))
        {
            if (EnsureValidThreeDsRegion(candidate, sav, force: true))
            {
                changed = true;
            }
        }

        var hasHandlerOrMemoryIssue = la.Results.Any(static r =>
            r is { Valid: false, Identifier: CheckIdentifier.Memory or CheckIdentifier.Trainer });
        if (hasHandlerOrMemoryIssue)
        {
            var isSaveOt = candidate.Version == sav.Version &&
                           candidate.ID32 == sav.ID32 &&
                           candidate.OriginalTrainerGender == sav.Gender &&
                           string.Equals(candidate.OriginalTrainerName, sav.OT, StringComparison.Ordinal);

            if (isSaveOt && candidate.CurrentHandler != 0)
            {
                candidate.CurrentHandler = 0;
                candidate.HandlingTrainerName = string.Empty;
                candidate.HandlingTrainerGender = 0;
                changed = true;
            }
            else if (!isSaveOt && !string.IsNullOrWhiteSpace(sav.OT))
            {
                if (candidate.CurrentHandler != 1 ||
                    !string.Equals(candidate.HandlingTrainerName, sav.OT, StringComparison.Ordinal) ||
                    candidate.HandlingTrainerGender != sav.Gender)
                {
                    candidate.CurrentHandler = 1;
                    candidate.HandlingTrainerName = sav.OT;
                    candidate.HandlingTrainerGender = sav.Gender;
                    changed = true;
                }
            }

            if (candidate is ITrainerMemories mem &&
                la.Results.Any(static r => r is { Valid: false, Identifier: CheckIdentifier.Memory }))
            {
                if (candidate.CurrentHandler == 0)
                {
                    if (mem.HandlingTrainerMemory != 0 || mem.HandlingTrainerMemoryVariable != 0 ||
                        mem.HandlingTrainerMemoryIntensity != 0 || mem.HandlingTrainerMemoryFeeling != 0)
                    {
                        mem.HandlingTrainerMemory = 0;
                        mem.HandlingTrainerMemoryVariable = 0;
                        mem.HandlingTrainerMemoryIntensity = 0;
                        mem.HandlingTrainerMemoryFeeling = 0;
                        changed = true;
                    }
                }
                else
                {
                    if (mem.HandlingTrainerMemory == 0)
                    {
                        mem.HandlingTrainerMemory = 4; // Met at / traded memory fallback
                        mem.HandlingTrainerMemoryIntensity = 1;
                        mem.HandlingTrainerMemoryFeeling = 1;
                        changed = true;
                    }
                }

                if (candidate.Generation < 6 &&
                    (mem.OriginalTrainerMemory != 0 || mem.OriginalTrainerMemoryVariable != 0 ||
                     mem.OriginalTrainerMemoryIntensity != 0 || mem.OriginalTrainerMemoryFeeling != 0))
                {
                    mem.OriginalTrainerMemory = 0;
                    mem.OriginalTrainerMemoryVariable = 0;
                    mem.OriginalTrainerMemoryIntensity = 0;
                    mem.OriginalTrainerMemoryFeeling = 0;
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static void ClampEvsToLegalBudget(PKM pk)
    {
        Span<int> evs =
        [
            Math.Clamp(pk.EV_HP, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
            Math.Clamp(pk.EV_ATK, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
            Math.Clamp(pk.EV_DEF, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
            Math.Clamp(pk.EV_SPA, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
            Math.Clamp(pk.EV_SPD, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
            Math.Clamp(pk.EV_SPE, 0, PokemonEditorModel.MaxEvPerStatGen3To5),
        ];

        var remaining = PokemonEditorModel.MaxTotalEvGen3To5;
        for (var i = 0; i < evs.Length; i++)
        {
            if (evs[i] > remaining)
            {
                evs[i] = remaining;
            }
            remaining -= evs[i];
        }

        pk.EV_HP = evs[0];
        pk.EV_ATK = evs[1];
        pk.EV_DEF = evs[2];
        pk.EV_SPA = evs[3];
        pk.EV_SPD = evs[4];
        pk.EV_SPE = evs[5];
    }

    internal static bool IsEncounterValid(ShowdownSet set, IEncounterable enc)
    {
        if (enc.Generation > 2 && enc.LevelMin > set.Level)
        {
            return false;
        }

        if (set.Shiny && enc.Shiny == Shiny.Never)
        {
            return false;
        }

        if (!set.Shiny && enc.Shiny.IsShiny())
        {
            return false;
        }

        return set.Gender is null || enc is not IFixedGender { IsFixedGender: true } fg || fg.Gender == set.Gender;
    }

    private static EncounterCriteria AdjustCriteriaForEncounter(
        EncounterCriteria criteria,
        IEncounterable enc) =>
        enc is IFixedNature { IsFixedNature: true }
            ? criteria with { Nature = Nature.Random }
            : criteria;

    private static IEnumerable<IEncounterable> GetAllEncounters(
        PKM probe,
        ReadOnlyMemory<ushort> moves,
        GameVersion preferredVersion,
        GameVersion[] allVersions)
    {
        var hasPreferred = Array.IndexOf(allVersions, preferredVersion) >= 0;
        GameVersion[] nativeOnly = hasPreferred ? [preferredVersion] : [];
        GameVersion[] others = hasPreferred
            ? allVersions.Where(v => v != preferredVersion).ToArray()
            : allVersions;

        foreach (var group in new[] { nativeOnly, others })
        {
            if (group.Length == 0)
            {
                continue;
            }

            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(probe, moves, group))
            {
                yield return enc;
            }

            var origForm = probe.Form;
            var fc = probe.PersonalInfo.FormCount;
            if (fc == 0)
            {
                continue;
            }

            for (byte f = 0; f < fc; f++)
            {
                if (f == origForm || FormInfo.IsBattleOnlyForm(probe.Species, f, probe.Format))
                {
                    continue;
                }

                probe.Form = f;
                probe.SetGender(probe.GetSaneGender());

                foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(probe, moves, group))
                {
                    yield return enc;
                }
            }

            probe.Form = origForm;
        }
    }

    private static void HatchEgg(PKM pk)
    {
        pk.IsEgg = false;
        if (pk.Format >= 4)
        {
            pk.EggMetDate = pk.MetDate;
            pk.EggLocation = pk.MetLocation;
            pk.MetDate = DateOnly.FromDateTime(DateTime.Now);
            if (pk is PK6)
            {
                pk.MetLocation = pk.Version is GameVersion.OR or GameVersion.AS
                    ? Locations.HatchLocation6AO
                    : Locations.HatchLocation6XY;
            }
            else if (pk is PK7)
            {
                pk.MetLocation = Locations.HatchLocation7;
            }
        }
    }
}
