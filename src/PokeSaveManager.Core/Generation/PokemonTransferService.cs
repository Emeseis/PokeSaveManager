using PKHeX.Core;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Generation;

internal static class PokemonTransferService
{
    internal static bool IsSupportedPokemon(PKM? pkm) => pkm is
        (PK1 or PK2 or PK3 or PK4 or PK5 or PK6 or PK7) and { Species: > 0 };

    internal static bool IsSupportedSave(SaveFile save) => save is
        SAV1 or SAV2 or SAV3 or SAV4 or SAV5 || ThreeDsSave.Supports(save);

    internal static bool TryConvert(PKM source, SaveFile destination, out PKM? converted, out string? error)
    {
        converted = null;
        if (!IsSupportedPokemon(source) || !IsSupportedSave(destination))
        {
            error = "Unsupported Pokémon or save format.";
            return false;
        }
        if (source.Format <= 2 && destination.Generation > 2)
        {
            error = $"Cannot transfer Gen {source.Format} Pokémon to Gen {destination.Generation} (Virtual Console transfers are not supported).";
            return false;
        }
        if (source.Format >= 3 && destination.Generation < source.Format)
        {
            error = $"Cannot transfer Gen {source.Format} Pokémon back to Gen {destination.Generation}.";
            return false;
        }
        if (!EntityConverter.IsConvertibleToFormat(source, destination.Generation))
        {
            error = $"Cannot transfer Gen {source.Format} Pokémon to Gen {destination.Generation}.";
            return false;
        }
        if (source.IsEgg && source.Format != destination.Generation)
        {
            error = "Eggs cannot be transferred between generations.";
            return false;
        }
        if (destination.Generation == 1 &&
            (source.Move1 > destination.MaxMoveID || source.Move2 > destination.MaxMoveID ||
             source.Move3 > destination.MaxMoveID || source.Move4 > destination.MaxMoveID))
        {
            error = "The Time Capsule does not accept Pokémon with moves introduced in Gen 2.";
            return false;
        }

        var candidate = source.Clone();
        if (candidate.GetType() != destination.PKMType)
        {
            var result = EntityConverter.ConvertToType(candidate, destination.PKMType, out var status);
            if (result is null || !status.IsSuccess)
            {
                error = status.GetDisplayString(candidate, destination.PKMType);
                return false;
            }
            candidate = result;
        }

        error = GetDestinationError(candidate, destination);
        if (error is not null)
            return false;
        converted = candidate;
        return true;
    }

    internal static string? GetDestinationError(PKM candidate, SaveFile destination)
    {
        if (!IsSupportedPokemon(candidate) || !IsSupportedSave(destination) ||
            candidate.GetType() != destination.PKMType ||
            !destination.Personal.IsPresentInGame(candidate.Species, candidate.Form))
            return $"This Pokémon's species, form or format is unavailable in {destination.Version}.";

        if (candidate.Move1 > destination.MaxMoveID || candidate.Move2 > destination.MaxMoveID ||
            candidate.Move3 > destination.MaxMoveID || candidate.Move4 > destination.MaxMoveID)
            return $"This Pokémon knows a move unavailable in {destination.Version}.";

        if (candidate.Format >= 6 &&
            (candidate.RelearnMove1 > destination.MaxMoveID || candidate.RelearnMove2 > destination.MaxMoveID ||
             candidate.RelearnMove3 > destination.MaxMoveID || candidate.RelearnMove4 > destination.MaxMoveID))
            return $"This Pokémon has a relearn move unavailable in {destination.Version}.";

        if (candidate.Format >= 3 && candidate.Ability > destination.MaxAbilityID)
            return $"This Pokémon's ability is unavailable in {destination.Version}.";

        if (candidate.HeldItem > 0 &&
            (candidate.HeldItem > destination.MaxItemID ||
             (destination.HeldItems.Length > 0 && !destination.HeldItems.Contains((ushort)candidate.HeldItem))))
            return $"This Pokémon's held item is unavailable in {destination.Version}.";

        if (destination.Generation <= 2 &&
            !EntityConverter.IsCompatibleGB(destination.BlankPKM, destination.BlankPKM.Japanese, candidate.Japanese))
            return "Japanese and international Gen 1–2 saves use incompatible Pokémon formats.";
        return null;
    }
}
