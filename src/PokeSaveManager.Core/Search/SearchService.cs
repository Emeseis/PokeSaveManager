using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Search;

public sealed class SearchService
{
    public const int DefaultMaxResults = 500;
    private const int MaxGen1To5MoveId = 559;
    private const int MaxGen1To5AbilityId = 164;

    public bool Matches(
        PKM pokemon,
        PokemonSearchCriteria criteria,
        SaveFile? saveContext,
        bool isParty,
        out LegalityStatus? computedLegality)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ArgumentNullException.ThrowIfNull(criteria);
        computedLegality = null;

        if (pokemon.Species == 0)
        {
            return false;
        }

        if (criteria.Species is { } sp and > 0 && pokemon.Species != sp)
        {
            return false;
        }

        if (criteria.Generation is { } gen and >= 1 and <= 5 && pokemon.Format != gen)
        {
            return false;
        }

        if (criteria.IsShiny is { } shiny && pokemon.IsShiny != shiny)
        {
            return false;
        }

        if (criteria.IsEgg is { } egg && pokemon.IsEgg != egg)
        {
            return false;
        }

        if (criteria.MinLevel is { } minLv && pokemon.CurrentLevel < minLv)
        {
            return false;
        }

        if (criteria.MaxLevel is { } maxLv && pokemon.CurrentLevel > maxLv)
        {
            return false;
        }

        if (criteria.Nature is { } nat)
        {
            if (pokemon.Format < 3 || pokemon.Nature != nat)
            {
                return false;
            }
        }

        if (criteria.AbilityId is { } abId and > 0)
        {
            if (pokemon.Format < 3 || pokemon.Ability != abId)
            {
                return false;
            }
        }

        if (!MatchesHeldItem(pokemon, criteria))
        {
            return false;
        }

        if (criteria.HasAnyIvFilter && !MatchesIvs(pokemon, criteria))
        {
            return false;
        }

        if (criteria.MoveIds is { Count: > 0 } requiredMoves && !MatchesMoves(pokemon, requiredMoves, criteria.MatchAllMoves))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(criteria.TextQuery))
        {
            var q = criteria.TextQuery.Trim();
            var speciesName = GetSpeciesName(pokemon.Species);
            var nick = pokemon.Nickname ?? string.Empty;
            var ot = pokemon.OriginalTrainerName ?? string.Empty;

            if (!speciesName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !nick.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !ot.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (criteria.Legality is { } targetLegality)
        {
            var la = saveContext is not null
                ? LegalityReportService.AnalyzeSlot(saveContext, pokemon, isParty)
                : new LegalityAnalysis(pokemon);
            var status = LegalityUiHelper.GetStatus(la);
            computedLegality = status;
            if (status != targetLegality)
            {
                return false;
            }
        }

        return true;
    }

    public Task<SearchExecutionResult> SearchAsync(
        PokemonSearchCriteria criteria,
        SaveSession? saveSession,
        PokemonBankService? bankService,
        int maxResults = DefaultMaxResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        return Task.Run(
            () => Search(criteria, saveSession, bankService, maxResults, cancellationToken),
            cancellationToken);
    }

    public SearchExecutionResult Search(
        PokemonSearchCriteria criteria,
        SaveSession? saveSession,
        PokemonBankService? bankService,
        int maxResults = DefaultMaxResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        cancellationToken.ThrowIfCancellationRequested();
        PkhexRuntimeInfo.EnsureInitialized();

        var sw = Stopwatch.StartNew();
        var limit = Math.Max(1, maxResults);
        var results = new List<PokemonSearchResult>();
        var scanned = 0;
        var truncated = false;

        if (saveSession is not null)
        {
            var save = saveSession.SaveFile;
            if (criteria.Legality.HasValue)
            {
                ParseSettings.InitFromSaveFileData(save);
            }

            if (criteria.Scope.HasFlag(SearchScope.Party) && save.HasParty)
            {
                for (var i = 0; i < saveSession.PartyCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var pkm = saveSession.GetPartySlot(i);
                    if (pkm.Species == 0)
                    {
                        continue;
                    }

                    scanned++;
                    if (Matches(pkm, criteria, save, isParty: true, out var legality))
                    {
                        if (results.Count >= limit)
                        {
                            truncated = true;
                            break;
                        }

                        var slot = PokemonSlotRef.Party(i);
                        results.Add(BuildResult(SearchResultSource.Party, slot, null, slot.DisplayLabel, pkm, legality));
                    }
                }
            }

            if (!truncated && criteria.Scope.HasFlag(SearchScope.Boxes) && save.HasBox)
            {
                for (var b = 0; b < saveSession.BoxCount && !truncated; b++)
                {
                    for (var s = 0; s < saveSession.BoxSlotCount; s++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var pkm = saveSession.GetBoxSlot(b, s);
                        if (pkm.Species == 0)
                        {
                            continue;
                        }

                        scanned++;
                        if (Matches(pkm, criteria, save, isParty: false, out var legality))
                        {
                            if (results.Count >= limit)
                            {
                                truncated = true;
                                break;
                            }

                            var slot = PokemonSlotRef.Box(b, s);
                            results.Add(BuildResult(SearchResultSource.Box, slot, null, slot.DisplayLabel, pkm, legality));
                        }
                    }
                }
            }
        }

        if (!truncated && criteria.Scope.HasFlag(SearchScope.Bank) && bankService is not null)
        {
            var bankEntries = bankService.QueryDetails(
                species: criteria.Species,
                generation: criteria.Generation,
                isShiny: criteria.IsShiny,
                isEgg: criteria.IsEgg);

            foreach (var entry in bankEntries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scanned++;
                if (Matches(entry.Pokemon, criteria, saveContext: null, isParty: false, out var legality))
                {
                    if (results.Count >= limit)
                    {
                        truncated = true;
                        break;
                    }

                    var location = $"Bank • {entry.Summary.BoxTag}";
                    results.Add(BuildResult(SearchResultSource.Bank, null, entry.Summary.Id, location, entry.Pokemon, legality));
                }
            }
        }

        sw.Stop();
        return new SearchExecutionResult(results, scanned, sw.Elapsed.TotalMilliseconds, truncated);
    }

    public static string GetHeldItemDisplayName(PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        if (pokemon.Format <= 1 || pokemon.HeldItem <= 0)
        {
            return string.Empty;
        }

        var items = GameInfo.Strings.GetItemStrings(pokemon.Context, pokemon.Version);
        return (uint)pokemon.HeldItem < (uint)items.Length && !string.IsNullOrWhiteSpace(items[pokemon.HeldItem])
            ? items[pokemon.HeldItem]
            : $"Item #{pokemon.HeldItem}";
    }

    public static IReadOnlyList<PickerOption> GetSpeciesOptions()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.specieslist;
        var max = Math.Min(PkhexRuntimeInfo.MaxGen1To5SpeciesId, names.Length - 1);
        var list = new List<PickerOption>(max + 1) { new(0, "(Any Species)") };
        for (var i = 1; i <= max; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, $"#{i:000} {names[i]}"));
            }
        }
        return list;
    }

    public static IReadOnlyList<PickerOption> GetMoveOptions()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.movelist;
        var max = Math.Min(MaxGen1To5MoveId, names.Length - 1);
        var list = new List<PickerOption>(max + 1) { new(0, "(Any Move)") };
        for (var i = 1; i <= max; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public static IReadOnlyList<PickerOption> GetAbilityOptions()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.abilitylist;
        var max = Math.Min(MaxGen1To5AbilityId, names.Length - 1);
        var list = new List<PickerOption>(max + 1) { new(0, "(Any Ability)") };
        for (var i = 1; i <= max; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public static IReadOnlyList<PickerOption> GetNatureOptions()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.natures;
        var count = Math.Min(25, names.Length);
        var list = new List<PickerOption>(count + 1) { new(-1, "(Any Nature)") };
        for (var i = 0; i < count; i++)
        {
            list.Add(new PickerOption(i, names[i]));
        }
        return list;
    }

    public static IReadOnlyList<PickerOption> GetHeldItemOptions(SaveFile? activeSave)
    {
        PkhexRuntimeInfo.EnsureInitialized();
        var list = new List<PickerOption>
        {
            new(-1, "(Any Item)"),
            new(-2, "(Holding Any Item)"),
            new(0, "(No Held Item)"),
        };

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var source = activeSave is { Generation: >= 2 }
            ? GameInfo.Strings.GetItemStrings(activeSave.Context, activeSave.Version)
            : GameInfo.Strings.GetItemStrings(EntityContext.Gen5, GameVersion.B2);

        for (var i = 1; i < source.Length; i++)
        {
            var name = source[i];
            if (!string.IsNullOrWhiteSpace(name)
                && !name.StartsWith("???", StringComparison.Ordinal)
                && seenNames.Add(name))
            {
                list.Add(new PickerOption(i, name));
            }
        }

        return list;
    }

    private static bool MatchesHeldItem(PKM pokemon, PokemonSearchCriteria criteria)
    {
        var hasItem = pokemon.Format >= 2 && pokemon.HeldItem > 0;

        if (criteria.HasHeldItem is { } wantHasItem && hasItem != wantHasItem)
        {
            return false;
        }

        if (criteria.HeldItemId is { } itemId and > 0)
        {
            if (!hasItem || pokemon.HeldItem != itemId)
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.HeldItemName))
        {
            if (!hasItem)
            {
                return false;
            }

            var actualName = GetHeldItemDisplayName(pokemon);
            if (!string.Equals(actualName, criteria.HeldItemName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesIvs(PKM pokemon, PokemonSearchCriteria criteria)
    {
        var hp = pokemon.IV_HP;
        var atk = pokemon.IV_ATK;
        var def = pokemon.IV_DEF;
        var spa = pokemon.IV_SPA;
        var spd = pokemon.IV_SPD;
        var spe = pokemon.IV_SPE;

        if (criteria.MinIvHp is { } mHp && hp < mHp) return false;
        if (criteria.MinIvAtk is { } mAtk && atk < mAtk) return false;
        if (criteria.MinIvDef is { } mDef && def < mDef) return false;
        if (criteria.MinIvSpa is { } mSpa && spa < mSpa) return false;
        if (criteria.MinIvSpd is { } mSpd && spd < mSpd) return false;
        if (criteria.MinIvSpe is { } mSpe && spe < mSpe) return false;

        if (criteria.MinIvTotal is { } minTotal && hp + atk + def + spa + spd + spe < minTotal)
        {
            return false;
        }

        if (criteria.MinPerfectIvCount is { } minPerfect and > 0)
        {
            var maxIv = pokemon.MaxIV;
            var perfect = 0;
            if (hp >= maxIv) perfect++;
            if (atk >= maxIv) perfect++;
            if (def >= maxIv) perfect++;
            if (spa >= maxIv) perfect++;
            if (spd >= maxIv) perfect++;
            if (spe >= maxIv) perfect++;
            if (perfect < minPerfect)
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesMoves(PKM pokemon, IReadOnlyList<ushort> moveIds, bool matchAll)
    {
        if (matchAll)
        {
            foreach (var move in moveIds)
            {
                if (move == 0) continue;
                if (pokemon.Move1 != move && pokemon.Move2 != move && pokemon.Move3 != move && pokemon.Move4 != move)
                {
                    return false;
                }
            }
            return true;
        }

        foreach (var move in moveIds)
        {
            if (move == 0) continue;
            if (pokemon.Move1 == move || pokemon.Move2 == move || pokemon.Move3 == move || pokemon.Move4 == move)
            {
                return true;
            }
        }
        return false;
    }

    private static PokemonSearchResult BuildResult(
        SearchResultSource source,
        PokemonSlotRef? slot,
        long? bankEntryId,
        string locationLabel,
        PKM pokemon,
        LegalityStatus? legality)
    {
        var speciesName = GetSpeciesName(pokemon.Species);
        var nickname = string.IsNullOrWhiteSpace(pokemon.Nickname) ? speciesName : pokemon.Nickname;

        var natureName = "—";
        var abilityName = "—";
        if (pokemon.Format >= 3)
        {
            var natures = GameInfo.Strings.natures;
            var natIdx = (int)pokemon.Nature;
            natureName = (uint)natIdx < (uint)natures.Length ? natures[natIdx] : pokemon.Nature.ToString();

            var abilities = GameInfo.Strings.abilitylist;
            abilityName = (uint)pokemon.Ability < (uint)abilities.Length && !string.IsNullOrWhiteSpace(abilities[pokemon.Ability])
                ? abilities[pokemon.Ability]
                : $"#{pokemon.Ability}";
        }

        var heldItemName = GetHeldItemDisplayName(pokemon);
        if (string.IsNullOrEmpty(heldItemName))
        {
            heldItemName = "None";
        }

        var maxIv = pokemon.MaxIV;
        var ivTotal = pokemon.IV_HP + pokemon.IV_ATK + pokemon.IV_DEF + pokemon.IV_SPA + pokemon.IV_SPD + pokemon.IV_SPE;
        var perfectCount = 0;
        if (pokemon.IV_HP >= maxIv) perfectCount++;
        if (pokemon.IV_ATK >= maxIv) perfectCount++;
        if (pokemon.IV_DEF >= maxIv) perfectCount++;
        if (pokemon.IV_SPA >= maxIv) perfectCount++;
        if (pokemon.IV_SPD >= maxIv) perfectCount++;
        if (pokemon.IV_SPE >= maxIv) perfectCount++;

        return new PokemonSearchResult(
            Source: source,
            Slot: slot,
            BankEntryId: bankEntryId,
            LocationLabel: locationLabel,
            Pokemon: pokemon,
            Species: pokemon.Species,
            SpeciesName: speciesName,
            Nickname: nickname,
            Level: pokemon.CurrentLevel,
            IsShiny: pokemon.IsShiny,
            IsEgg: pokemon.IsEgg,
            Generation: pokemon.Format,
            NatureName: natureName,
            AbilityName: abilityName,
            HeldItemName: heldItemName,
            IvTotal: ivTotal,
            PerfectIvCount: perfectCount,
            MaxIvPerStat: maxIv,
            Legality: legality,
            SpritePath: SpritePaths.GetPokemonSprite(pokemon));
    }

    private static string GetSpeciesName(ushort species)
    {
        var names = GameInfo.Strings.specieslist;
        return species < names.Length && !string.IsNullOrWhiteSpace(names[species])
            ? names[species]
            : $"#{species}";
    }
}
