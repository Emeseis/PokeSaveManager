using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Encounters;

public sealed class EncounterService
{
    public const int DefaultMaxResults = 500;

    private static readonly object MgdbInitLock = new();
    private static bool _mgdbInitialized;

    public static void EnsureMgdbInitialized()
    {
        if (_mgdbInitialized)
        {
            return;
        }

        lock (MgdbInitLock)
        {
            if (_mgdbInitialized)
            {
                return;
            }

            PkhexRuntimeInfo.EnsureInitialized();
            EncounterEvent.RefreshMGDB(ReadOnlySpan<string>.Empty);
            _mgdbInitialized = true;
        }
    }

    public static IReadOnlyList<(int Generation, GameVersion Version)> ResolveTargetVersions(
        SaveFile? save,
        EncounterSearchScope scope,
        int? generationFilter,
        GameVersion? specificVersion)
    {
        var list = new List<(int Generation, GameVersion Version)>();

        if (specificVersion is { } sv and not GameVersion.Any)
        {
            var g = GetGenerationForConcreteVersion(sv);
            if (g is >= 1 and <= 7 && (!generationFilter.HasValue || generationFilter.Value == g))
            {
                list.Add((g, sv));
            }
            return list;
        }

        if (generationFilter is { } genFilter and >= 1 and <= 7)
        {
            if (save is not null && save.Generation == genFilter && scope == EncounterSearchScope.CurrentSaveVersion)
            {
                AddExpandedSaveVersions(save, list);
                if (list.Count > 0)
                {
                    return list;
                }
            }

            foreach (var v in PokemonInsertionService.GetMainlineVersionsForGeneration(genFilter))
            {
                list.Add((genFilter, v));
            }
            return list;
        }

        if (save is null || scope == EncounterSearchScope.AllGen1To5)
        {
            for (var gen = 1; gen <= 7; gen++)
            {
                foreach (var v in PokemonInsertionService.GetMainlineVersionsForGeneration(gen))
                {
                    list.Add((gen, v));
                }
            }
            return list;
        }

        if (scope == EncounterSearchScope.CurrentSaveGeneration)
        {
            foreach (var v in PokemonInsertionService.GetMainlineVersionsForGeneration(save.Generation))
            {
                list.Add((save.Generation, v));
            }
            return list;
        }

        // CurrentSaveVersion
        AddExpandedSaveVersions(save, list);
        if (list.Count == 0)
        {
            foreach (var v in PokemonInsertionService.GetMainlineVersionsForGeneration(save.Generation))
            {
                list.Add((save.Generation, v));
            }
        }

        return list;
    }

    public Task<EncounterSearchResult> SearchAsync(
        EncounterQuery query,
        SaveFile? save,
        int maxResults = DefaultMaxResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Task.Run(() => Search(query, save, maxResults, cancellationToken), cancellationToken);
    }

    public EncounterSearchResult Search(
        EncounterQuery query,
        SaveFile? save,
        int maxResults = DefaultMaxResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureMgdbInitialized();

        var sw = Stopwatch.StartNew();
        var limit = Math.Max(1, maxResults);
        var criteria = query.Criteria;
        var groups = query.Groups;
        if (groups == EncounterTypeGroup.None)
        {
            sw.Stop();
            return new EncounterSearchResult([], 0, sw.Elapsed.TotalMilliseconds, false);
        }

        var targets = ResolveTargetVersions(save, query.Scope, criteria.Generation, query.SpecificVersion);
        if (targets.Count == 0)
        {
            sw.Stop();
            return new EncounterSearchResult([], 0, sw.Elapsed.TotalMilliseconds, false);
        }

        var results = new List<EncounterEntry>(Math.Min(limit, 128));
        var seenKeys = new HashSet<(GameVersion Version, IEncounterable Template)>();
        var totalMatched = 0;
        var truncated = false;

        var speciesNames = GameInfo.Strings.specieslist;
        var hasMoves = criteria.MoveIds is { Count: > 0 };
        var requiredMoves = hasMoves ? criteria.MoveIds!.ToArray() : [];
        var textQuery = criteria.TextQuery?.Trim();
        var hasText = !string.IsNullOrEmpty(textQuery);

        foreach (var (gen, version) in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (truncated)
            {
                break;
            }

            var maxSpecies = GetMaxSpeciesForVersion(gen, version);
            ushort startSpecies;
            ushort endSpecies;
            if (criteria.Species is { } targetSpecies and > 0)
            {
                if (targetSpecies > maxSpecies)
                {
                    continue;
                }
                startSpecies = targetSpecies;
                endSpecies = targetSpecies;
            }
            else
            {
                startSpecies = 1;
                endSpecies = maxSpecies;
            }

            var blank = CreateBlankForGeneration(gen);
            var generator = EncounterGenerator.GetGenerator(version, (byte)gen);
            var versionLabel = GetShortVersionLabel(version);

            for (var sp = startSpecies; sp <= endSpecies; sp++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                blank.Species = sp;

                IEnumerable<IEncounterable> encounters;
                if (hasMoves)
                {
                    encounters = EnumerateWithMoves(blank, version, requiredMoves, criteria.MatchAllMoves, groups);
                }
                else
                {
                    var chain = new[]
                    {
                        new EvoCriteria
                        {
                            Species = sp,
                            Form = 0,
                            LevelMax = 100,
                            LevelMin = 1,
                        },
                    };
                    encounters = generator.GetPossible(blank, chain, version, groups);
                }

                var spName = sp < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[sp])
                    ? speciesNames[sp]
                    : $"#{sp}";

                using var context = new PkhexLegalityContext(save, cancellationToken);
                foreach (var enc in encounters)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (enc.Species != sp)
                    {
                        continue;
                    }

                    var encGroup = ClassifyGroup(enc);
                    if ((groups & encGroup) == 0)
                    {
                        continue;
                    }

                    if (!MatchesEncounterCriteria(enc, criteria))
                    {
                        continue;
                    }

                    var locationName = ResolveLocationName(enc, gen);
                    if (hasText &&
                        !spName.Contains(textQuery!, StringComparison.OrdinalIgnoreCase) &&
                        !enc.LongName.Contains(textQuery!, StringComparison.OrdinalIgnoreCase) &&
                        !enc.Name.Contains(textQuery!, StringComparison.OrdinalIgnoreCase) &&
                        !locationName.Contains(textQuery!, StringComparison.OrdinalIgnoreCase) &&
                        !versionLabel.Contains(textQuery!, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!seenKeys.Add((version, enc)))
                    {
                        continue;
                    }

                    totalMatched++;
                    if (results.Count >= limit)
                    {
                        truncated = true;
                        break;
                    }

                    var ctx = GenerationToContext(gen);
                    var spritePath = SpritePaths.GetPokemonSprite(enc.Species, ctx, enc.IsEgg, enc.Form, gender: 0);

                    results.Add(new EncounterEntry(
                        Encounter: enc,
                        Species: enc.Species,
                        Form: enc.Form,
                        SpeciesName: spName,
                        EncounterName: enc.LongName,
                        TypeBadge: GetGroupLabel(encGroup),
                        Group: encGroup,
                        Generation: gen,
                        Version: version,
                        VersionLabel: versionLabel,
                        LevelMin: enc.LevelMin,
                        LevelMax: enc.LevelMax,
                        LocationName: locationName,
                        IsEgg: enc.IsEgg,
                        ShinyRule: enc.Shiny,
                        SpritePath: spritePath));
                }

                if (truncated)
                {
                    break;
                }
            }
        }

        sw.Stop();
        return new EncounterSearchResult(results, totalMatched, sw.Elapsed.TotalMilliseconds, truncated);
    }

    public GeneratedPokemonPreview GeneratePreview(
        EncounterEntry entry,
        SaveSession? saveSession,
        PokemonSearchCriteria? criteria = null,
        int preferredBox = 0)
    {
        ArgumentNullException.ThrowIfNull(entry);
        EnsureMgdbInitialized();

        var trainer = PokemonInsertionService.CreateTrainerInfoForEncounter(
            saveSession?.SaveFile,
            entry.Generation,
            entry.Version,
            out _);

        using var context = new PkhexLegalityContext(saveSession?.SaveFile);
        var encCriteria = BuildEncounterCriteria(criteria, entry.Encounter);
        PKM generated;
        try
        {
            generated = entry.Encounter.ConvertToPKM(trainer, encCriteria);
            PokemonInsertionService.NormalizeGen5EggIfNeeded(generated);

            // If constrained criteria produced an illegal result (e.g., PID-locked shiny or fixed nature),
            // retry cleanly with Unrestricted criteria.
            if (!encCriteria.Equals(EncounterCriteria.Unrestricted))
            {
                var check = new LegalityAnalysis(generated);
                if (!check.Valid)
                {
                    generated = entry.Encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    PokemonInsertionService.NormalizeGen5EggIfNeeded(generated);
                }
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Constrained encounter generation failed: {0}", ex);
            generated = entry.Encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            PokemonInsertionService.NormalizeGen5EggIfNeeded(generated);
        }

        var title = $"{entry.TypeBadge} • {entry.VersionLabel} • {entry.LocationName}";
        return PokemonInsertionService.BuildPreview(generated, title, saveSession, preferredBox, criteria);
    }

    public static string GetShortVersionLabel(GameVersion version) => version switch
    {
        GameVersion.RD => "Red",
        GameVersion.BU => "Blue",
        GameVersion.GN => "Green",
        GameVersion.YW => "Yellow",
        GameVersion.GD => "Gold",
        GameVersion.SI => "Silver",
        GameVersion.C => "Crystal",
        GameVersion.R => "Ruby",
        GameVersion.S => "Sapphire",
        GameVersion.E => "Emerald",
        GameVersion.FR => "FireRed",
        GameVersion.LG => "LeafGreen",
        GameVersion.CXD => "Colo/XD",
        GameVersion.D => "Diamond",
        GameVersion.P => "Pearl",
        GameVersion.Pt => "Platinum",
        GameVersion.HG => "HeartGold",
        GameVersion.SS => "SoulSilver",
        GameVersion.B => "Black",
        GameVersion.W => "White",
        GameVersion.B2 => "Black 2",
        GameVersion.W2 => "White 2",
        GameVersion.X => "X",
        GameVersion.Y => "Y",
        GameVersion.OR => "Omega Ruby",
        GameVersion.AS => "Alpha Sapphire",
        GameVersion.SN => "Sun",
        GameVersion.MN => "Moon",
        GameVersion.US => "Ultra Sun",
        GameVersion.UM => "Ultra Moon",
        _ => version.ToString(),
    };

    public static string GetGroupLabel(EncounterTypeGroup group) => group switch
    {
        EncounterTypeGroup.Slot => "Wild",
        EncounterTypeGroup.Static => "Static",
        EncounterTypeGroup.Mystery => "Gift",
        EncounterTypeGroup.Trade => "Trade",
        EncounterTypeGroup.Egg => "Egg",
        _ => "Other",
    };

    public static EncounterTypeGroup ClassifyGroup(IEncounterable encounter)
    {
        var typeName = encounter.GetType().Name;
        if (typeName.Contains("Egg", StringComparison.Ordinal))
        {
            return EncounterTypeGroup.Egg;
        }

        if (typeName.Contains("Trade", StringComparison.Ordinal))
        {
            return EncounterTypeGroup.Trade;
        }

        if (encounter is MysteryGift || typeName.Contains("Gift", StringComparison.Ordinal))
        {
            return EncounterTypeGroup.Mystery;
        }

        if (typeName.Contains("Slot", StringComparison.Ordinal))
        {
            return EncounterTypeGroup.Slot;
        }

        return EncounterTypeGroup.Static;
    }

    private static IEnumerable<IEncounterable> EnumerateWithMoves(
        PKM blank, GameVersion version, ushort[] requiredMoves, bool matchAll, EncounterTypeGroup groups)
    {
        var requests = matchAll
            ? new[] { requiredMoves.AsMemory() }
            : Enumerable.Range(0, requiredMoves.Length).Select(index => requiredMoves.AsMemory(index, 1));
        foreach (var moves in requests)
        {
            foreach (var encounter in EncounterMovesetGenerator.GenerateEncounters(blank, moves, [version]))
            {
                if ((groups & ClassifyGroup(encounter)) != 0)
                    yield return encounter;
            }
        }
    }

    private static bool MatchesEncounterCriteria(IEncounterable enc, PokemonSearchCriteria criteria)
    {
        if (criteria.IsEgg is { } isEgg && enc.IsEgg != isEgg)
        {
            return false;
        }

        if (criteria.IsShiny == true && enc.Shiny == Shiny.Never)
        {
            return false;
        }

        if (criteria.IsShiny == false && enc.Shiny == Shiny.Always)
        {
            return false;
        }

        if (criteria.MinLevel is { } minLv && enc.LevelMax < minLv)
        {
            return false;
        }

        if (criteria.MaxLevel is { } maxLv && enc.LevelMin > maxLv)
        {
            return false;
        }

        return true;
    }

    private static EncounterCriteria BuildEncounterCriteria(PokemonSearchCriteria? criteria, IEncounterable enc)
    {
        if (criteria is null)
        {
            return EncounterCriteria.Unrestricted;
        }

        var shiny = criteria.IsShiny switch
        {
            true when enc.Shiny != Shiny.Never => Shiny.Always,
            false when enc.Shiny != Shiny.Always => Shiny.Never,
            _ => Shiny.Random,
        };

        var nature = criteria.Nature ?? Nature.Random;
        if (shiny == Shiny.Random && nature == Nature.Random)
        {
            return EncounterCriteria.Unrestricted;
        }

        return EncounterCriteria.Unrestricted with
        {
            Shiny = shiny,
            Nature = nature,
        };
    }

    private static void AddExpandedSaveVersions(SaveFile save, List<(int Generation, GameVersion Version)> list)
    {
        var candidates = PokemonInsertionService.GetMainlineVersionsForGeneration(save.Generation);
        foreach (var v in candidates)
        {
            if (save.Version.Contains(v))
            {
                list.Add((save.Generation, v));
            }
        }
    }

    private static string ResolveLocationName(IEncounterable enc, int gen)
    {
        if (gen == 1)
        {
            return "Kanto";
        }

        var name = GameInfo.GetLocationName(enc.IsEgg, enc.Location, (byte)gen, (byte)gen, enc.Version);
        return string.IsNullOrWhiteSpace(name) ? $"Location #{enc.Location}" : name;
    }

    private static int GetGenerationForConcreteVersion(GameVersion version)
    {
        for (var gen = 1; gen <= 7; gen++)
        {
            if (PokemonInsertionService.GetMainlineVersionsForGeneration(gen).Contains(version))
            {
                return gen;
            }
        }
        return 0;
    }

    private static ushort GetMaxSpeciesForVersion(int gen, GameVersion version) => gen switch
    {
        1 => 151,
        2 => 251,
        3 => 386,
        4 => 493,
        5 => 649,
        6 => 721,
        7 => version is GameVersion.SN or GameVersion.MN ? (ushort)802 : (ushort)807,
        _ => 807,
    };

    private static PKM CreateBlankForGeneration(int gen) => gen switch
    {
        1 => new PK1(),
        2 => new PK2(),
        3 => new PK3(),
        4 => new PK4(),
        5 => new PK5(),
        6 => new PK6(),
        _ => new PK7(),
    };

    private static EntityContext GenerationToContext(int gen) => gen switch
    {
        1 => EntityContext.Gen1,
        2 => EntityContext.Gen2,
        3 => EntityContext.Gen3,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        6 => EntityContext.Gen6,
        _ => EntityContext.Gen7,
    };
}
