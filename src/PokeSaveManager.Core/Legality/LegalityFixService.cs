using PKHeX.Core;

namespace PokeSaveManager.Core.Legality;

public sealed record FixOutcome(
    bool Changed,
    bool Success,
    string Message);

public sealed class LegalityFixService
{
    public FixOutcome SuggestMoves(PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        pokemon.SetMoveset();
        pokemon.HealPP();
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Moves atualizados com um moveset legal.");
    }

    public FixOutcome SuggestBall(PKM pokemon, LegalityAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ArgumentNullException.ThrowIfNull(analysis);

        if (pokemon.Format < 3)
        {
            return new FixOutcome(false, false, "Saves de Gen 1–2 não armazenam Poké Ball.");
        }

        BallApplicator.ApplyBallLegalByColor(pokemon, analysis, PersonalColorUtil.GetColor(pokemon));
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Poké Ball ajustada para uma opção legal.");
    }

    public FixOutcome SuggestMetLocation(PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        if (pokemon.Format < 2)
        {
            return new FixOutcome(false, false, "Gen 1 não armazena Met Location.");
        }

        var encounter = EncounterSuggestion.GetSuggestedMetInfo(pokemon);
        if (encounter is null)
        {
            return new FixOutcome(false, false, "Nenhuma sugestão de Met Location disponível para este Pokémon.");
        }

        pokemon.MetLocation = encounter.Location;

        if (encounter.Encounter is { } enc && enc.Species != pokemon.Species)
        {
            var minRequired = (byte)(encounter.LevelMin + 1);
            if (pokemon.CurrentLevel < minRequired)
            {
                pokemon.CurrentLevel = minRequired;
                pokemon.EXP = Experience.GetEXP(minRequired, pokemon.PersonalInfo.EXPGrowth);
            }
        }

        var metLevel = encounter.GetSuggestedMetLevel(pokemon);
        pokemon.MetLevel = metLevel;

        if (pokemon.CurrentLevel < metLevel)
        {
            pokemon.CurrentLevel = metLevel;
            pokemon.EXP = Experience.GetEXP(metLevel, pokemon.PersonalInfo.EXPGrowth);
        }

        pokemon.ResetPartyStats();
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Met Location e Met Level atualizados.");
    }

    public FixOutcome RemoveInvalidRibbons(PKM pokemon, LegalityAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ArgumentNullException.ThrowIfNull(analysis);

        if (pokemon.Format < 3)
        {
            return new FixOutcome(false, false, "Saves de Gen 1–2 não possuem Ribbons.");
        }

        var args = new RibbonVerifierArguments(pokemon, analysis.EncounterMatch, analysis.Info.EvoChainsAllGens);
        RibbonApplicator.FixInvalidRibbons(in args);
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Ribbons inválidas removidas.");
    }
}
