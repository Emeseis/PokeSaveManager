using PKHeX.Core;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Editing;

/// <summary>Gera pares PID/IV clássicos (Gen 3/4) e valida correlação com encontro e frame RNG.</summary>
public static class ClassicPidIvGenerator
{
    public readonly record struct PidIvPair(uint Pid, uint Ivs);

    /// <summary>Encontra todos os pares possíveis para exatamente os IVs informados sem busca aleatória.</summary>
    public static PidIvPair[] GenerateForIVs(PIDType method, uint ivs)
    {
        if (method is not (PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_4))
        {
            throw new ArgumentOutOfRangeException(nameof(method));
        }

        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        var first = (ivs & 0x7FFF) << 16;
        var second = ((ivs >> 15) & 0x7FFF) << 16;
        var count = method == PIDType.Method_4
            ? LCRNGReversalSkip.GetSeedsIVs(seeds, first, second)
            : LCRNGReversal.GetSeedsIVs(seeds, first, second);

        var pairs = new PidIvPair[count];
        for (var i = 0; i < count; i++)
        {
            // Reversal retorna o estado imediatamente anterior à primeira chamada de IV.
            // Desfaz as 2 chamadas de PID (+ 1 chamada extra do Method 2).
            var origin = method == PIDType.Method_2 ? LCRNG.Prev3(seeds[i]) : LCRNG.Prev2(seeds[i]);
            pairs[i] = Generate(method, origin);
        }

        return pairs;
    }

    public static PidIvPair Generate(PIDType method, uint seed)
    {
        var pid = ClassicEraRNG.GetSequentialPID(ref seed);
        uint ivs;
        switch (method)
        {
            case PIDType.Method_1:
                ivs = ClassicEraRNG.GetSequentialIVs(ref seed);
                break;
            case PIDType.Method_2:
                LCRNG.Next16(ref seed);
                ivs = ClassicEraRNG.GetSequentialIVs(ref seed);
                break;
            case PIDType.Method_4:
                var iv1 = LCRNG.Next15(ref seed);
                LCRNG.Next16(ref seed);
                ivs = iv1 | (LCRNG.Next15(ref seed) << 15);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method));
        }

        return new PidIvPair(pid, ivs);
    }

    /// <summary>
    /// Valida correlação PID/IV e frames de encontro em uma cópia temporária sem alterar o Pokémon original.
    /// </summary>
    public static bool MatchesEncounterRng(PKM pokemon, PidIvPair pair) =>
        MatchesEncounterRng(pokemon, pair, refreshAbilityFromPid: false);

    internal static bool MatchesEncounterRng(PKM pokemon, PidIvPair pair, bool refreshAbilityFromPid)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        var candidate = pokemon.Clone();
        candidate.PID = pair.Pid;
        candidate.SetIVs(pair.Ivs);
        if (refreshAbilityFromPid && candidate.PersonalInfo.AbilityCount > 0)
        {
            candidate.RefreshAbility(Math.Clamp((int)(pair.Pid & 1u), 0, candidate.PersonalInfo.AbilityCount - 1));
        }

        var analysis = PkhexLegalityContext.AnalyzeActive(candidate);
        return analysis.EncounterMatch is not EncounterInvalid
               && analysis.Info is { PIDParsed: true, PIDIVMatches: true, FrameMatches: true }
               && !analysis.Results.Any(r => r is { Valid: false, Identifier: CheckIdentifier.Encounter });
    }
}
