using PKHeX.Core;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Core.Encounters;

public enum EncounterSearchScope
{
    CurrentSaveVersion,
    CurrentSaveGeneration,
    AllGen1To5,
}

public sealed record EncounterQuery(
    PokemonSearchCriteria Criteria,
    EncounterSearchScope Scope = EncounterSearchScope.CurrentSaveVersion,
    EncounterTypeGroup Groups = EncounterTypeGroup.Slot
        | EncounterTypeGroup.Static
        | EncounterTypeGroup.Mystery
        | EncounterTypeGroup.Trade
        | EncounterTypeGroup.Egg,
    GameVersion? SpecificVersion = null);

public sealed record EncounterEntry(
    IEncounterable Encounter,
    ushort Species,
    byte Form,
    string SpeciesName,
    string EncounterName,
    string TypeBadge,
    EncounterTypeGroup Group,
    int Generation,
    GameVersion Version,
    string VersionLabel,
    byte LevelMin,
    byte LevelMax,
    string LocationName,
    bool IsEgg,
    Shiny ShinyRule,
    string SpritePath);

public sealed record EncounterSearchResult(
    IReadOnlyList<EncounterEntry> Items,
    int TotalMatched,
    double ElapsedMilliseconds,
    bool Truncated);
