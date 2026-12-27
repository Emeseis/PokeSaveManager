using PKHeX.Core;

namespace PokeSaveManager.Core.Pokedex;

public enum PokedexGenerationMode
{
    Unsupported = 0,
    Gen12Simple = 1,
    Gen3Classic = 2,
    Gen4Zukan = 3,
    Gen5Zukan = 4,
    Gen6Zukan = 5,
    Gen7Zukan = 6,
}

public enum PokedexFilterStatus
{
    All = 0,
    Caught = 1,
    SeenOnly = 2,
    Unseen = 3,
}

public sealed record PokedexCapabilities(
    PokedexGenerationMode Mode,
    ushort MaxSpecies,
    bool SupportsNationalDex,
    bool SupportsUnownPid,
    bool SupportsSpindaPid,
    bool SupportsGenderFlags,
    bool SupportsShinyFlags,
    bool SupportsForms,
    bool SupportsLanguages,
    string ModeSummary);

public sealed record PokedexEntrySummary(
    ushort Species,
    string SpeciesName,
    bool Seen,
    bool Caught,
    string SpritePath,
    bool HasForms,
    int FormCount,
    int SeenFormCount);

public sealed record PokedexFormFlag(
    byte FormIndex,
    string Name,
    bool SeenNormal,
    bool SeenShiny);

public sealed record PokedexLanguageFlag(
    int BitIndex,
    LanguageID LanguageId,
    string Code,
    string Name,
    bool IsSet);

public sealed record PokedexEntryDetail(
    ushort Species,
    string SpeciesName,
    string SpritePath,
    PokedexGenerationMode Mode,
    bool Seen,
    bool Caught,
    bool IsDualGender,
    bool OnlyMale,
    bool OnlyFemale,
    bool Genderless,
    bool SeenMale,
    bool SeenFemale,
    bool SeenShinyMale,
    bool SeenShinyFemale,
    IReadOnlyList<PokedexFormFlag> Forms,
    bool SupportsLanguages,
    IReadOnlyList<PokedexLanguageFlag> Languages,
    bool HasUnownPid,
    uint UnownPid,
    byte UnownForm,
    bool HasSpindaPid,
    uint SpindaPid);

public sealed record PokedexOverview(
    PokedexCapabilities Capabilities,
    int SeenCount,
    int CaughtCount,
    ushort MaxSpecies,
    bool NationalDexUnlocked,
    IReadOnlyList<PokedexEntrySummary> Entries);

public sealed record PokedexBatchResult(
    int AffectedCount,
    int SeenCount,
    int CaughtCount,
    ushort MaxSpecies);
