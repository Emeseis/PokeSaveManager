using PKHeX.Core;

namespace PokeSaveManager.Core.Editing;

internal static class PokemonStatValues
{
    internal static int EditableIndex(PKM pokemon, int displayIndex) =>
        pokemon is GBPKM && displayIndex == 4 ? 3 : displayIndex;

    internal static int IvTotal(PKM pokemon)
    {
        var total = pokemon.IV_ATK + pokemon.IV_DEF + pokemon.IV_SPA + pokemon.IV_SPE;
        return pokemon is GBPKM ? total : total + pokemon.IV_HP + pokemon.IV_SPD;
    }

    internal static int PerfectIvCount(PKM pokemon)
    {
        int max = pokemon.MaxIV;
        var count = (pokemon.IV_ATK == max ? 1 : 0) + (pokemon.IV_DEF == max ? 1 : 0) +
                    (pokemon.IV_SPA == max ? 1 : 0) + (pokemon.IV_SPE == max ? 1 : 0);
        if (pokemon is not GBPKM)
        {
            if (pokemon.IV_HP == max) count++;
            if (pokemon.IV_SPD == max) count++;
        }
        return count;
    }

    internal static int EffortTotal(PKM pokemon)
    {
        var total = pokemon.EV_HP + pokemon.EV_ATK + pokemon.EV_DEF + pokemon.EV_SPA + pokemon.EV_SPE;
        return pokemon is GBPKM ? total : total + pokemon.EV_SPD;
    }
}
