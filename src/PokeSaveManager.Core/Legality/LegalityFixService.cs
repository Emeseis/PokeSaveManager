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
        return new FixOutcome(true, true, "Moves updated to a legal moveset.");
    }

    public FixOutcome SuggestBall(PKM pokemon, LegalityAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ArgumentNullException.ThrowIfNull(analysis);

        if (pokemon.Format < 3)
        {
            return new FixOutcome(false, false, "Gen 1–2 saves do not store Poké Ball.");
        }

        BallApplicator.ApplyBallLegalByColor(pokemon, analysis, PersonalColorUtil.GetColor(pokemon));
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Poké Ball updated to a legal option.");
    }

    public FixOutcome SuggestMetLocation(PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        if (pokemon.Format < 2)
        {
            return new FixOutcome(false, false, "Gen 1 does not store Met Location.");
        }

        var encounter = EncounterSuggestion.GetSuggestedMetInfo(pokemon);
        if (encounter is null)
        {
            return new FixOutcome(false, false, "No Met Location suggestion available for this Pokémon.");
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
        return new FixOutcome(true, true, "Met Location and Met Level updated.");
    }

    public FixOutcome RemoveInvalidRibbons(PKM pokemon, LegalityAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ArgumentNullException.ThrowIfNull(analysis);

        if (pokemon.Format < 3)
        {
            return new FixOutcome(false, false, "Gen 1–2 saves do not have Ribbons.");
        }

        var args = new RibbonVerifierArguments(pokemon, analysis.EncounterMatch, analysis.Info.EvoChainsAllGens);
        RibbonApplicator.FixInvalidRibbons(in args);
        pokemon.RefreshChecksum();
        return new FixOutcome(true, true, "Invalid ribbons removed.");
    }
}
