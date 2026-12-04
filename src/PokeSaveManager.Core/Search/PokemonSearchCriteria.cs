using PKHeX.Core;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Search;

[Flags]
public enum SearchScope
{
    None = 0,
    Party = 1 << 0,
    Boxes = 1 << 1,
    Bank = 1 << 2,
    Save = Party | Boxes,
    All = Party | Boxes | Bank,
}

public sealed record PokemonSearchCriteria(
    SearchScope Scope = SearchScope.All,
    string? TextQuery = null,
    ushort? Species = null,
    bool? IsShiny = null,
    bool? IsEgg = null,
    int? Generation = null,
    Nature? Nature = null,
    int? AbilityId = null,
    IReadOnlyList<ushort>? MoveIds = null,
    bool MatchAllMoves = true,
    bool? HasHeldItem = null,
    int? HeldItemId = null,
    string? HeldItemName = null,
    int? MinIvHp = null,
    int? MinIvAtk = null,
    int? MinIvDef = null,
    int? MinIvSpa = null,
    int? MinIvSpd = null,
    int? MinIvSpe = null,
    int? MinPerfectIvCount = null,
    int? MinIvTotal = null,
    int? MinLevel = null,
    int? MaxLevel = null,
    LegalityStatus? Legality = null)
{
    public bool HasAnyIvFilter =>
        MinIvHp.HasValue
        || MinIvAtk.HasValue
        || MinIvDef.HasValue
        || MinIvSpa.HasValue
        || MinIvSpd.HasValue
        || MinIvSpe.HasValue
        || MinPerfectIvCount.HasValue
        || MinIvTotal.HasValue;

    public int ActiveFilterCount
    {
        get
        {
            var count = 0;
            if (!string.IsNullOrWhiteSpace(TextQuery)) count++;
            if (Species is > 0) count++;
            if (IsShiny.HasValue) count++;
            if (IsEgg.HasValue) count++;
            if (Generation is >= 1 and <= 5) count++;
            if (Nature.HasValue) count++;
            if (AbilityId is > 0) count++;
            if (MoveIds is { Count: > 0 }) count++;
            if (HasHeldItem.HasValue || HeldItemId is > 0 || !string.IsNullOrWhiteSpace(HeldItemName)) count++;
            if (HasAnyIvFilter) count++;
            if (MinLevel.HasValue || MaxLevel.HasValue) count++;
            if (Legality.HasValue) count++;
            return count;
        }
    }

    public bool HasAnyFilter => ActiveFilterCount > 0;

    public string BuildSummary()
    {
        var parts = new List<string>(6);
        if (!string.IsNullOrWhiteSpace(TextQuery)) parts.Add($"\"{TextQuery.Trim()}\"");
        if (Species is { } sp and > 0)
        {
            var names = GameInfo.Strings.specieslist;
            var label = sp < names.Length && !string.IsNullOrWhiteSpace(names[sp]) ? names[sp] : $"#{sp}";
            parts.Add(label);
        }
        if (IsShiny == true) parts.Add("Shiny");
        else if (IsShiny == false) parts.Add("Non-Shiny");
        if (Generation is { } gen and >= 1 and <= 5) parts.Add($"Gen {gen}");
        if (Nature is { } nat)
        {
            var nNames = GameInfo.Strings.natures;
            parts.Add((uint)nat < (uint)nNames.Length ? nNames[(int)nat] : nat.ToString());
        }
        if (AbilityId is { } ab and > 0)
        {
            var aNames = GameInfo.Strings.abilitylist;
            parts.Add((uint)ab < (uint)aNames.Length ? aNames[ab] : $"Ability #{ab}");
        }
        if (MoveIds is { Count: > 0 }) parts.Add($"{MoveIds.Count} move(s)");
        if (!string.IsNullOrWhiteSpace(HeldItemName)) parts.Add(HeldItemName.Trim());
        else if (HasHeldItem == true) parts.Add("Holding item");
        else if (HasHeldItem == false) parts.Add("No item");
        if (MinPerfectIvCount is { } perf and > 0) parts.Add($"{perf}+ Max IV/DV");
        else if (HasAnyIvFilter) parts.Add("IV/DV filter");
        if (Legality is { } leg) parts.Add(leg.ToString());

        return parts.Count == 0 ? "All Pokémon" : string.Join(" • ", parts);
    }
}
