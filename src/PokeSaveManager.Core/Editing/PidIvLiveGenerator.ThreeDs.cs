using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Editing;

public static partial class PidIvLiveGenerator
{
    private static PidIvRollResult RollThreeDs(PKM source, PidIvRollOptions options, Stopwatch sw,
        IProgress<PidIvSearchProgress>? progress, CancellationToken token)
    {
        int checks = 0;
        PidIvRollResult Fail(string message) =>
            new(false, null, checks, checks, sw.Elapsed.TotalMilliseconds, message);

        if (source.Generation != source.Format || source.VC)
            return Fail("Transferred Pokémon need their original PID and IV rules.");
        if (!options.KeepIVs && (options.MinSingleIv is < 0 or > 31 || options.MinTotalIv is < 0 or > 186))
            return Fail("Choose IVs from 0 to 31 and a total up to 186.");

        var original = PkhexLegalityContext.AnalyzeActive(source.Clone());
        var encounter = original.EncounterMatch;
        if (encounter is EncounterInvalid or MysteryGift)
            return Fail("Unknown encounters and event gifts cannot be rolled.");
        if (encounter.Shiny == Shiny.Never && options.ShinyMode == ShinyFilterMode.Force)
            return Fail("This encounter is shiny-locked.");
        if (encounter.Shiny == Shiny.Always && options.ShinyMode == ShinyFilterMode.Avoid)
            return Fail("This encounter must be shiny.");

        var flawless = encounter is IFlawlessIVCount fixedCount ? fixedCount.FlawlessIVCount : 0;
        const int limit = 128;
        for (var attempt = 1; attempt <= limit; attempt++)
        {
            token.ThrowIfCancellationRequested();
            var candidate = source.Clone();
            var pid = NextRandomUInt32();
            if (options.ShinyMode == ShinyFilterMode.Force || encounter.Shiny == Shiny.Always)
            {
                // Gen 6+ uses a trainer/PID XOR below 16. EC stays independent.
                var low = (ushort)pid;
                var high = source.TID16 ^ source.SID16 ^ low ^ Random.Shared.Next(16);
                pid = ((uint)high << 16) | low;
            }
            candidate.PID = pid;
            if (pid == source.PID || (options.ShinyMode == ShinyFilterMode.Avoid && candidate.IsShiny))
                continue;
            if (!options.KeepIVs) RollThreeDsIvs(candidate, options, flawless);
            if (!options.KeepNature) candidate.Nature = (Nature)Random.Shared.Next(25);
            if (!options.KeepGender && candidate.PersonalInfo.IsDualGender)
                candidate.Gender = (byte)Random.Shared.Next(2);
            if (!options.KeepAbility)
                candidate.RefreshAbility(Random.Shared.Next(candidate.PersonalInfo.AbilityCount));

            candidate.ResetPartyStats();
            candidate.RefreshChecksum();
            var analysis = PkhexLegalityContext.AnalyzeActive(candidate);
            checks++;
            if (checks % 8 == 0) progress?.Report(new(attempt, checks));
            if (!analysis.Valid || !Equals(analysis.EncounterMatch, encounter)) continue;
            var snapshot = CaptureSnapshot(candidate, $"Gen {source.Format} • PID + IVs", analysis);
            return new(true, snapshot, attempt, checks, sw.Elapsed.TotalMilliseconds,
                $"PID generated • {checks} legality check(s)");
        }
        return Fail("No valid roll. Check Legal or relax the filters.");
    }

    private static void RollThreeDsIvs(PKM candidate, PidIvRollOptions options, int flawless)
    {
        // Reserve enough capacity for the remaining stats, even for totals near 186.
        Span<int> values = stackalloc int[6];
        var remaining = options.MinTotalIv;
        for (var i = 0; i < values.Length; i++)
        {
            var floor = Math.Max(options.MinSingleIv, remaining - 31 * (5 - i));
            values[i] = i < flawless ? 31 : Random.Shared.Next(floor, 32);
            remaining -= values[i];
        }
        Random.Shared.Shuffle(values);
        candidate.SetIVs(values);
    }
}
