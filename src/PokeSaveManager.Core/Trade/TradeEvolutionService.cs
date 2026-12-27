using PKHeX.Core;

namespace PokeSaveManager.Core.Trade;

public sealed record TradeEvolutionCandidate(
    ushort FromSpecies,
    ushort ToSpecies,
    byte ToForm,
    string FromName,
    string ToName,
    bool ConsumesHeldItem,
    int RequiredItemId,
    string? RequiredItemName,
    EvolutionType Method);

public static class TradeEvolutionService
{
    public static bool IsHoldingEverstone(PKM pkm, SaveFile saveContext)
    {
        ArgumentNullException.ThrowIfNull(pkm);
        ArgumentNullException.ThrowIfNull(saveContext);
        if (pkm.HeldItem <= 0)
        {
            return false;
        }

        var items = GameInfo.Strings.GetItemStrings(pkm.Context, saveContext.Version);
        if ((uint)pkm.HeldItem >= (uint)items.Length)
        {
            return false;
        }

        return string.Equals(items[pkm.HeldItem], "Everstone", StringComparison.OrdinalIgnoreCase);
    }

    public static TradeEvolutionCandidate? Evaluate(PKM pkm, PKM? partnerPkm, SaveFile saveContext)
    {
        ArgumentNullException.ThrowIfNull(pkm);
        ArgumentNullException.ThrowIfNull(saveContext);

        if (pkm.Species == 0 || pkm.IsEgg || IsHoldingEverstone(pkm, saveContext))
        {
            return null;
        }

        var tree = EvolutionTree.GetEvolutionTree(pkm.Context);
        var methods = tree.Forward.GetForward(pkm.Species, pkm.Form);
        var speciesNames = GameInfo.Strings.specieslist;
        var itemNames = GameInfo.Strings.GetItemStrings(pkm.Context, saveContext.Version);

        foreach (var method in methods.Span)
        {
            if (method.Species == 0)
            {
                continue;
            }

            var matched = false;
            var consumesItem = false;
            var reqItemId = 0;
            string? reqItemName = null;

            switch (method.Method)
            {
                case EvolutionType.Trade:
                    matched = true;
                    break;

                case EvolutionType.TradeHeldItem:
                    if (pkm.HeldItem > 0 && pkm.HeldItem == method.Argument)
                    {
                        matched = true;
                        consumesItem = true;
                        reqItemId = pkm.HeldItem;
                        reqItemName = (uint)reqItemId < (uint)itemNames.Length
                            ? itemNames[reqItemId]
                            : $"Item #{reqItemId}";
                    }
                    break;

                case EvolutionType.TradeShelmetKarrablast:
                    if (partnerPkm is { Species: > 0, IsEgg: false } &&
                        ((pkm.Species == (ushort)Species.Karrablast && partnerPkm.Species == (ushort)Species.Shelmet) ||
                         (pkm.Species == (ushort)Species.Shelmet && partnerPkm.Species == (ushort)Species.Karrablast)))
                    {
                        matched = true;
                    }
                    break;
            }

            if (!matched)
            {
                continue;
            }

            var fromName = pkm.Species < speciesNames.Length ? speciesNames[pkm.Species] : $"#{pkm.Species}";
            var toName = method.Species < speciesNames.Length ? speciesNames[method.Species] : $"#{method.Species}";
            return new TradeEvolutionCandidate(
                FromSpecies: pkm.Species,
                ToSpecies: method.Species,
                ToForm: method.Form,
                FromName: fromName,
                ToName: toName,
                ConsumesHeldItem: consumesItem,
                RequiredItemId: reqItemId,
                RequiredItemName: reqItemName,
                Method: method.Method);
        }

        return null;
    }

    public static void Apply(PKM pkm, TradeEvolutionCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(pkm);
        ArgumentNullException.ThrowIfNull(candidate);

        // Capture IsNicknamed BEFORE changing Species (Gen 1-3 compute IsNicknamed by comparing Nickname to current Species).
        var wasNicknamed = pkm.IsNicknamed;

        pkm.Species = candidate.ToSpecies;
        if (candidate.ToForm == byte.MaxValue)
        {
            if (pkm.Form >= pkm.PersonalInfo.FormCount)
            {
                pkm.Form = 0;
            }
        }
        else
        {
            pkm.Form = candidate.ToForm < pkm.PersonalInfo.FormCount ? candidate.ToForm : (byte)0;
        }

        if (candidate.ConsumesHeldItem)
        {
            pkm.HeldItem = 0;
        }

        if (pkm.Format >= 3)
        {
            var abilityIndex = pkm.AbilityNumber switch
            {
                2 => 1,
                4 => 2,
                _ => 0,
            };
            pkm.RefreshAbility(abilityIndex);
        }

        if (!wasNicknamed)
        {
            var defaultName = SpeciesName.GetSpeciesNameGeneration(pkm.Species, pkm.Language, pkm.Format);
            if (!string.IsNullOrWhiteSpace(defaultName))
            {
                pkm.Nickname = defaultName;
            }
        }

        pkm.ResetPartyStats();
        pkm.RefreshChecksum();
    }
}
