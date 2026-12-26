using PKHeX.Core;

namespace PokeSaveManager.Core.Generation;

internal static class PokemonTransferService
{
    internal static bool TryConvert(PKM source, SaveFile destination, out PKM? converted, out string? error)
    {
        converted = null;
        if (source.Format > 5 || destination.Generation > 5)
        {
            error = "3DS transfers are not supported.";
            return false;
        }
        if (!EntityConverter.IsConvertibleToFormat(source, destination.Generation) ||
            source.Format <= 2 && destination.Generation > 2)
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
        if (candidate.GetType() != destination.PKMType ||
            !destination.Personal.IsPresentInGame(candidate.Species, candidate.Form))
            return $"This Pokémon's species, form or format is unavailable in {destination.Version}.";

        if (destination.Generation <= 2 &&
            !EntityConverter.IsCompatibleGB(destination.BlankPKM, destination.BlankPKM.Japanese, candidate.Japanese))
            return "Japanese and international Gen 1–2 saves use incompatible Pokémon formats.";
        return null;
    }
}
