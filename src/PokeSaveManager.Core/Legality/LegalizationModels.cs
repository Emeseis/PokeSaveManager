using PKHeX.Core;

namespace PokeSaveManager.Core.Legality;

public enum LegalizationChangeCategory
{
    Identity,
    Origin,
    Battle,
    Stats,
    Cosmetic,
    Internal,
}

public readonly record struct LegalizationChange(
    LegalizationChangeCategory Category,
    string FieldLabel,
    string? OldValue,
    string? NewValue);

public sealed record LegalizationChanges(IReadOnlyList<LegalizationChange> Changes)
{
    public static LegalizationChanges Empty { get; } = new([]);

    public int Count => Changes.Count;
    public bool IsEmpty => Changes.Count == 0;

    public IEnumerable<IGrouping<LegalizationChangeCategory, LegalizationChange>> ByCategory() =>
        Changes.GroupBy(static c => c.Category);
}

public abstract record LegalizationOutcome(PKM Pokemon);

public sealed record LegalizationSuccess(PKM Pokemon) : LegalizationOutcome(Pokemon)
{
    public LegalizationChanges Changes { get; init; } = LegalizationChanges.Empty;
    public bool UsedPreserveMode { get; init; }
}

public sealed record LegalizationFailure(PKM Pokemon, string Reason) : LegalizationOutcome(Pokemon);

public sealed record LegalizationTimeout(PKM Pokemon, string Reason) : LegalizationOutcome(Pokemon);
