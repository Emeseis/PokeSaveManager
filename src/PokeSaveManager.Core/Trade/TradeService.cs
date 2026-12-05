using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Trade;

public sealed record TradeLegalitySummary(
    LegalityStatus Status,
    IReadOnlyList<string> Issues);

public sealed record TradePlan(
    bool CanExecute,
    string? ErrorMessage,
    SaveSession SessionA,
    PokemonSlotRef SlotA,
    SaveSession SessionB,
    PokemonSlotRef SlotB,
    bool IsSameGeneration,
    PKM? ConvertedAToB,
    PKM? ConvertedBToA,
    ushort StrippedItemFromA,
    ushort StrippedItemFromB,
    TradeEvolutionCandidate? EvolutionA,
    TradeEvolutionCandidate? EvolutionB,
    TradeLegalitySummary? LegalityInB,
    TradeLegalitySummary? LegalityInA,
    IReadOnlyList<string> HeldItemWarnings)
{
    internal TradePlanOrigin? Origin { get; init; }
}

internal sealed record TradePlanOrigin(
    SaveSession A, PokemonSlotRef SlotA, int RevisionA, byte[] BytesA,
    SaveSession B, PokemonSlotRef SlotB, int RevisionB, byte[] BytesB);

public static class TradeService
{
    private static readonly object CommitLock = new();
    public static (bool CanTransfer, string? Reason) CheckEligibility(PKM? pkm, SaveFile srcSave, SaveFile destSave)
    {
        ArgumentNullException.ThrowIfNull(srcSave);
        ArgumentNullException.ThrowIfNull(destSave);

        if (pkm is not { Species: > 0 })
        {
            return (true, null);
        }

        if (pkm.GetType() != destSave.PKMType && !EntityConverter.IsConvertibleToFormat(pkm, destSave.Generation))
        {
            return (false, $"Cannot convert Gen {pkm.Format} Pokémon to Gen {destSave.Generation}.");
        }

        if (!destSave.Personal.IsPresentInGame(pkm.Species, pkm.Form))
        {
            var names = GameInfo.Strings.specieslist;
            var name = pkm.Species < names.Length ? names[pkm.Species] : $"#{pkm.Species}";
            return (false, $"{name} is not available in {destSave.Version}.");
        }

        return (true, null);
    }

    public static bool CanReturnItemToBag(SaveFile save, ushort itemId)
    {
        if (itemId == 0)
        {
            return true;
        }

        var bag = save.Inventory;
        foreach (var pouch in bag.Pouches)
        {
            if (!pouch.CanContain(itemId))
            {
                continue;
            }

            var max = bag.GetMaxCount(pouch.Type, itemId);
            if (max <= 0)
            {
                return false;
            }

            foreach (var item in pouch.Items)
            {
                if ((item.Index == itemId && item.Count < max) || item.Index == 0)
                {
                    return true;
                }
            }

            return false;
        }

        return false;
    }

    public static void ReturnItemToBag(SaveFile save, ushort itemId)
    {
        if (itemId == 0)
        {
            return;
        }

        var bag = save.Inventory;
        foreach (var pouch in bag.Pouches)
        {
            if (!pouch.CanContain(itemId))
            {
                continue;
            }

            pouch.GiveItem(bag, itemId, 1);
            bag.CopyTo(save);
            return;
        }
    }

    public static TradePlan PrepareTrade(
        SaveSession sessionA,
        PokemonSlotRef slotA,
        SaveSession sessionB,
        PokemonSlotRef slotB)
    {
        ArgumentNullException.ThrowIfNull(sessionA);
        ArgumentNullException.ThrowIfNull(sessionB);

        if (ReferenceEquals(sessionA, sessionB) ||
            (sessionA.HasDirectFilePath && sessionB.HasDirectFilePath &&
             string.Equals(sessionA.FilePath, sessionB.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            return FailedPlan(sessionA, slotA, sessionB, slotB, "Save A and Save B must be different save files.");
        }

        var origin = new TradePlanOrigin(
            sessionA, slotA, sessionA.Revision, sessionA.GetSlotSnapshot(slotA),
            sessionB, slotB, sessionB.Revision, sessionB.GetSlotSnapshot(slotB));
        var pkmA = sessionA.GetSlot(slotA);
        var pkmB = sessionB.GetSlot(slotB);
        var hasA = pkmA.Species > 0;
        var hasB = pkmB.Species > 0;

        if (!hasA && !hasB)
        {
            return FailedPlan(sessionA, slotA, sessionB, slotB, "Both selected slots are empty.");
        }

        if (slotA.IsParty && sessionA.GetPartyReplacementError(slotA.SlotIndex, pkmB) is { } errorA)
            return FailedPlan(sessionA, slotA, sessionB, slotB, $"Save A: {errorA}");

        if (slotB.IsParty && sessionB.GetPartyReplacementError(slotB.SlotIndex, pkmA) is { } errorB)
            return FailedPlan(sessionA, slotA, sessionB, slotB, $"Save B: {errorB}");

        if (hasA)
        {
            var (okA, reasonA) = CheckEligibility(pkmA, sessionA.SaveFile, sessionB.SaveFile);
            if (!okA)
            {
                return FailedPlan(sessionA, slotA, sessionB, slotB, reasonA ?? "Save A Pokémon cannot be transferred.");
            }
        }

        if (hasB)
        {
            var (okB, reasonB) = CheckEligibility(pkmB, sessionB.SaveFile, sessionA.SaveFile);
            if (!okB)
            {
                return FailedPlan(sessionA, slotA, sessionB, slotB, reasonB ?? "Save B Pokémon cannot be transferred.");
            }
        }

        var sameGen = sessionA.SaveFile.Generation == sessionB.SaveFile.Generation;
        var heldItemWarnings = new List<string>(2);
        ushort strippedA = 0;
        ushort strippedB = 0;

        PKM? convertedA = null;
        PKM? convertedB = null;
        TradeEvolutionCandidate? evoA = null;
        TradeEvolutionCandidate? evoB = null;

        if (hasA)
        {
            var cloneA = pkmA.Clone();
            if (!sameGen && cloneA.HeldItem > 0)
            {
                strippedA = (ushort)cloneA.HeldItem;
                cloneA.HeldItem = 0;
                if (!CanReturnItemToBag(sessionA.SaveFile, strippedA))
                {
                    heldItemWarnings.Add($"Save A bag is full: {DescribeItem(cloneA.Context, sessionA.SaveFile.Version, strippedA)} will be lost.");
                }
            }

            if (!TryConvert(cloneA, sessionB.SaveFile, out convertedA, out var errA))
            {
                return FailedPlan(sessionA, slotA, sessionB, slotB, errA ?? "Conversion A → B failed.");
            }

            if (sameGen && convertedA is not null)
            {
                evoA = TradeEvolutionService.Evaluate(convertedA, hasB ? pkmB : null, sessionA.SaveFile);
            }
        }

        if (hasB)
        {
            var cloneB = pkmB.Clone();
            if (!sameGen && cloneB.HeldItem > 0)
            {
                strippedB = (ushort)cloneB.HeldItem;
                cloneB.HeldItem = 0;
                if (!CanReturnItemToBag(sessionB.SaveFile, strippedB))
                {
                    heldItemWarnings.Add($"Save B bag is full: {DescribeItem(cloneB.Context, sessionB.SaveFile.Version, strippedB)} will be lost.");
                }
            }

            if (!TryConvert(cloneB, sessionA.SaveFile, out convertedB, out var errB))
            {
                return FailedPlan(sessionA, slotA, sessionB, slotB, errB ?? "Conversion B → A failed.");
            }

            if (sameGen && convertedB is not null)
            {
                evoB = TradeEvolutionService.Evaluate(convertedB, hasA ? pkmA : null, sessionB.SaveFile);
            }
        }

        // Adapt clones for legality preview without mutating either SaveSession yet.
        TradeLegalitySummary? legalityInB = null;
        TradeLegalitySummary? legalityInA = null;

        if (convertedA is not null)
        {
            var previewA = convertedA.Clone();
            if (evoA is not null)
            {
                TradeEvolutionService.Apply(previewA, evoA);
            }

            sessionB.SaveFile.AdaptToSaveFile(previewA, slotB.IsParty);
            legalityInB = EvaluateLegalityIsolated(previewA, sessionB.SaveFile, sessionA.SaveFile);
        }

        if (convertedB is not null)
        {
            var previewB = convertedB.Clone();
            if (evoB is not null)
            {
                TradeEvolutionService.Apply(previewB, evoB);
            }

            sessionA.SaveFile.AdaptToSaveFile(previewB, slotA.IsParty);
            legalityInA = EvaluateLegalityIsolated(previewB, sessionA.SaveFile, sessionA.SaveFile);
        }

        return new TradePlan(
            CanExecute: true,
            ErrorMessage: null,
            SessionA: sessionA,
            SlotA: slotA,
            SessionB: sessionB,
            SlotB: slotB,
            IsSameGeneration: sameGen,
            ConvertedAToB: convertedA,
            ConvertedBToA: convertedB,
            StrippedItemFromA: strippedA,
            StrippedItemFromB: strippedB,
            EvolutionA: evoA,
            EvolutionB: evoB,
            LegalityInB: legalityInB,
            LegalityInA: legalityInA,
            HeldItemWarnings: heldItemWarnings) { Origin = origin };
    }

    public static void CommitTrade(TradePlan plan, bool evolveA = true, bool evolveB = true)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanExecute)
        {
            throw new InvalidOperationException(plan.ErrorMessage ?? "Trade plan cannot be executed.");
        }

        lock (CommitLock)
        {
            VerifyTradeOrigin(plan);
            var workingA = plan.SessionA.CreateWorkingCopy();
            var workingB = plan.SessionB.CreateWorkingCopy();
            ApplyPreparedTrade(plan with { SessionA = workingA, SessionB = workingB }, evolveA, evolveB);
            VerifyTradeOrigin(plan);
            plan.SessionA.PublishWorkingCopy(workingA);
            plan.SessionB.PublishWorkingCopy(workingB);
        }
    }

    private static void VerifyTradeOrigin(TradePlan plan)
    {
        if (plan.Origin is not { } origin ||
            !ReferenceEquals(origin.A, plan.SessionA) || !ReferenceEquals(origin.B, plan.SessionB) ||
            origin.SlotA != plan.SlotA || origin.SlotB != plan.SlotB ||
            origin.A.Revision != origin.RevisionA || origin.B.Revision != origin.RevisionB ||
            !origin.A.GetSlotSnapshot(origin.SlotA).AsSpan().SequenceEqual(origin.BytesA) ||
            !origin.B.GetSlotSnapshot(origin.SlotB).AsSpan().SequenceEqual(origin.BytesB))
        {
            throw new InvalidOperationException("The saves changed. Preview the trade again.");
        }
    }

    private static void ApplyPreparedTrade(TradePlan plan, bool evolveA, bool evolveB)
    {
        if (plan.ConvertedAToB is not null)
        {
            var toB = plan.ConvertedAToB.Clone();
            if (evolveA && plan.EvolutionA is not null)
            {
                TradeEvolutionService.Apply(toB, plan.EvolutionA);
            }

            plan.SessionB.SaveFile.AdaptToSaveFile(toB, plan.SlotB.IsParty);
            toB.RefreshChecksum();
            plan.SessionB.SetSlot(plan.SlotB, toB, EntityImportSettings.None);
        }
        else
        {
            plan.SessionB.ClearSlot(plan.SlotB);
        }

        if (plan.ConvertedBToA is not null)
        {
            var toA = plan.ConvertedBToA.Clone();
            if (evolveB && plan.EvolutionB is not null)
            {
                TradeEvolutionService.Apply(toA, plan.EvolutionB);
            }

            plan.SessionA.SaveFile.AdaptToSaveFile(toA, plan.SlotA.IsParty);
            toA.RefreshChecksum();
            plan.SessionA.SetSlot(plan.SlotA, toA, EntityImportSettings.None);
        }
        else
        {
            plan.SessionA.ClearSlot(plan.SlotA);
        }

        if (plan.StrippedItemFromA > 0 && CanReturnItemToBag(plan.SessionA.SaveFile, plan.StrippedItemFromA))
        {
            ReturnItemToBag(plan.SessionA.SaveFile, plan.StrippedItemFromA);
        }

        if (plan.StrippedItemFromB > 0 && CanReturnItemToBag(plan.SessionB.SaveFile, plan.StrippedItemFromB))
        {
            ReturnItemToBag(plan.SessionB.SaveFile, plan.StrippedItemFromB);
        }
    }

    private static bool TryConvert(PKM source, SaveFile destSave, out PKM? converted, out string? error)
    {
        error = null;
        if (source.GetType() == destSave.PKMType)
        {
            converted = source;
            return true;
        }

        converted = EntityConverter.ConvertToType(source, destSave.PKMType, out var result);
        if (converted is not null && result.IsSuccess)
        {
            return true;
        }

        error = result.GetDisplayString(source, destSave.PKMType);
        converted = null;
        return false;
    }

    private static TradeLegalitySummary EvaluateLegalityIsolated(PKM pkm, SaveFile targetSave, SaveFile restoreSave)
    {
        var needsSwitch = !ReferenceEquals(targetSave, restoreSave);
        if (needsSwitch)
        {
            ParseSettings.InitFromSaveFileData(targetSave);
        }

        try
        {
            var la = new LegalityAnalysis(pkm);
            var status = LegalityUiHelper.GetStatus(la);
            var issues = new List<string>(3);
            var ctx = LegalityLocalizationContext.Create(la);
            foreach (var r in la.Results)
            {
                if (r.Judgement is Severity.Invalid or Severity.Fishy)
                {
                    var msg = LegalityUiHelper.GetDisplayMessage(ctx, in r);
                    if (!string.IsNullOrWhiteSpace(msg))
                    {
                        issues.Add(msg);
                        if (issues.Count >= 3) break;
                    }
                }
            }

            return new TradeLegalitySummary(status, issues);
        }
        finally
        {
            if (needsSwitch)
            {
                ParseSettings.InitFromSaveFileData(restoreSave);
            }
        }
    }

    private static int CountOtherBattleReadyParty(SaveSession session, int excludedSlot)
    {
        var count = 0;
        for (var i = 0; i < session.PartyCount; i++)
        {
            if (i == excludedSlot) continue;
            var mon = session.GetPartySlot(i);
            if (mon.Species > 0 && !mon.IsEgg)
            {
                count++;
            }
        }

        return count;
    }

    private static string DescribeItem(EntityContext ctx, GameVersion version, ushort itemId)
    {
        var items = GameInfo.Strings.GetItemStrings(ctx, version);
        return itemId < items.Length ? items[itemId] : $"Item #{itemId}";
    }

    private static TradePlan FailedPlan(
        SaveSession sessionA,
        PokemonSlotRef slotA,
        SaveSession sessionB,
        PokemonSlotRef slotB,
        string error) => new(
        CanExecute: false,
        ErrorMessage: error,
        SessionA: sessionA,
        SlotA: slotA,
        SessionB: sessionB,
        SlotB: slotB,
        IsSameGeneration: sessionA.SaveFile.Generation == sessionB.SaveFile.Generation,
        ConvertedAToB: null,
        ConvertedBToA: null,
        StrippedItemFromA: 0,
        StrippedItemFromB: 0,
        EvolutionA: null,
        EvolutionB: null,
        LegalityInB: null,
        LegalityInA: null,
        HeldItemWarnings: []);
}
