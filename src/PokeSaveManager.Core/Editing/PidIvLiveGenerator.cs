using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Editing;

public enum ShinyFilterMode
{
    Avoid = 0,
    Any = 1,
    Force = 2,
}

public enum Gen12DvPreset
{
    Normal = 0,
    ShinyGen2 = 1,
    MaxDvs = 2,
}

public sealed record PidIvRollOptions
{
    public PIDType Method { get; init; } = PIDType.Method_1;
    public bool KeepNature { get; init; } = true;
    public bool KeepGender { get; init; } = true;
    public bool KeepAbility { get; init; } = true;
    public bool KeepIVs { get; init; }
    public ShinyFilterMode ShinyMode { get; init; } = ShinyFilterMode.Avoid;
    public int MinSingleIv { get; init; }
    public int MinTotalIv { get; init; }
    public Gen12DvPreset Gen12Preset { get; init; } = Gen12DvPreset.Normal;
}

public sealed record PidIvMethodSuggestion(
    PIDType Method,
    string Label,
    bool HasCorrelatedRng);

public sealed record PidIvSnapshot
{
    public uint Pid { get; init; }
    public uint RawPackedIvs { get; init; }
    public int Format { get; init; }
    public ushort Species { get; init; }
    public byte Level { get; init; }
    public Nature Nature { get; init; }
    public string NatureName { get; init; } = string.Empty;
    public byte Gender { get; init; }
    public string GenderSymbol { get; init; } = string.Empty;
    public int AbilityNumber { get; init; }
    public int AbilityId { get; init; }
    public string AbilityName { get; init; } = string.Empty;
    public bool IsShiny { get; init; }
    public int[] IvsOrDvs { get; init; } = new int[6];
    public int IvOrDvTotal { get; init; }
    public int MaxIvOrDv { get; init; }
    public int[] CalculatedStats { get; init; } = new int[6];
    public string HiddenPowerDisplay { get; init; } = string.Empty;
    public LegalityStatus LegalityStatus { get; init; }
    public string LegalitySummary { get; init; } = string.Empty;
    public string MethodLabel { get; init; } = string.Empty;
}

public sealed record PidIvRollResult(
    bool Succeeded,
    PidIvSnapshot? Snapshot,
    int Attempts,
    int EncounterChecks,
    double ElapsedMs,
    string Message);

public sealed record PidIvSearchProgress(
    int Attempts,
    int EncounterChecks);

/// <summary>Motor de geração ao vivo de PID + IVs/DVs para Gen 1–7 com validação nativa.</summary>
public static partial class PidIvLiveGenerator
{
    public const int DefaultMaxAttempts = 1_000_000;
    public const int DefaultMaxEncounterChecks = 1_000;
    private const int ProgressInterval = 8_192;

    // DVs de Ataque que geram Shiny na Gen 2 quando DEF = SPE = SPC = 10.
    private static readonly int[] Gen2ShinyAtkDvs = [2, 3, 6, 7, 10, 11, 14, 15];

    public static PidIvMethodSuggestion SuggestMethod(PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        if (pokemon.Format <= 2)
        {
            return new PidIvMethodSuggestion(PIDType.None, "Gen 1/2 (DVs 0–15)", HasCorrelatedRng: false);
        }

        if (pokemon.Format is 6 or 7)
            return new(PIDType.None, $"Gen {pokemon.Format} • EC preserved", false);

        if (pokemon.Format >= 5)
        {
            return new PidIvMethodSuggestion(PIDType.None, "Gen 5 (PID independent of IVs)", HasCorrelatedRng: false);
        }

        var la = PkhexLegalityContext.AnalyzeActive(pokemon);
        var detected = la.Info.PIDIV.Type;
        if (detected is PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_4)
        {
            var label = detected switch
            {
                PIDType.Method_1 => "Suggested: Method 1",
                PIDType.Method_2 => "Suggested: Method 2",
                PIDType.Method_4 => "Suggested: Method 4",
                _ => "Suggested: Method 1",
            };
            return new PidIvMethodSuggestion(detected, label, HasCorrelatedRng: true);
        }

        if (la.EncounterMatch is EncounterEgg3 or EncounterEgg4 || pokemon.IsEgg || pokemon.WasEgg)
        {
            return new PidIvMethodSuggestion(
                PIDType.Method_1,
                "Egg (PID/IV independent; Method 1 optional)",
                HasCorrelatedRng: false);
        }

        if (pokemon.Format == 3 && la.EncounterMatch is EncounterSlot3)
        {
            var preferred = pokemon.Version is GameVersion.E ? PIDType.Method_2 : PIDType.Method_1;
            return new PidIvMethodSuggestion(
                preferred,
                $"Suggested: {FormatMethodName(preferred)} (Gen 3 Wild)",
                HasCorrelatedRng: true);
        }

        return new PidIvMethodSuggestion(PIDType.Method_1, "Suggested: Method 1", HasCorrelatedRng: true);
    }

    public static PidIvSnapshot CaptureSnapshot(
        PKM pokemon,
        string? methodLabel = null,
        LegalityAnalysis? existingAnalysis = null)
    {
        ArgumentNullException.ThrowIfNull(pokemon);

        var pkm = pokemon.Clone();
        pkm.ResetPartyStats();

        var pi = pkm.PersonalInfo;
        var rawStats = pkm.GetStats(pi);
        var ivsOrDvs = new[]
        {
            pkm.IV_HP,
            pkm.IV_ATK,
            pkm.IV_DEF,
            pkm.IV_SPA,
            pkm.IV_SPD,
            pkm.IV_SPE,
        };
        var calcStats = new int[6];
        for (var i = 0; i < 6; i++)
        {
            calcStats[i] = rawStats[PokemonEditorModel.DisplayToPkhexStatIndices[i]];
        }

        var natures = GameInfo.Strings.natures;
        var natureIdx = (int)pkm.Nature;
        var natureName = pkm.Format >= 3 && (uint)natureIdx < (uint)natures.Length
            ? natures[natureIdx]
            : "—";

        var abilities = GameInfo.Strings.abilitylist;
        var abilityName = pkm.Format >= 3 && (uint)pkm.Ability < (uint)abilities.Length
            ? abilities[pkm.Ability]
            : "—";

        var genderSymbol = pkm.Gender switch
        {
            0 => "♂",
            1 => "♀",
            _ => "—",
        };

        string hpDisplay;
        if (pkm.Format <= 1)
        {
            hpDisplay = "N/A (Gen 1)";
        }
        else
        {
            var hpType = pkm.HPType;
            var hpTypes = GameInfo.Strings.HiddenPowerTypes;
            var typeName = (uint)hpType < (uint)hpTypes.Length ? hpTypes[hpType] : $"Type {hpType}";
            hpDisplay = $"{typeName} • {pkm.HPPower}";
        }

        var la = existingAnalysis ?? PkhexLegalityContext.AnalyzeActive(pkm);
        var status = LegalityUiHelper.GetStatus(la);
        var issue = status == LegalityStatus.Legal
            ? "Legal!"
            : LegalityUiHelper.GetFirstIssue(la);

        return new PidIvSnapshot
        {
            Pid = pkm.PID,
            RawPackedIvs = pkm.GetIVs(),
            Format = pkm.Format,
            Species = pkm.Species,
            Level = pkm.CurrentLevel,
            Nature = pkm.Nature,
            NatureName = natureName,
            Gender = pkm.Gender,
            GenderSymbol = genderSymbol,
            AbilityNumber = pkm.AbilityNumber,
            AbilityId = pkm.Ability,
            AbilityName = abilityName,
            IsShiny = pkm.IsShiny,
            IvsOrDvs = ivsOrDvs,
            IvOrDvTotal = ivsOrDvs.Sum(),
            MaxIvOrDv = pkm is GBPKM ? PokemonEditorModel.MaxDvGen12 : PokemonEditorModel.MaxIvGen3To5,
            CalculatedStats = calcStats,
            HiddenPowerDisplay = hpDisplay,
            LegalityStatus = status,
            LegalitySummary = string.IsNullOrWhiteSpace(issue) ? LegalityUiHelper.GetStatusLabel(status) : issue,
            MethodLabel = methodLabel ?? string.Empty,
        };
    }

    public static void ApplySnapshot(PKM target, PidIvSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(snapshot);

        target.PID = snapshot.Pid;
        if (target is GBPKM)
        {
            target.IV_ATK = Math.Clamp(snapshot.IvsOrDvs[1], 0, 15);
            target.IV_DEF = Math.Clamp(snapshot.IvsOrDvs[2], 0, 15);
            target.IV_SPA = Math.Clamp(snapshot.IvsOrDvs[3], 0, 15);
            target.IV_SPE = Math.Clamp(snapshot.IvsOrDvs[5], 0, 15);
        }
        else
        {
            target.SetIVs(snapshot.RawPackedIvs);
        }

        if (target.Format >= 5)
        {
            target.Nature = snapshot.Nature;
        }

        if (target.Format is 6 or 7)
        {
            target.Gender = snapshot.Gender;
            target.AbilityNumber = snapshot.AbilityNumber;
            target.Ability = snapshot.AbilityId;
        }
        else if (target.Format >= 3)
        {
            if (snapshot.AbilityNumber == 4 && target.PersonalInfo.AbilityCount > 2)
            {
                target.RefreshAbility(2);
            }
            else if (target.PersonalInfo.AbilityCount > 0)
            {
                var slot = Math.Clamp(snapshot.AbilityNumber - 1, 0, target.PersonalInfo.AbilityCount - 1);
                target.RefreshAbility(slot);
            }
        }

        target.ResetPartyStats();
        target.RefreshChecksum();
    }

    public static Task<PidIvRollResult> RollAsync(
        PKM source,
        PidIvRollOptions options,
        IProgress<PidIvSearchProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Roll(source, options, progress, cancellationToken), cancellationToken);

    public static PidIvRollResult Roll(
        PKM source,
        PidIvRollOptions options,
        IProgress<PidIvSearchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var sw = Stopwatch.StartNew();

        if (source is PK6 or PK7)
            return RollThreeDs(source, options, sw, progress, cancellationToken);

        if (source.Format > 5)
            throw new NotSupportedException("PID generation is unavailable for 3DS saves.");

        if (source.Format <= 2)
        {
            return RollGen12(source, options, sw, cancellationToken);
        }

        if (source.Format == 5)
        {
            return RollGen5(source, options, sw, cancellationToken);
        }

        return RollGen34(source, options, sw, progress, cancellationToken);
    }

    private static PidIvRollResult RollGen12(
        PKM source,
        PidIvRollOptions options,
        Stopwatch sw,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var candidate = source.Clone();
        var preset = options.Gen12Preset;

        if (preset == Gen12DvPreset.MaxDvs)
        {
            candidate.IV_ATK = 15;
            candidate.IV_DEF = 15;
            candidate.IV_SPE = 15;
            candidate.IV_SPA = 15;
            sw.Stop();
            var snapMax = CaptureSnapshot(candidate, "Gen 1/2 • Max DVs");
            return new PidIvRollResult(true, snapMax, 1, 1, sw.Elapsed.TotalMilliseconds, "Max DVs (15/15/15/15) applied.");
        }

        if (preset == Gen12DvPreset.ShinyGen2 && source.Format == 2)
        {
            var prevAtk = candidate.IV_ATK;
            var pickedAtk = Gen2ShinyAtkDvs[Random.Shared.Next(Gen2ShinyAtkDvs.Length)];
            if (pickedAtk == prevAtk && Gen2ShinyAtkDvs.Length > 1)
            {
                pickedAtk = Gen2ShinyAtkDvs[(Array.IndexOf(Gen2ShinyAtkDvs, prevAtk) + 1 + Random.Shared.Next(Gen2ShinyAtkDvs.Length - 1)) % Gen2ShinyAtkDvs.Length];
            }

            candidate.IV_ATK = pickedAtk;
            candidate.IV_DEF = 10;
            candidate.IV_SPE = 10;
            candidate.IV_SPA = 10;
            sw.Stop();
            var snapShiny = CaptureSnapshot(candidate, "Gen 2 • Shiny DVs");
            return new PidIvRollResult(true, snapShiny, 1, 1, sw.Elapsed.TotalMilliseconds, $"Shiny Gen 2 (ATK={pickedAtk}, DEF/SPE/SPC=10).");
        }

        // Normal DVs aleatórios (0..15) respeitando ShinyMode em Gen 2.
        const int maxTries = 256;
        for (var attempt = 1; attempt <= maxTries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            if (options.ShinyMode == ShinyFilterMode.Force && source.Format == 2)
            {
                candidate.IV_ATK = Gen2ShinyAtkDvs[Random.Shared.Next(Gen2ShinyAtkDvs.Length)];
                candidate.IV_DEF = 10;
                candidate.IV_SPE = 10;
                candidate.IV_SPA = 10;
            }
            else
            {
                candidate.IV_ATK = Random.Shared.Next(16);
                candidate.IV_DEF = Random.Shared.Next(16);
                candidate.IV_SPE = Random.Shared.Next(16);
                candidate.IV_SPA = Random.Shared.Next(16);
            }

            if (options.ShinyMode == ShinyFilterMode.Avoid && candidate.IsShiny)
            {
                continue;
            }

            if (candidate.IV_ATK == source.IV_ATK
                && candidate.IV_DEF == source.IV_DEF
                && candidate.IV_SPE == source.IV_SPE
                && candidate.IV_SPA == source.IV_SPA
                && attempt < maxTries)
            {
                continue;
            }

            sw.Stop();
            var snap = CaptureSnapshot(candidate, $"Gen {source.Format} • Random DVs");
            return new PidIvRollResult(true, snap, attempt, 1, sw.Elapsed.TotalMilliseconds, "DVs generated successfully.");
        }

        sw.Stop();
        return new PidIvRollResult(false, null, maxTries, 0, sw.Elapsed.TotalMilliseconds, "Could not generate a new DV combination.");
    }

    private static PidIvRollResult RollGen5(
        PKM source,
        PidIvRollOptions options,
        Stopwatch sw,
        CancellationToken ct)
    {
        var genderRatio = source.PersonalInfo.Gender;
        var desiredGender = source.Gender;
        var isDualGender = source.PersonalInfo.IsDualGender;

        var isHiddenAbility = source.AbilityNumber == 4;
        uint desiredAbilityBit16;
        if (isHiddenAbility)
        {
            // Gen 5 Hidden Ability exige bit 16 == 0.
            desiredAbilityBit16 = 0u;
        }
        else if (options.KeepAbility)
        {
            desiredAbilityBit16 = source.PID & 0x0001_0000u;
        }
        else
        {
            desiredAbilityBit16 = source.PersonalInfo.AbilityCount >= 2 && Random.Shared.Next(2) == 1
                ? 0x0001_0000u
                : 0u;
        }

        var chosenNature = options.KeepNature
            ? source.Nature
            : (Nature)Random.Shared.Next(25);

        var sourceHasEncounter = PkhexLegalityContext.AnalyzeActive(source).EncounterMatch is not EncounterInvalid;
        uint pid = 0;
        var found = false;
        var attempts = 0;
        const int maxTries = 65_536;

        if (options.ShinyMode == ShinyFilterMode.Force)
        {
            // Para Shiny em Gen 5 em O(1): escolhe low16 compatível com Gênero,
            // depois calcula high16 = TID ^ SID ^ low16 ^ xor (0..7) preservando bit 16 da Ability.
            for (var i = 1; i <= maxTries; i++)
            {
                ct.ThrowIfCancellationRequested();
                attempts = i;
                var low = (uint)Random.Shared.Next(0x1_0000);
                if (options.KeepGender && isDualGender && EntityGender.GetFromPIDAndRatio(low, genderRatio) != desiredGender)
                {
                    continue;
                }

                var shinyXor = (uint)Random.Shared.Next(8);
                var high = ((uint)source.TID16 ^ (uint)source.SID16 ^ low ^ shinyXor) & 0xFFFFu;
                var wantHighBit0 = desiredAbilityBit16 != 0 ? 1u : 0u;
                if ((high & 1u) != wantHighBit0)
                {
                    high ^= 1u; // 0..7 é fechado sob XOR 1, mantendo IsShiny garantido.
                }

                var candidatePid = (high << 16) | low;
                if (candidatePid == source.PID && i < maxTries)
                {
                    continue;
                }

                if (sourceHasEncounter && !PassesGen5PidType(source, candidatePid, chosenNature, isHiddenAbility, options.KeepAbility))
                {
                    continue;
                }

                pid = candidatePid;
                found = true;
                break;
            }
        }
        else
        {
            for (var i = 1; i <= maxTries; i++)
            {
                ct.ThrowIfCancellationRequested();
                attempts = i;
                var candidatePid = NextRandomUInt32();
                if ((options.KeepAbility || isHiddenAbility) && (candidatePid & 0x0001_0000u) != desiredAbilityBit16)
                {
                    continue;
                }

                if (options.KeepGender && isDualGender && EntityGender.GetFromPIDAndRatio(candidatePid, genderRatio) != desiredGender)
                {
                    continue;
                }

                var isShiny = ShinyUtil.GetIsShiny3(source.ID32, candidatePid);
                if (options.ShinyMode == ShinyFilterMode.Avoid && isShiny)
                {
                    continue;
                }

                if (candidatePid == source.PID && chosenNature == source.Nature && i < maxTries)
                {
                    continue;
                }

                if (sourceHasEncounter && !PassesGen5PidType(source, candidatePid, chosenNature, isHiddenAbility, options.KeepAbility))
                {
                    continue;
                }

                pid = candidatePid;
                found = true;
                break;
            }
        }

        sw.Stop();
        if (!found)
        {
            return new PidIvRollResult(
                false,
                null,
                attempts,
                0,
                sw.Elapsed.TotalMilliseconds,
                "Could not find a Gen 5 PID for the selected filters.");
        }

        var candidate = source.Clone();
        candidate.PID = pid;
        candidate.Nature = chosenNature;
        if (!isHiddenAbility && !options.KeepAbility && candidate.PersonalInfo.AbilityCount >= 2)
        {
            candidate.RefreshAbility((int)((pid >> 16) & 1u));
        }

        var snap = CaptureSnapshot(candidate, "Gen 5 • PID (IVs kept)");
        return new PidIvRollResult(
            true,
            snap,
            attempts,
            1,
            sw.Elapsed.TotalMilliseconds,
            $"Gen 5 PID generated in {attempts} attempt(s).");
    }

    private static bool PassesGen5PidType(
        PKM source,
        uint candidatePid,
        Nature chosenNature,
        bool isHiddenAbility,
        bool keepAbility)
    {
        var check = source.Clone();
        check.PID = candidatePid;
        check.Nature = chosenNature;
        if (!isHiddenAbility && !keepAbility && check.PersonalInfo.AbilityCount >= 2)
        {
            check.RefreshAbility((int)((candidatePid >> 16) & 1u));
        }

        var la = PkhexLegalityContext.AnalyzeActive(check);
        return la.EncounterMatch is not EncounterInvalid
               && la.Info.PIDIVMatches
               && !la.Results.Any(r => r is { Valid: false, Identifier: CheckIdentifier.PID or CheckIdentifier.Encounter });
    }

    private static PidIvRollResult RollGen34(
        PKM source,
        PidIvRollOptions options,
        Stopwatch sw,
        IProgress<PidIvSearchProgress>? progress,
        CancellationToken ct)
    {
        if (options.Method is not (PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_4))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Method, "RNG method must be Method_1, Method_2, or Method_4.");
        }

        var desiredNature = (byte)source.Nature;
        var genderRatio = source.PersonalInfo.Gender;
        var desiredGender = source.Gender;
        var isDualGender = source.PersonalInfo.IsDualGender;
        var desiredAbilityBit = source.PID & 1u;

        var minSingleIv = Math.Clamp(options.MinSingleIv, 0, PokemonEditorModel.MaxIvGen3To5);
        var minTotalIv = Math.Clamp(options.MinTotalIv, 0, PokemonEditorModel.MaxIvGen3To5 * 6);

        var attempts = 0;
        var encounterChecks = 0;

        if (options.KeepIVs)
        {
            var exactPairs = ClassicPidIvGenerator.GenerateForIVs(options.Method, source.GetIVs());
            if (exactPairs.Length == 0)
            {
                sw.Stop();
                return new PidIvRollResult(
                    false,
                    null,
                    0,
                    0,
                    sw.Elapsed.TotalMilliseconds,
                    $"No {FormatMethodName(options.Method)} seed produces the exact current IVs. Disable 'Keep IVs' to roll new IVs.");
            }

            var validMatches = new List<ClassicPidIvGenerator.PidIvPair>();
            foreach (var pair in exactPairs)
            {
                ct.ThrowIfCancellationRequested();
                attempts++;
                if (!PassesPidFilters(pair.Pid, source.ID32, desiredAbilityBit, desiredNature, genderRatio, desiredGender, isDualGender, options))
                {
                    continue;
                }

                encounterChecks++;
                progress?.Report(new PidIvSearchProgress(attempts, encounterChecks));
                if (MatchesWithOptionalAbilityRefresh(source, pair, options.KeepAbility))
                {
                    validMatches.Add(pair);
                }
            }

            sw.Stop();
            if (validMatches.Count == 0)
            {
                return new PidIvRollResult(
                    false,
                    null,
                    attempts,
                    encounterChecks,
                    sw.Elapsed.TotalMilliseconds,
                    $"No {FormatMethodName(options.Method)} PID keeps the exact IVs with the current filters and encounter.");
            }

            // Se houver mais de um seed válido, evita repetir o PID atual quando possível.
            var candidates = validMatches.Where(p => p.Pid != source.PID).ToList();
            var chosen = candidates.Count > 0
                ? candidates[Random.Shared.Next(candidates.Count)]
                : validMatches[Random.Shared.Next(validMatches.Count)];

            var snap = BuildGen34Snapshot(source, chosen, options);
            return new PidIvRollResult(
                true,
                snap,
                attempts,
                encounterChecks,
                sw.Elapsed.TotalMilliseconds,
                $"{FormatMethodName(options.Method)} (IVs kept) • {validMatches.Count} option(s).");
        }

        if (options.ShinyMode == ShinyFilterMode.Force)
        {
            return RollGen34ForceShiny(
                source,
                options,
                desiredAbilityBit,
                desiredNature,
                genderRatio,
                desiredGender,
                isDualGender,
                minSingleIv,
                minTotalIv,
                sw,
                progress,
                ct);
        }

        for (attempts = 1; attempts <= DefaultMaxAttempts; attempts++)
        {
            if ((attempts & 0x3FF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (attempts % ProgressInterval == 0)
            {
                progress?.Report(new PidIvSearchProgress(attempts, encounterChecks));
            }

            var pair = ClassicPidIvGenerator.Generate(options.Method, NextRandomUInt32());
            if (!PassesPidFilters(pair.Pid, source.ID32, desiredAbilityBit, desiredNature, genderRatio, desiredGender, isDualGender, options))
            {
                continue;
            }

            if (!PassesIvFilters(pair.Ivs, minSingleIv, minTotalIv))
            {
                continue;
            }

            if (pair.Pid == source.PID && pair.Ivs == source.GetIVs())
            {
                continue;
            }

            if (++encounterChecks > DefaultMaxEncounterChecks)
            {
                break;
            }

            ct.ThrowIfCancellationRequested();
            progress?.Report(new PidIvSearchProgress(attempts, encounterChecks));
            if (!MatchesWithOptionalAbilityRefresh(source, pair, options.KeepAbility))
            {
                continue;
            }

            sw.Stop();
            var snap = BuildGen34Snapshot(source, pair, options);
            return new PidIvRollResult(
                true,
                snap,
                attempts,
                encounterChecks,
                sw.Elapsed.TotalMilliseconds,
                $"{FormatMethodName(options.Method)} in {sw.Elapsed.TotalMilliseconds:F0} ms ({attempts:N0} seeds).");
        }

        sw.Stop();
        return new PidIvRollResult(
            false,
            null,
            attempts - 1,
            encounterChecks,
            sw.Elapsed.TotalMilliseconds,
            "No PID/IV pair found within the search limit. Try another method or relax the filters.");
    }

    private static PidIvRollResult RollGen34ForceShiny(
        PKM source,
        PidIvRollOptions options,
        uint desiredAbilityBit,
        byte desiredNature,
        byte genderRatio,
        byte desiredGender,
        bool isDualGender,
        int minSingleIv,
        int minTotalIv,
        Stopwatch sw,
        IProgress<PidIvSearchProgress>? progress,
        CancellationToken ct)
    {
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsPID];
        var idXor = (uint)(source.TID16 ^ source.SID16);
        var attempts = 0;
        var encounterChecks = 0;

        for (attempts = 1; attempts <= DefaultMaxAttempts; attempts++)
        {
            if ((attempts & 0x3FF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (attempts % ProgressInterval == 0)
            {
                progress?.Report(new PidIvSearchProgress(attempts, encounterChecks));
            }

            var low = (uint)Random.Shared.Next(0x1_0000);
            if (options.KeepAbility && (low & 1u) != desiredAbilityBit)
            {
                continue;
            }

            if (options.KeepGender && isDualGender && EntityGender.GetFromPIDAndRatio(low, genderRatio) != desiredGender)
            {
                continue;
            }

            var xorOffset = Random.Shared.Next(8);
            for (var x = 0; x < 8; x++)
            {
                var shinyXor = (uint)((xorOffset + x) & 7);
                var high = (idXor ^ low ^ shinyXor) & 0xFFFFu;
                var candidatePid = (high << 16) | low;
                if (options.KeepNature && candidatePid % 25u != desiredNature)
                {
                    continue;
                }

                var seedCount = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
                for (var s = 0; s < seedCount; s++)
                {
                    var pair = ClassicPidIvGenerator.Generate(options.Method, seeds[s]);
                    if (!PassesIvFilters(pair.Ivs, minSingleIv, minTotalIv))
                    {
                        continue;
                    }

                    if (pair.Pid == source.PID && pair.Ivs == source.GetIVs())
                    {
                        continue;
                    }

                    if (++encounterChecks > DefaultMaxEncounterChecks)
                    {
                        sw.Stop();
                        return new PidIvRollResult(
                            false,
                            null,
                            attempts,
                            encounterChecks - 1,
                            sw.Elapsed.TotalMilliseconds,
                            "Encounter check limit reached for Shiny with the current filters.");
                    }

                    ct.ThrowIfCancellationRequested();
                    progress?.Report(new PidIvSearchProgress(attempts, encounterChecks));
                    if (!MatchesWithOptionalAbilityRefresh(source, pair, options.KeepAbility))
                    {
                        continue;
                    }

                    sw.Stop();
                    var snap = BuildGen34Snapshot(source, pair, options);
                    return new PidIvRollResult(
                        true,
                        snap,
                        attempts,
                        encounterChecks,
                        sw.Elapsed.TotalMilliseconds,
                        $"★ Shiny {FormatMethodName(options.Method)} in {sw.Elapsed.TotalMilliseconds:F0} ms.");
                }
            }
        }

        sw.Stop();
        return new PidIvRollResult(
            false,
            null,
            attempts - 1,
            encounterChecks,
            sw.Elapsed.TotalMilliseconds,
            "No compatible Shiny found. Try relaxing Nature/Ability/Min IV.");
    }

    private static bool PassesPidFilters(
        uint pid,
        uint id32,
        uint desiredAbilityBit,
        byte desiredNature,
        byte genderRatio,
        byte desiredGender,
        bool isDualGender,
        PidIvRollOptions options)
    {
        if (options.KeepAbility && (pid & 1u) != desiredAbilityBit)
        {
            return false;
        }

        if (options.KeepNature && pid % 25u != desiredNature)
        {
            return false;
        }

        if (options.KeepGender && isDualGender && EntityGender.GetFromPIDAndRatio(pid, genderRatio) != desiredGender)
        {
            return false;
        }

        var isShiny = ShinyUtil.GetIsShiny3(id32, pid);
        return options.ShinyMode switch
        {
            ShinyFilterMode.Avoid => !isShiny,
            ShinyFilterMode.Force => isShiny,
            _ => true,
        };
    }

    private static bool PassesIvFilters(uint packedIvs, int minSingleIv, int minTotalIv)
    {
        if (minSingleIv <= 0 && minTotalIv <= 0)
        {
            return true;
        }

        var hp = (int)(packedIvs & 0x1F);
        var atk = (int)((packedIvs >> 5) & 0x1F);
        var def = (int)((packedIvs >> 10) & 0x1F);
        var spe = (int)((packedIvs >> 15) & 0x1F);
        var spa = (int)((packedIvs >> 20) & 0x1F);
        var spd = (int)((packedIvs >> 25) & 0x1F);

        if (minSingleIv > 0 && (hp < minSingleIv || atk < minSingleIv || def < minSingleIv || spa < minSingleIv || spd < minSingleIv || spe < minSingleIv))
        {
            return false;
        }

        return hp + atk + def + spa + spd + spe >= minTotalIv;
    }

    private static bool MatchesWithOptionalAbilityRefresh(PKM source, ClassicPidIvGenerator.PidIvPair pair, bool keepAbility) =>
        ClassicPidIvGenerator.MatchesEncounterRng(source, pair, refreshAbilityFromPid: !keepAbility);

    private static PidIvSnapshot BuildGen34Snapshot(
        PKM source,
        ClassicPidIvGenerator.PidIvPair pair,
        PidIvRollOptions options)
    {
        var candidate = source.Clone();
        candidate.PID = pair.Pid;
        candidate.SetIVs(pair.Ivs);
        if (!options.KeepAbility && candidate.PersonalInfo.AbilityCount > 0)
        {
            var bitSlot = Math.Clamp((int)(pair.Pid & 1u), 0, candidate.PersonalInfo.AbilityCount - 1);
            candidate.RefreshAbility(bitSlot);
        }

        return CaptureSnapshot(candidate, FormatMethodName(options.Method));
    }

    public static string FormatMethodName(PIDType method) => method switch
    {
        PIDType.Method_1 => "Method 1",
        PIDType.Method_2 => "Method 2",
        PIDType.Method_4 => "Method 4",
        _ => method.ToString(),
    };

    private static uint NextRandomUInt32() =>
        (uint)Random.Shared.NextInt64(uint.MaxValue + 1L);
}

/// <summary>Sessão interativa do gerador ao vivo acoplada a um <see cref="PokemonEditorModel"/> com pilha Undo (até 15 rolls).</summary>
public sealed class PidIvLiveSession
{
    public const int MaxUndoHistory = 15;

    private readonly List<PidIvSnapshot> _undoStack = new(MaxUndoHistory);

    public PokemonEditorModel Editor { get; }
    public PidIvMethodSuggestion MethodSuggestion { get; }
    public PidIvRollResult? LastResult { get; private set; }

    public int UndoCount => _undoStack.Count;
    public bool CanUndo => _undoStack.Count > 0;

    public PidIvLiveSession(PokemonEditorModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        Editor = editor;
        MethodSuggestion = PidIvLiveGenerator.SuggestMethod(editor.Pokemon);
    }

    public PidIvSnapshot CaptureCurrentSnapshot() =>
        PidIvLiveGenerator.CaptureSnapshot(
            Editor.Pokemon,
            LastResult?.Snapshot?.MethodLabel ?? MethodSuggestion.Label,
            Editor.AnalyzeLegality());

    public async Task<PidIvRollResult> RollAsync(
        PidIvRollOptions options,
        IProgress<PidIvSearchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var previous = CaptureCurrentSnapshot();
        var sourceCopy = Editor.Pokemon.Clone();
        var result = Editor.Format is 6 or 7
            ? await Task.Run(() =>
            {
                using var context = new PkhexLegalityContext(Editor.SaveFile, cancellationToken);
                return PidIvLiveGenerator.Roll(sourceCopy, options, progress, cancellationToken);
            }, cancellationToken)
            : await PidIvLiveGenerator.RollAsync(sourceCopy, options, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LastResult = result;

        if (result is { Succeeded: true, Snapshot: { } nextSnapshot })
        {
            PushUndo(previous);
            Editor.ApplyPidIvSnapshot(nextSnapshot);
        }

        return result;
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0)
        {
            return false;
        }

        var lastIndex = _undoStack.Count - 1;
        var previous = _undoStack[lastIndex];
        _undoStack.RemoveAt(lastIndex);

        Editor.ApplyPidIvSnapshot(previous);
        LastResult = new PidIvRollResult(
            true,
            previous,
            0,
            0,
            0,
            $"Previous roll restored ({_undoStack.Count} remaining in history).");
        return true;
    }

    private void PushUndo(PidIvSnapshot snapshot)
    {
        if (_undoStack.Count >= MaxUndoHistory)
        {
            _undoStack.RemoveAt(0);
        }
        _undoStack.Add(snapshot);
    }
}
