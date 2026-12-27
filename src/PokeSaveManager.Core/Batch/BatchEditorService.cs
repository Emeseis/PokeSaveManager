using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Batch;

public sealed class BatchEditorService
{
    private static readonly string[] StatNames = PokemonEditorModel.StatDisplayNames;

    private readonly SearchService _searchService;
    private readonly LegalizationService _legalizationService;
    private readonly LegalityFixService _fixService;

    internal Action<PokemonSlotRef, int>? OnBeforeWriteSlotForTest { get; set; }

    public BatchEditorService(
        SearchService? searchService = null,
        LegalizationService? legalizationService = null,
        LegalityFixService? fixService = null)
    {
        _searchService = searchService ?? new SearchService();
        _legalizationService = legalizationService ?? new LegalizationService();
        _fixService = fixService ?? new LegalityFixService();
    }

    public static IReadOnlyList<BatchPresetDefinition> GetPresets() =>
    [
        new(
            BatchPresetId.SyncOtToSave,
            "Sync OT to Save",
            "Match OT Name, TID, SID, OT Gender, and Language to the open save.",
            IsFeatured: true,
            [new BatchRule(BatchOperationKind.SyncOtToSave)]),
        new(
            BatchPresetId.MaxFriendship,
            "Max Friendship",
            "Set Friendship to 255 (Gen 2–7).",
            IsFeatured: true,
            [new BatchRule(BatchOperationKind.SetFriendship, IntValue: 255)]),
        new(
            BatchPresetId.ClearHeldItems,
            "Clear Held Items",
            "Remove Held Item from all matching Pokémon (Gen 2–7).",
            IsFeatured: true,
            [new BatchRule(BatchOperationKind.ClearHeldItem)]),
        new(
            BatchPresetId.HealPp,
            "Heal PP",
            "Restore current PP of all moves to max (Gen 1–7).",
            IsFeatured: true,
            [new BatchRule(BatchOperationKind.HealPp)]),
        new(
            BatchPresetId.MaxPpUpsAndHeal,
            "Max PP Ups + Heal PP",
            "Set all move PP Ups to 3 and restore PP (Gen 1–7).",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.MaxPpUps), new BatchRule(BatchOperationKind.HealPp)]),
        new(
            BatchPresetId.ClearEvs,
            "Reset EVs / Stat EXP",
            "Clear all EVs (Gen 3–7) or Stat EXP (Gen 1–2) to 0.",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.ClearEvs)]),
        new(
            BatchPresetId.MaximizeIvs,
            "Max IVs / DVs",
            "Set all IVs to 31 (Gen 3–7) or all DVs to 15 (Gen 1–2).",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.MaximizeIvs)]),
        new(
            BatchPresetId.MakeShiny,
            "Make Shiny",
            "Make matching Pokémon Shiny (Gen 2–7).",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.SetShiny, BoolValue: true)]),
        new(
            BatchPresetId.CurePokerus,
            "Mark Pokérus Cured",
            "Set Pokérus to Cured (Strain 1, 0 days; Gen 2–7).",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.SetPokerus, IntValue: (int)BatchPokerusMode.Cured)]),
        new(
            BatchPresetId.ReLegalizeMatches,
            "Re-Legalize Matching",
            "Run Auto-Legalize (preserve-details + fallback) on matching Pokémon (Gen 1–5).",
            IsFeatured: false,
            [new BatchRule(BatchOperationKind.ReLegalize)]),
    ];

    public static IReadOnlyList<BatchOperationDescriptor> GetOperationsForSave(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var gen = save.Generation;

        var supportsLegalityRepairs = LegalizationService.SupportsSave(save);
        BatchOperationDescriptor Op(
            BatchOperationKind kind,
            BatchRuleCategory category,
            string name,
            string desc,
            int minGen = 1,
            int maxGen = 7,
            bool requiresLegalityRepair = false)
        {
            var supported = gen >= minGen && gen <= maxGen && (!requiresLegalityRepair || supportsLegalityRepairs);
            var reason = supported
                ? null
                : requiresLegalityRepair && !supportsLegalityRepairs
                    ? "Legality repairs are not supported for this save format."
                    : $"Requires Gen {minGen}–{maxGen} (current save is Gen {gen}).";
            return new BatchOperationDescriptor(kind, category, name, desc, minGen, maxGen, supported, reason);
        }

        return
        [
            Op(BatchOperationKind.SyncOtToSave, BatchRuleCategory.TrainerOt, "Sync OT to Save", "Copy save OT, TID, SID, Gender, and Language."),
            Op(BatchOperationKind.SetOtName, BatchRuleCategory.TrainerOt, "Set OT Name", "Set Original Trainer name."),
            Op(BatchOperationKind.SetTid, BatchRuleCategory.TrainerOt, "Set TID", "Set 16-bit Trainer ID (0–65535)."),
            Op(BatchOperationKind.SetSid, BatchRuleCategory.TrainerOt, "Set SID", "Set 16-bit Secret ID (0–65535).", minGen: 3),
            Op(BatchOperationKind.SetOtGender, BatchRuleCategory.TrainerOt, "Set OT Gender", "Set Original Trainer gender (Male/Female).", minGen: 2),
            Op(BatchOperationKind.SetLanguage, BatchRuleCategory.TrainerOt, "Set Language", "Set Pokémon language tag.", minGen: 3),
            Op(BatchOperationKind.ResetNickname, BatchRuleCategory.TrainerOt, "Reset Nickname", "Clear custom nickname back to species default."),

            Op(BatchOperationKind.SetLevel, BatchRuleCategory.Level, "Set Level", "Set level (1–100) and recalculate EXP."),
            Op(BatchOperationKind.AddLevels, BatchRuleCategory.Level, "Add / Subtract Levels", "Adjust level by delta (-99..+99) and recalculate EXP."),

            Op(BatchOperationKind.SetBall, BatchRuleCategory.MetBall, "Set Poké Ball", "Set caught Poké Ball.", minGen: 3),
            Op(BatchOperationKind.SetMetLevel, BatchRuleCategory.MetBall, "Set Met Level", "Set Met Level (0–100).", minGen: 2),
            Op(BatchOperationKind.SetMetLocation, BatchRuleCategory.MetBall, "Set Met Location", "Set Met Location ID for this game.", minGen: 2),
            Op(BatchOperationKind.SetMetDate, BatchRuleCategory.MetBall, "Set Met Date", "Set or clear Met Date.", minGen: 4),
            Op(BatchOperationKind.SuggestLegalMetLocation, BatchRuleCategory.MetBall, "Suggest Legal Met Info", "Auto-fill legal Met Location & Met Level.", minGen: 2, maxGen: 7, requiresLegalityRepair: true),

            Op(BatchOperationKind.SetFriendship, BatchRuleCategory.FriendshipCosmetic, "Set Friendship", "Set Friendship / Happiness (0–255).", minGen: 2),
            Op(BatchOperationKind.SetPokerus, BatchRuleCategory.FriendshipCosmetic, "Set Pokérus", "Clear, Infect, or Cure Pokérus.", minGen: 2),
            Op(BatchOperationKind.SetShiny, BatchRuleCategory.FriendshipCosmetic, "Set Shiny State", "Force Shiny or Non-Shiny.", minGen: 2),

            Op(BatchOperationKind.MaximizeIvs, BatchRuleCategory.Ivs, "Maximize All IVs / DVs", "Set all IVs to 31 (Gen 3–7) or DVs to 15 (Gen 1–2)."),
            Op(BatchOperationKind.SetStatIv, BatchRuleCategory.Ivs, "Set Single Stat IV / DV", "Set one stat's IV (0–31) or DV (0–15)."),

            Op(BatchOperationKind.ClearEvs, BatchRuleCategory.Evs, "Clear All EVs / Stat EXP", "Reset all EVs / Stat EXP to 0."),
            Op(BatchOperationKind.SetStatEv, BatchRuleCategory.Evs, "Set Single Stat EV / Stat EXP", "Set one stat's EV (respecting 510 cap) or Stat EXP."),
            Op(BatchOperationKind.ApplyEvPreset, BatchRuleCategory.Evs, "Apply EV / Stat EXP Spread", "Apply a standard competitive EV spread or Max Stat EXP."),

            Op(BatchOperationKind.ClearHeldItem, BatchRuleCategory.ItemMoves, "Clear Held Item", "Remove Held Item.", minGen: 2),
            Op(BatchOperationKind.SetHeldItem, BatchRuleCategory.ItemMoves, "Set Held Item", "Equip a valid Held Item for this save.", minGen: 2),
            Op(BatchOperationKind.HealPp, BatchRuleCategory.ItemMoves, "Heal All Move PP", "Restore current PP for all known moves."),
            Op(BatchOperationKind.MaxPpUps, BatchRuleCategory.ItemMoves, "Max Move PP Ups", "Set PP Ups to 3 on all known moves and heal PP."),

            Op(BatchOperationKind.ReLegalize, BatchRuleCategory.Legality, "Re-Legalize", "Auto-legalize matching Pokémon (preserve-details + fallback).", maxGen: 7, requiresLegalityRepair: true),
            Op(BatchOperationKind.RemoveInvalidRibbons, BatchRuleCategory.Legality, "Remove Invalid Ribbons", "Strip ribbons that are illegal for the encounter.", minGen: 3, maxGen: 7, requiresLegalityRepair: true),
        ];
    }

    public static string FormatCategoryName(BatchRuleCategory category) => category switch
    {
        BatchRuleCategory.TrainerOt => "Trainer / OT",
        BatchRuleCategory.Level => "Level",
        BatchRuleCategory.MetBall => "Met / Ball",
        BatchRuleCategory.FriendshipCosmetic => "Friendship & Cosmetic",
        BatchRuleCategory.Ivs => "IVs / DVs",
        BatchRuleCategory.Evs => "EVs / Stat EXP",
        BatchRuleCategory.ItemMoves => "Item & PP",
        BatchRuleCategory.Legality => "Legality",
        _ => category.ToString(),
    };

    public static string FormatScopeLabel(BatchTargetSelection target, SaveSession? session)
    {
        var boxNum = session is { BoxCount: > 0 }
            ? Math.Clamp(target.CurrentBoxIndex, 0, session.BoxCount - 1) + 1
            : target.CurrentBoxIndex + 1;

        return target.Scope switch
        {
            BatchEditScope.Party => "Party",
            BatchEditScope.CurrentBox => $"Box {boxNum}",
            BatchEditScope.AllBoxes => "All Boxes",
            BatchEditScope.PartyAndCurrentBox => $"Party + Box {boxNum}",
            _ => "All Save",
        };
    }

    public static string FormatRuleSummary(BatchRule rule, SaveFile? save = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        PkhexRuntimeInfo.EnsureInitialized();

        return rule.Kind switch
        {
            BatchOperationKind.SyncOtToSave => "Sync OT to Save",
            BatchOperationKind.SetOtName => $"Set OT Name → \"{rule.StringValue?.Trim() ?? string.Empty}\"",
            BatchOperationKind.SetTid => $"Set TID → {rule.IntValue:D5}",
            BatchOperationKind.SetSid => $"Set SID → {rule.IntValue:D5}",
            BatchOperationKind.SetOtGender => $"Set OT Gender → {(rule.IntValue == 1 ? "♀ Female" : "♂ Male")}",
            BatchOperationKind.SetLanguage => $"Set Language → {rule.ValueDisplayLabel ?? FormatLanguage(rule.IntValue)}",
            BatchOperationKind.ResetNickname => "Reset Nickname to Default",
            BatchOperationKind.SetLevel => $"Set Level → {rule.IntValue}",
            BatchOperationKind.AddLevels => $"Adjust Level → {(rule.IntValue >= 0 ? "+" : string.Empty)}{rule.IntValue}",
            BatchOperationKind.SetBall => $"Set Ball → {rule.ValueDisplayLabel ?? FormatBall(rule.IntValue)}",
            BatchOperationKind.SetMetLevel => $"Set Met Level → {rule.IntValue}",
            BatchOperationKind.SetMetLocation => $"Set Met Location → {rule.ValueDisplayLabel ?? $"Loc #{rule.IntValue}"}",
            BatchOperationKind.SetMetDate => rule.DateValue is { } d
                ? $"Set Met Date → {d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
                : "Clear Met Date",
            BatchOperationKind.SuggestLegalMetLocation => "Suggest Legal Met Info",
            BatchOperationKind.SetFriendship => $"Set Friendship → {rule.IntValue}",
            BatchOperationKind.SetPokerus => $"Set Pokérus → {FormatPokerusMode((BatchPokerusMode)rule.IntValue)}",
            BatchOperationKind.SetShiny => rule.BoolValue ? "Set Shiny → ★ Shiny" : "Set Shiny → Non-Shiny",
            BatchOperationKind.MaximizeIvs => save is { Generation: <= 2 } ? "Maximize All DVs (15)" : "Maximize All IVs (31)",
            BatchOperationKind.SetStatIv => $"Set {GetStatName(rule.StatIndex, save)} {(save is { Generation: <= 2 } ? "DV" : "IV")} → {rule.IntValue}",
            BatchOperationKind.ClearEvs => save is { Generation: <= 2 } ? "Clear All Stat EXP (0)" : "Clear All EVs (0)",
            BatchOperationKind.SetStatEv => $"Set {GetStatName(rule.StatIndex, save)} {(save is { Generation: <= 2 } ? "Stat EXP" : "EV")} → {rule.IntValue}",
            BatchOperationKind.ApplyEvPreset => $"EV Spread → {FormatEvPreset((BatchEvSpreadPreset)rule.IntValue)}",
            BatchOperationKind.ClearHeldItem => "Clear Held Item",
            BatchOperationKind.SetHeldItem => $"Set Held Item → {rule.ValueDisplayLabel ?? FormatItem(rule.IntValue, save)}",
            BatchOperationKind.HealPp => "Heal All Move PP",
            BatchOperationKind.MaxPpUps => "Max Move PP Ups (3) + Heal PP",
            BatchOperationKind.ReLegalize => "Re-Legalize (Auto-Legalize)",
            BatchOperationKind.RemoveInvalidRibbons => "Remove Invalid Ribbons",
            _ => rule.Kind.ToString(),
        };
    }

    public static IReadOnlyList<PickerOption> GetBallOptions(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.balllist;
        var maxBall = Math.Min(save.BlankPKM.MaxBallID, names.Length - 1);
        var list = new List<PickerOption>(Math.Max(0, maxBall));
        for (var i = 1; i <= maxBall; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public static IReadOnlyList<PickerOption> GetHeldItemOptions(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        PkhexRuntimeInfo.EnsureInitialized();
        var list = new List<PickerOption> { new(0, "(None)") };
        if (save.Generation < 2)
        {
            return list;
        }

        var names = GameInfo.Strings.GetItemStrings(save.Context, save.Version);
        foreach (var itemId in save.HeldItems)
        {
            if (itemId == 0 || itemId >= names.Length)
            {
                continue;
            }

            var name = names[itemId];
            if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("???", StringComparison.Ordinal))
            {
                list.Add(new PickerOption(itemId, name));
            }
        }

        return list;
    }

    public static IReadOnlyList<PickerOption> GetMetLocationOptions(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        PkhexRuntimeInfo.EnsureInitialized();
        var locations = GameInfo.GetLocationList(save.Version, save.Context, false);
        return locations.Select(c => new PickerOption(c.Value, c.Text)).ToList();
    }

    public static IReadOnlyList<PickerOption> GetLanguageOptions(SaveFile? save = null)
    {
        List<PickerOption> options =
        [
            new((int)LanguageID.Japanese, "JPN"),
            new((int)LanguageID.English, "ENG"),
            new((int)LanguageID.French, "FRA"),
            new((int)LanguageID.Italian, "ITA"),
            new((int)LanguageID.German, "GER"),
            new((int)LanguageID.Spanish, "SPA"),
            new((int)LanguageID.Korean, "KOR"),
        ];
        if (save is { Generation: >= 7 })
        {
            options.Add(new((int)LanguageID.ChineseS, "CHS"));
            options.Add(new((int)LanguageID.ChineseT, "CHT"));
        }
        return options;
    }

    public static IReadOnlyList<(string Name, string Script)> GetAdvancedScriptTemplates() =>
    [
        ("Set Level 50", ".CurrentLevel=50"),
        ("Set Poké Ball (Gen 3–7)", ".Ball=4"),
        ("Max Friendship (Gen 2–7)", ".CurrentFriendship=255"),
        ("Clear Held Item (Gen 2–7)", ".HeldItem=0"),
        ("Non-Shiny Only → Level 100", "=IsShiny=false\n.CurrentLevel=100"),
    ];

    public Task<BatchDryRunResult> DryRunAsync(
        SaveSession session,
        BatchEditRequest request,
        IProgress<BatchExecutionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);

        return Task.Run(
            () => DryRun(session, request, progress, cancellationToken),
            CancellationToken.None);
    }

    public BatchDryRunResult DryRun(
        SaveSession session,
        BatchEditRequest request,
        IProgress<BatchExecutionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);

        PkhexRuntimeInfo.EnsureInitialized();

        var sw = Stopwatch.StartNew();
        var sourceRevision = session.Revision;
        var validationErrors = new List<string>();
        var hasRules = request.Rules is { Count: > 0 };
        var hasScript = !string.IsNullOrWhiteSpace(request.AdvancedScript);

        if (!hasRules && !hasScript)
        {
            validationErrors.Add("Add at least one rule, preset, or advanced script before running a dry-run.");
        }

        StringInstructionSet[]? scriptSets = null;
        if (hasScript)
        {
            if (!TryParseAdvancedScript(request.AdvancedScript!, out scriptSets, out var scriptParseError))
            {
                validationErrors.Add(scriptParseError);
            }
        }

        if (validationErrors.Count > 0)
        {
            sw.Stop();
            return new BatchDryRunResult(
                DryRunId: Guid.NewGuid(),
                SourceSessionRevision: sourceRevision,
                Request: request,
                TotalScanned: 0,
                MatchedCount: 0,
                ModifiedCount: 0,
                UnchangedCount: 0,
                SkippedCount: 0,
                FailedCount: 0,
                TotalFieldChanges: 0,
                WasCancelled: false,
                ElapsedMs: sw.Elapsed.TotalMilliseconds,
                Previews: [],
                ValidationErrors: validationErrors);
        }

        var save = session.SaveFile;
        var candidates = EnumerateOccupiedSlots(session, request.Target);
        var matched = new List<(PokemonSlotRef Slot, PKM Pokemon)>(candidates.Count);

        foreach (var (slot, pkm) in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                sw.Stop();
                return BuildCancelledDryRun(sourceRevision, request, candidates.Count, sw.Elapsed.TotalMilliseconds);
            }

            if (!request.Target.IncludeEggs && !request.Filter.IsEgg.HasValue && pkm.IsEgg)
            {
                continue;
            }

            if (_searchService.Matches(pkm, request.Filter, save, slot.IsParty, out _))
            {
                matched.Add((slot, pkm));
            }
        }

        var previews = new List<BatchSlotPreview>(matched.Count);
        var slotBytes = new Dictionary<PokemonSlotRef, BatchSlotBytes>();
        var modifiedCount = 0;
        var unchangedCount = 0;
        var skippedCount = 0;
        var failedCount = 0;
        var totalFieldChanges = 0;
        var cancelled = false;

        for (var i = 0; i < matched.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            var (slot, originalRaw) = matched[i];
            var speciesName = GetSpeciesName(originalRaw.Species);
            progress?.Report(new BatchExecutionProgress(i, matched.Count, $"{speciesName} ({slot.DisplayLabel})"));

            var original = originalRaw.Clone();
            var candidate = originalRaw.Clone();
            var notes = new List<string>();
            var appliedAny = false;
            var skippedAny = false;
            string? failedError = null;
            var diff = LegalizationChanges.Empty;
            var changed = false;

            try
            {
                if (hasRules)
                {
                    foreach (var rule in request.Rules)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var stepResult = ApplyStructuredRule(
                            ref candidate,
                            rule,
                            save,
                            slot.IsParty,
                            request.ReLegalizePerPokemonTimeoutSeconds,
                            cancellationToken);

                        if (stepResult.FailedError is not null)
                        {
                            failedError = stepResult.FailedError;
                            break;
                        }

                        if (stepResult.Skipped)
                        {
                            skippedAny = true;
                            if (!string.IsNullOrWhiteSpace(stepResult.Note))
                            {
                                notes.Add(stepResult.Note);
                            }
                        }
                        else
                        {
                            appliedAny = true;
                            if (!string.IsNullOrWhiteSpace(stepResult.Note))
                            {
                                notes.Add(stepResult.Note);
                            }
                        }
                    }
                }

                if (failedError is null && scriptSets is { Length: > 0 })
                {
                    candidate.RefreshChecksum();
                    var scriptRes = ApplyAdvancedScriptSets(candidate, scriptSets, notes);
                    if (scriptRes.FailedError is not null)
                    {
                        failedError = scriptRes.FailedError;
                    }
                    else if (scriptRes.Applied)
                    {
                        appliedAny = true;
                    }
                    else
                    {
                        skippedAny = true;
                    }
                }

                if (failedError is null)
                {
                    if (candidate.Species == 0 || candidate.GetType() != save.PKMType)
                        throw new InvalidOperationException("The rules produced an incompatible Pokémon.");

                    if (slot.IsParty)
                        UpdatePartyStats(original, candidate);
                    candidate.RefreshChecksum();
                    var before = SaveSession.GetSlotSnapshot(slot, original);
                    var after = SaveSession.GetSlotSnapshot(slot, candidate);
                    changed = !before.AsSpan().SequenceEqual(after);
                    if (changed)
                    {
                        diff = PkmDiffer.Diff(original, candidate);
                        if (diff.IsEmpty)
                        {
                            diff = new LegalizationChanges([
                                new(LegalizationChangeCategory.Internal, "Stored Pokémon data", null, "Changed"),
                            ]);
                        }
                        else if (hasScript)
                        {
                            notes.Add("Advanced scripts can change stored fields without individual labels.");
                        }
                        slotBytes.Add(slot, new BatchSlotBytes(before, after));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                break;
            }
            catch (Exception ex)
            {
                Trace.TraceError("Batch preview failed: {0}", ex);
                failedError = "The rules could not be applied to this Pokémon.";
            }
            BatchSlotOutcome outcome;
            if (failedError is not null)
            {
                outcome = BatchSlotOutcome.Failed;
                failedCount++;
            }
            else if (changed)
            {
                outcome = BatchSlotOutcome.Modified;
                modifiedCount++;
                totalFieldChanges += diff.Count;
            }
            else if (skippedAny && !appliedAny)
            {
                outcome = BatchSlotOutcome.Skipped;
                skippedCount++;
            }
            else
            {
                outcome = BatchSlotOutcome.Unchanged;
                unchangedCount++;
            }

            var nickname = string.IsNullOrWhiteSpace(original.Nickname) ? speciesName : original.Nickname;
            previews.Add(new BatchSlotPreview(
                Slot: slot,
                LocationLabel: slot.DisplayLabel,
                Species: original.Species,
                SpeciesName: speciesName,
                Nickname: nickname,
                Level: original.CurrentLevel,
                SpritePath: SpritePaths.GetPokemonSprite(original),
                Outcome: outcome,
                BeforePokemon: original,
                AfterPokemon: candidate,
                Changes: diff,
                Notes: notes,
                ErrorMessage: failedError));
        }

        progress?.Report(new BatchExecutionProgress(previews.Count, matched.Count, cancelled ? "Cancelled" : "Done"));

        var ordered = previews
            .OrderBy(static p => p.Outcome switch
            {
                BatchSlotOutcome.Modified => 0,
                BatchSlotOutcome.Failed => 1,
                BatchSlotOutcome.Skipped => 2,
                _ => 3,
            })
            .ToList();

        sw.Stop();
        return new BatchDryRunResult(
            DryRunId: Guid.NewGuid(),
            SourceSessionRevision: sourceRevision,
            Request: request,
            TotalScanned: candidates.Count,
            MatchedCount: matched.Count,
            ModifiedCount: modifiedCount,
            UnchangedCount: unchangedCount,
            SkippedCount: skippedCount,
            FailedCount: failedCount,
            TotalFieldChanges: totalFieldChanges,
            WasCancelled: cancelled,
            ElapsedMs: sw.Elapsed.TotalMilliseconds,
            Previews: ordered,
            ValidationErrors: []) { Origin = new BatchDryRunOrigin(session, slotBytes) };
    }

    public BatchApplyResult Apply(
        SaveSession session,
        BatchDryRunResult dryRun,
        BatchApplyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(dryRun);

        if (dryRun.WasCancelled)
            return ApplyFailure("Cannot apply a cancelled dry-run. Run Dry-Run Preview again.");
        if (dryRun.ValidationErrors.Count > 0)
            return ApplyFailure(dryRun.ValidationErrors[0]);
        if (dryRun.FailedCount > 0 || dryRun.Previews.Any(static p => p.Outcome == BatchSlotOutcome.Failed))
            return ApplyFailure("The preview contains failed edits. Correct the rules and run it again.");
        if (dryRun.Origin is not { } origin || !ReferenceEquals(origin.Session, session) ||
            session.Revision != dryRun.SourceSessionRevision)
        {
            return ApplyFailure("The save changed since the dry-run. Run Dry-Run Preview again.");
        }

        var modified = dryRun.Previews.Where(static p => p.Outcome == BatchSlotOutcome.Modified).ToList();
        if (modified.Count == 0)
            return ApplyFailure("No Pokémon would be modified by this batch edit.");
        if (options?.BackupService is not { } backupService)
            return ApplyFailure("Batch edits require a safety backup before applying.");

        string? backupPath = null;
        PokemonSlotRef? writing = null;
        try
        {
            var seen = new HashSet<PokemonSlotRef>();
            foreach (var item in modified)
            {
                if (!seen.Add(item.Slot) || !origin.ModifiedSlots.TryGetValue(item.Slot, out var snapshot) ||
                    !session.GetSlotSnapshot(item.Slot).AsSpan().SequenceEqual(snapshot.Before) ||
                    !SaveSession.GetSlotSnapshot(item.Slot, item.AfterPokemon).AsSpan().SequenceEqual(snapshot.After))
                {
                    return ApplyFailure($"The prepared data changed for {item.LocationLabel}. Run Dry-Run Preview again.");
                }
            }
            if (seen.Count != origin.ModifiedSlots.Count)
                return ApplyFailure("The prepared slot list changed. Run Dry-Run Preview again.");

            var working = session.CreateWorkingCopy();
            backupPath = backupService.CreateBackupFromBytes(
                session.FileName, working.SerializeForExport(), options.BackupTimestampUtc, session.FilePath).BackupFilePath;
            for (var i = 0; i < modified.Count; i++)
            {
                var item = modified[i];
                writing = item.Slot;
                OnBeforeWriteSlotForTest?.Invoke(item.Slot, i);
                working.SetSlot(item.Slot, item.AfterPokemon.Clone(), EntityImportSettings.None);
            }

            if (session.Revision != dryRun.SourceSessionRevision)
                return ApplyFailure("The save changed while the batch was being prepared.", backupPath);
            session.PublishWorkingCopy(working);
            return new BatchApplyResult(true, false, modified.Count, dryRun.TotalFieldChanges, backupPath, null, null);
        }
        catch (Exception ex)
        {
            Trace.TraceError("Batch apply failed: {0}", ex);
            var message = writing is { } slot
                ? $"Could not apply the edit at {slot.DisplayLabel}. No batch changes were published."
                : "Could not prepare the batch safety backup. No batch changes were published.";
            return ApplyFailure(message, backupPath, writing);
        }
    }

    private static BatchApplyResult ApplyFailure(
        string message, string? backupPath = null, PokemonSlotRef? failedAt = null) =>
        new(false, failedAt is not null, 0, 0, backupPath, failedAt, message);

    private static void UpdatePartyStats(PKM before, PKM after)
    {
        Span<int> oldEvs = stackalloc int[6];
        Span<int> newEvs = stackalloc int[6];
        before.GetEVs(oldEvs);
        after.GetEVs(newEvs);
        if (before.Species == after.Species && before.Form == after.Form &&
            before.Nature == after.Nature && before.CurrentLevel == after.CurrentLevel &&
            before.GetIVs() == after.GetIVs() && oldEvs.SequenceEqual(newEvs))
            return;

        var hp = after.Stat_HPCurrent;
        var status = after.Status_Condition;
        after.ResetPartyStats();
        after.Stat_HPCurrent = Math.Clamp(hp, 0, after.Stat_HPMax);
        after.Status_Condition = status;
    }

    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026",
        Justification = "PKM, PK1-PA9, BatchInfo, and SlotCache are rooted in PreservePkmTypes.xml.")]
    public static BatchReflectionSelfTestResult VerifyAdvancedReflectionSelfTest()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        (PKM Pokemon, string Property, string Value)[] samples =
        [
            (new PK1 { Species = (ushort)Species.Pikachu }, "DV16", "4660"),
            (new PK2 { Species = (ushort)Species.Pikachu }, "DV16", "4660"),
            (new PK3 { Species = (ushort)Species.Pikachu }, "RibbonChampionG3", "True"),
            (new PK4 { Species = (ushort)Species.Pikachu }, "RibbonChampionSinnoh", "True"),
            (new PK5 { Species = (ushort)Species.Pikachu }, "RibbonChampionSinnoh", "True"),
            (new PK6 { Species = (ushort)Species.Pikachu }, "RibbonChampionKalos", "True"),
            (new PK7 { Species = (ushort)Species.Pikachu }, "RibbonChampionAlola", "True"),
        ];

        var passed = 0;
        try
        {
            foreach (var (pokemon, property, value) in samples)
            {
                pokemon.RefreshChecksum();
                var before = pokemon.Clone();
                if (!EntityBatchEditor.Instance.TryGetHasProperty(pokemon, property, out _))
                    return new BatchReflectionSelfTestResult(false, passed, $"Missing {pokemon.GetType().Name}.{property}.");

                var instruction = StringInstructionSet.GetBatchSets($".{property}={value}".AsSpan())[0];
                EntityBatchEditor.ScreenStrings(instruction.Instructions);
                var result = EntityBatchEditor.Instance.TryModify(pokemon, instruction.Filters, instruction.Instructions);
                var changed = pokemon.Format <= 2
                    ? PokemonStatValues.IvTotal(pokemon) == 10
                    : PkmDiffer.Diff(before, pokemon).Changes.Any(change => change.FieldLabel == "Ribbons");
                if (result != ModifyResult.Modified || !changed)
                    return new BatchReflectionSelfTestResult(false, passed, $"Could not verify {pokemon.GetType().Name}.{property} ({result}).");

                passed++;
            }

            return new BatchReflectionSelfTestResult(true, passed, $"Passed ({passed}/{samples.Length} formats: PK1–PK7, including ribbon differences).");
        }
        catch (Exception ex)
        {
            Trace.TraceError("Batch reflection self-test failed: {0}", ex);
            return new BatchReflectionSelfTestResult(false, passed, "The batch reflection self-test failed.");
        }
    }

    private static List<(PokemonSlotRef Slot, PKM Pokemon)> EnumerateOccupiedSlots(
        SaveSession session,
        BatchTargetSelection target)
    {
        var list = new List<(PokemonSlotRef, PKM)>();
        var save = session.SaveFile;

        var includeParty = target.Scope is BatchEditScope.Party
            or BatchEditScope.PartyAndCurrentBox
            or BatchEditScope.AllSave;

        if (includeParty && save.HasParty)
        {
            for (var i = 0; i < session.PartyCount; i++)
            {
                var pk = session.GetPartySlot(i);
                if (pk.Species > 0)
                {
                    list.Add((PokemonSlotRef.Party(i), pk));
                }
            }
        }

        if (!save.HasBox || session.BoxCount <= 0)
        {
            return list;
        }

        if (target.Scope is BatchEditScope.CurrentBox or BatchEditScope.PartyAndCurrentBox)
        {
            var box = Math.Clamp(target.CurrentBoxIndex, 0, session.BoxCount - 1);
            for (var s = 0; s < session.BoxSlotCount; s++)
            {
                var slot = PokemonSlotRef.Box(box, s);
                if (session.IsProtected(slot))
                {
                    continue;
                }
                var pk = session.GetBoxSlot(box, s);
                if (pk.Species > 0)
                {
                    list.Add((slot, pk));
                }
            }
        }
        else if (target.Scope is BatchEditScope.AllBoxes or BatchEditScope.AllSave)
        {
            for (var b = 0; b < session.BoxCount; b++)
            {
                for (var s = 0; s < session.BoxSlotCount; s++)
                {
                    var slot = PokemonSlotRef.Box(b, s);
                    if (session.IsProtected(slot))
                    {
                        continue;
                    }
                    var pk = session.GetBoxSlot(b, s);
                    if (pk.Species > 0)
                    {
                        list.Add((slot, pk));
                    }
                }
            }
        }

        return list;
    }

    private readonly record struct RuleStepResult(bool Skipped, string? Note = null, string? FailedError = null);

    private RuleStepResult ApplyStructuredRule(
        ref PKM pk,
        BatchRule rule,
        SaveFile save,
        bool isParty,
        int reLegalizeTimeoutSeconds,
        CancellationToken ct)
    {
        switch (rule.Kind)
        {
            case BatchOperationKind.SyncOtToSave:
                pk.OriginalTrainerName = save.OT;
                pk.TID16 = save.TID16;
                if (pk.Format >= 3)
                {
                    pk.SID16 = save.SID16;
                }
                if (pk.Format >= 2)
                {
                    pk.OriginalTrainerGender = save.Gender;
                }
                if (pk.Format >= 3 && save.Language > 0)
                {
                    pk.Language = save.Language;
                }
                return new(false);

            case BatchOperationKind.SetOtName:
                var ot = (rule.StringValue ?? string.Empty).Trim();
                if (ot.Length > pk.MaxStringLengthTrainer)
                {
                    ot = ot[..pk.MaxStringLengthTrainer];
                }
                pk.OriginalTrainerName = ot;
                return new(false);

            case BatchOperationKind.SetTid:
                pk.TID16 = (ushort)Math.Clamp(rule.IntValue, 0, ushort.MaxValue);
                return new(false);

            case BatchOperationKind.SetSid:
                if (pk.Format < 3)
                {
                    return new(true, "Skipped Set SID: not supported in Gen 1–2.");
                }
                pk.SID16 = (ushort)Math.Clamp(rule.IntValue, 0, ushort.MaxValue);
                return new(false);

            case BatchOperationKind.SetOtGender:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set OT Gender: not supported in Gen 1.");
                }
                pk.OriginalTrainerGender = (byte)(rule.IntValue == 1 ? 1 : 0);
                return new(false);

            case BatchOperationKind.SetLanguage:
                if (pk.Format < 3)
                {
                    return new(true, "Skipped Set Language: not supported in Gen 1–2.");
                }
                pk.Language = rule.IntValue;
                return new(false);

            case BatchOperationKind.ResetNickname:
                pk.IsNicknamed = false;
                pk.SetDefaultNickname();
                return new(false);

            case BatchOperationKind.SetLevel:
            {
                var clamped = Experience.ClampLevel((byte)Math.Clamp(rule.IntValue, 1, 100));
                pk.CurrentLevel = clamped;
                pk.EXP = Experience.GetEXP(clamped, pk.PersonalInfo.EXPGrowth);
                return new(false);
            }

            case BatchOperationKind.AddLevels:
            {
                var clamped = Experience.ClampLevel((byte)Math.Clamp(pk.CurrentLevel + rule.IntValue, 1, 100));
                pk.CurrentLevel = clamped;
                pk.EXP = Experience.GetEXP(clamped, pk.PersonalInfo.EXPGrowth);
                return new(false);
            }

            case BatchOperationKind.SetBall:
                if (pk.Format < 3)
                {
                    return new(true, "Skipped Set Ball: Poké Ball is not stored in Gen 1–2.");
                }
                pk.Ball = (byte)Math.Clamp(rule.IntValue, 1, pk.MaxBallID);
                return new(false);

            case BatchOperationKind.SetMetLevel:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Met Level: not supported in Gen 1.");
                }
                pk.MetLevel = (byte)Math.Clamp(rule.IntValue, 0, 100);
                return new(false);

            case BatchOperationKind.SetMetLocation:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Met Location: not supported in Gen 1.");
                }
                pk.MetLocation = (ushort)Math.Clamp(rule.IntValue, 0, ushort.MaxValue);
                return new(false);

            case BatchOperationKind.SetMetDate:
                if (pk.Format < 4)
                {
                    return new(true, "Skipped Set Met Date: only supported in Gen 4–7.");
                }
                pk.MetDate = rule.DateValue;
                return new(false);

            case BatchOperationKind.SuggestLegalMetLocation:
            {
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Suggest Met Info: not supported in Gen 1.");
                }
                if (!LegalizationService.SupportsSave(save) || !LegalizationService.SupportsEntity(pk))
                {
                    return new(true, "Skipped Suggest Met Info: legality repairs are not supported for this save format.");
                }
                var outcome = _fixService.SuggestMetLocation(pk);
                return outcome.Success ? new(false) : new(true, outcome.Message);
            }

            case BatchOperationKind.SetFriendship:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Friendship: not supported in Gen 1.");
                }
                pk.CurrentFriendship = (byte)Math.Clamp(rule.IntValue, 0, 255);
                return new(false);

            case BatchOperationKind.SetPokerus:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Pokérus: not supported in Gen 1.");
                }
                switch ((BatchPokerusMode)rule.IntValue)
                {
                    case BatchPokerusMode.Infected:
                        pk.PokerusStrain = 1;
                        pk.PokerusDays = 1;
                        break;
                    case BatchPokerusMode.Cured:
                        pk.PokerusStrain = 1;
                        pk.PokerusDays = 0;
                        break;
                    default:
                        pk.PokerusStrain = 0;
                        pk.PokerusDays = 0;
                        break;
                }
                return new(false);

            case BatchOperationKind.SetShiny:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Shiny: Shiny is not supported in Gen 1.");
                }
                CommonEdits.SetIsShiny(pk, rule.BoolValue);
                return new(false);

            case BatchOperationKind.MaximizeIvs:
                if (pk is GBPKM)
                {
                    pk.IV_ATK = PokemonEditorModel.MaxDvGen12;
                    pk.IV_DEF = PokemonEditorModel.MaxDvGen12;
                    pk.IV_SPE = PokemonEditorModel.MaxDvGen12;
                    pk.IV_SPA = PokemonEditorModel.MaxDvGen12;
                }
                else
                {
                    pk.IV_HP = PokemonEditorModel.MaxIvGen3To5;
                    pk.IV_ATK = PokemonEditorModel.MaxIvGen3To5;
                    pk.IV_DEF = PokemonEditorModel.MaxIvGen3To5;
                    pk.IV_SPA = PokemonEditorModel.MaxIvGen3To5;
                    pk.IV_SPD = PokemonEditorModel.MaxIvGen3To5;
                    pk.IV_SPE = PokemonEditorModel.MaxIvGen3To5;
                }
                return new(false);

            case BatchOperationKind.SetStatIv:
            {
                if (pk is GBPKM && rule.StatIndex == 0)
                {
                    return new(true, "Skipped HP DV: derived from Atk/Def/Spe/Spc in Gen 1–2.");
                }

                var clamped = Math.Clamp(rule.IntValue, 0, pk.MaxIV);
                switch (PokemonStatValues.EditableIndex(pk, rule.StatIndex))
                {
                    case 0: pk.IV_HP = clamped; break;
                    case 1: pk.IV_ATK = clamped; break;
                    case 2: pk.IV_DEF = clamped; break;
                    case 3: pk.IV_SPA = clamped; break;
                    case 4: pk.IV_SPD = clamped; break;
                    case 5: pk.IV_SPE = clamped; break;
                    default: return new(true, $"Skipped Set IV: invalid stat index {rule.StatIndex}.");
                }
                return new(false);
            }

            case BatchOperationKind.ClearEvs:
                pk.EV_HP = 0;
                pk.EV_ATK = 0;
                pk.EV_DEF = 0;
                pk.EV_SPA = 0;
                pk.EV_SPD = 0;
                pk.EV_SPE = 0;
                return new(false);

            case BatchOperationKind.SetStatEv:
            {
                int clamped;
                if (pk is GBPKM)
                {
                    clamped = Math.Clamp(rule.IntValue, 0, PokemonEditorModel.MaxStatExpGen12);
                }
                else
                {
                    var otherTotal = 0;
                    for (var s = 0; s < 6; s++)
                    {
                        if (s != rule.StatIndex)
                        {
                            otherTotal += GetEvByDisplayIndex(pk, s);
                        }
                    }

                    var remaining = Math.Max(0, PokemonEditorModel.MaxTotalEvGen3To5 - otherTotal);
                    clamped = Math.Clamp(rule.IntValue, 0, Math.Min(PokemonEditorModel.MaxEvPerStatGen3To5, remaining));
                }

                switch (PokemonStatValues.EditableIndex(pk, rule.StatIndex))
                {
                    case 0: pk.EV_HP = clamped; break;
                    case 1: pk.EV_ATK = clamped; break;
                    case 2: pk.EV_DEF = clamped; break;
                    case 3: pk.EV_SPA = clamped; break;
                    case 4: pk.EV_SPD = clamped; break;
                    case 5: pk.EV_SPE = clamped; break;
                    default: return new(true, $"Skipped Set EV: invalid stat index {rule.StatIndex}.");
                }
                return new(false);
            }

            case BatchOperationKind.ApplyEvPreset:
            {
                var preset = (BatchEvSpreadPreset)rule.IntValue;
                if (preset == BatchEvSpreadPreset.MaxStatExpGen12)
                {
                    if (pk is not GBPKM)
                    {
                        return new(true, "Skipped Max Stat EXP: only applies to Gen 1–2.");
                    }

                    pk.EV_HP = PokemonEditorModel.MaxStatExpGen12;
                    pk.EV_ATK = PokemonEditorModel.MaxStatExpGen12;
                    pk.EV_DEF = PokemonEditorModel.MaxStatExpGen12;
                    pk.EV_SPA = PokemonEditorModel.MaxStatExpGen12;
                    pk.EV_SPD = PokemonEditorModel.MaxStatExpGen12;
                    pk.EV_SPE = PokemonEditorModel.MaxStatExpGen12;
                    return new(false);
                }

                if (pk is GBPKM)
                {
                    return new(true, "Skipped EV Spread: Gen 3–7 EV spreads do not apply to Gen 1–2.");
                }

                pk.EV_HP = 0;
                pk.EV_ATK = 0;
                pk.EV_DEF = 0;
                pk.EV_SPA = 0;
                pk.EV_SPD = 0;
                pk.EV_SPE = 0;

                switch (preset)
                {
                    case BatchEvSpreadPreset.PhysicalSweeper:
                        pk.EV_HP = 4; pk.EV_ATK = 252; pk.EV_SPE = 252;
                        break;
                    case BatchEvSpreadPreset.SpecialSweeper:
                        pk.EV_HP = 4; pk.EV_SPA = 252; pk.EV_SPE = 252;
                        break;
                    case BatchEvSpreadPreset.PhysicalTank:
                        pk.EV_HP = 252; pk.EV_DEF = 252; pk.EV_SPD = 4;
                        break;
                    case BatchEvSpreadPreset.SpecialTank:
                        pk.EV_HP = 252; pk.EV_SPD = 252; pk.EV_DEF = 4;
                        break;
                }
                return new(false);
            }

            case BatchOperationKind.ClearHeldItem:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Clear Held Item: not supported in Gen 1.");
                }
                pk.HeldItem = 0;
                return new(false);

            case BatchOperationKind.SetHeldItem:
                if (pk.Format < 2)
                {
                    return new(true, "Skipped Set Held Item: not supported in Gen 1.");
                }
                if (rule.IntValue < 0 || rule.IntValue > pk.MaxItemID ||
                    (rule.IntValue > 0 && !save.HeldItems.Contains((ushort)rule.IntValue)))
                {
                    return new(true, $"Skipped Set Held Item: Item #{rule.IntValue} is not valid for this save.");
                }
                pk.HeldItem = rule.IntValue;
                return new(false);

            case BatchOperationKind.HealPp:
                pk.HealPP();
                return new(false);

            case BatchOperationKind.MaxPpUps:
                if (pk.Move1 > 0) pk.Move1_PPUps = 3;
                if (pk.Move2 > 0) pk.Move2_PPUps = 3;
                if (pk.Move3 > 0) pk.Move3_PPUps = 3;
                if (pk.Move4 > 0) pk.Move4_PPUps = 3;
                pk.HealPP();
                return new(false);

            case BatchOperationKind.ReLegalize:
            {
                if (!LegalizationService.SupportsSave(save) || !LegalizationService.SupportsEntity(pk))
                {
                    return new(true, "Skipped Re-Legalize: Auto-Legalize is not supported for this save format.");
                }
                var outcome = _legalizationService
                    .LegalizeAsync(pk, save, progress: null, ct: ct, timeoutSeconds: reLegalizeTimeoutSeconds)
                    .GetAwaiter()
                    .GetResult();

                return outcome switch
                {
                    LegalizationSuccess success => ReplaceCandidate(ref pk, success.Pokemon),
                    LegalizationTimeout timeout => new(false, FailedError: timeout.Reason),
                    LegalizationFailure failure => new(false, FailedError: failure.Reason),
                    _ => new(false, FailedError: "Auto-Legalize failed."),
                };
            }

            case BatchOperationKind.RemoveInvalidRibbons:
            {
                if (pk.Format < 3)
                {
                    return new(true, "Skipped Remove Invalid Ribbons: Gen 1–2 saves do not have Ribbons.");
                }
                if (!LegalizationService.SupportsSave(save) || !LegalizationService.SupportsEntity(pk))
                {
                    return new(true, "Skipped Remove Invalid Ribbons: legality repairs are not supported for this save format.");
                }
                var la = LegalityReportService.AnalyzeSlot(save, pk, isParty);
                var outcome = _fixService.RemoveInvalidRibbons(pk, la);
                return outcome.Success ? new(false) : new(true, outcome.Message);
            }

            default:
                return new(true, $"Unsupported operation: {rule.Kind}.");
        }
    }

    private static RuleStepResult ReplaceCandidate(ref PKM pk, PKM replacement)
    {
        pk = replacement.Clone();
        return new(false);
    }

    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026",
        Justification = "PKM, PK1-PA9, BatchInfo, and SlotCache are rooted in PreservePkmTypes.xml.")]
    private static bool TryParseAdvancedScript(
        string script,
        [NotNullWhen(true)] out StringInstructionSet[]? sets,
        out string error)
    {
        sets = null;
        error = string.Empty;

        try
        {
            var parsed = StringInstructionSet.GetBatchSets(script.AsSpan());
            if (parsed.Length == 0 || !parsed.Any(static s => s.Instructions.Count > 0))
            {
                error = "Advanced script has no valid mutation instructions (lines must start with '.' such as '.CurrentLevel=50').";
                return false;
            }

            foreach (var set in parsed)
            {
                EntityBatchEditor.ScreenStrings(set.Filters);
                EntityBatchEditor.ScreenStrings(set.Instructions);
            }

            sets = parsed;
            return true;
        }
        catch (Exception ex)
        {
            Trace.TraceError("Invalid advanced batch script: {0}", ex);
            error = "The advanced batch script has invalid syntax.";
            return false;
        }
    }

    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026",
        Justification = "PKM, PK1-PA9, BatchInfo, and SlotCache are rooted in PreservePkmTypes.xml.")]
    private static (bool Applied, string? FailedError) ApplyAdvancedScriptSets(
        PKM candidate,
        StringInstructionSet[] sets,
        List<string> notes)
    {
        var anyApplied = false;
        foreach (var set in sets)
        {
            if (set.Instructions.Count == 0)
            {
                continue;
            }

            var res = EntityBatchEditor.Instance.TryModify(candidate, set.Filters, set.Instructions);
            switch (res)
            {
                case ModifyResult.Modified:
                    anyApplied = true;
                    break;
                case ModifyResult.Filtered:
                    notes.Add("Advanced script filter did not match this Pokémon.");
                    break;
                case ModifyResult.Skipped:
                    notes.Add("Advanced script skipped (property not applicable or unchanged).");
                    break;
                case ModifyResult.Error:
                    return (false, "Advanced script returned an error for this Pokémon.");
            }
        }

        return (anyApplied, null);
    }

    private static BatchDryRunResult BuildCancelledDryRun(
        int sourceRevision,
        BatchEditRequest request,
        int totalScanned,
        double elapsedMs) =>
        new(
            DryRunId: Guid.NewGuid(),
            SourceSessionRevision: sourceRevision,
            Request: request,
            TotalScanned: totalScanned,
            MatchedCount: 0,
            ModifiedCount: 0,
            UnchangedCount: 0,
            SkippedCount: 0,
            FailedCount: 0,
            TotalFieldChanges: 0,
            WasCancelled: true,
            ElapsedMs: elapsedMs,
            Previews: [],
            ValidationErrors: []);

    private static int GetEvByDisplayIndex(PKM pk, int displayIndex) => displayIndex switch
    {
        0 => pk.EV_HP,
        1 => pk.EV_ATK,
        2 => pk.EV_DEF,
        3 => pk.EV_SPA,
        4 => pk.EV_SPD,
        5 => pk.EV_SPE,
        _ => 0,
    };

    private static string GetStatName(int statIndex, SaveFile? save) =>
        save is { Generation: <= 2 } && statIndex is 3 or 4 ? "Special" : GetDisplayStatName(statIndex);

    public static IReadOnlyList<PickerOption> GetStatOptions(SaveFile save, bool ivs)
    {
        var classic = save.Generation <= 2;
        return StatNames.Select((name, index) => new PickerOption(index,
                classic && index == 3 ? "Special" : name))
            .Where(option => !classic || (option.Id != 4 && (!ivs || option.Id != 0)))
            .ToArray();
    }

    private static string GetDisplayStatName(int statIndex) =>
        (uint)statIndex < (uint)StatNames.Length ? StatNames[statIndex] : $"Stat {statIndex}";

    private static string GetSpeciesName(ushort species)
    {
        var names = GameInfo.Strings.specieslist;
        return species < names.Length && !string.IsNullOrWhiteSpace(names[species])
            ? names[species]
            : $"#{species}";
    }

    private static string FormatLanguage(int langId) => (LanguageID)langId switch
    {
        LanguageID.Japanese => "JPN",
        LanguageID.English => "ENG",
        LanguageID.French => "FRA",
        LanguageID.Italian => "ITA",
        LanguageID.German => "GER",
        LanguageID.Spanish => "SPA",
        LanguageID.Korean => "KOR",
        LanguageID.ChineseS => "CHS",
        LanguageID.ChineseT => "CHT",
        _ => $"Lang {langId}",
    };

    private static string FormatBall(int ballId)
    {
        var balls = GameInfo.Strings.balllist;
        return (uint)ballId < (uint)balls.Length && !string.IsNullOrWhiteSpace(balls[ballId])
            ? balls[ballId]
            : $"Ball #{ballId}";
    }

    private static string FormatItem(int itemId, SaveFile? save)
    {
        if (itemId <= 0)
        {
            return "(None)";
        }

        var items = save is { Generation: >= 2 }
            ? GameInfo.Strings.GetItemStrings(save.Context, save.Version)
            : GameInfo.Strings.itemlist;
        return (uint)itemId < (uint)items.Length && !string.IsNullOrWhiteSpace(items[itemId])
            ? items[itemId]
            : $"Item #{itemId}";
    }

    private static string FormatPokerusMode(BatchPokerusMode mode) => mode switch
    {
        BatchPokerusMode.Infected => "Infected (S1, 1d)",
        BatchPokerusMode.Cured => "Cured (S1)",
        _ => "Clear (None)",
    };

    private static string FormatEvPreset(BatchEvSpreadPreset preset) => preset switch
    {
        BatchEvSpreadPreset.PhysicalSweeper => "252 Atk / 252 Spe / 4 HP",
        BatchEvSpreadPreset.SpecialSweeper => "252 SpA / 252 Spe / 4 HP",
        BatchEvSpreadPreset.PhysicalTank => "252 HP / 252 Def / 4 SpD",
        BatchEvSpreadPreset.SpecialTank => "252 HP / 252 SpD / 4 Def",
        BatchEvSpreadPreset.MaxStatExpGen12 => "Max Stat EXP (65535 All)",
        _ => preset.ToString(),
    };
}
