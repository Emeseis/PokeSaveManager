using PKHeX.Core;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Pokedex;

public sealed partial class PokedexService
{
    public static readonly string[] UnownFormLabels =
    [
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
        "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "!", "?",
    ];

    private static readonly (int BitIndex, LanguageID LanguageId, string Code, string Name)[] Gen4Languages =
    [
        (0, LanguageID.Japanese, "JPN", "Japanese"),
        (1, LanguageID.English, "ENG", "English"),
        (2, LanguageID.French, "FRE", "French"),
        (3, LanguageID.German, "GER", "German"),
        (4, LanguageID.Italian, "ITA", "Italian"),
        (5, LanguageID.Spanish, "SPA", "Spanish"),
    ];

    private static readonly (int BitIndex, LanguageID LanguageId, string Code, string Name)[] Gen5Languages =
    [
        (0, LanguageID.Japanese, "JPN", "Japanese"),
        (1, LanguageID.English, "ENG", "English"),
        (2, LanguageID.French, "FRE", "French"),
        (3, LanguageID.Italian, "ITA", "Italian"),
        (4, LanguageID.German, "GER", "German"),
        (5, LanguageID.Spanish, "SPA", "Spanish"),
    ];

    private const ushort Gen5MaxLanguageSpecies = 493;

    public PokedexCapabilities GetCapabilities(SaveFile saveFile)
    {
        ArgumentNullException.ThrowIfNull(saveFile);

        if (!saveFile.HasPokeDex)
        {
            return new PokedexCapabilities(
                PokedexGenerationMode.Unsupported,
                0,
                false,
                false,
                false,
                false,
                false,
                false,
                false,
                "Pokédex not supported");
        }

        return saveFile switch
        {
            SAV1 or SAV2 => new PokedexCapabilities(
                PokedexGenerationMode.Gen12Simple,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: false,
                SupportsUnownPid: false,
                SupportsSpindaPid: false,
                SupportsGenderFlags: false,
                SupportsShinyFlags: false,
                SupportsForms: false,
                SupportsLanguages: false,
                ModeSummary: $"Gen {saveFile.Generation} • Seen / Caught"),

            SAV3 => new PokedexCapabilities(
                PokedexGenerationMode.Gen3Classic,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: true,
                SupportsUnownPid: true,
                SupportsSpindaPid: true,
                SupportsGenderFlags: false,
                SupportsShinyFlags: false,
                SupportsForms: false,
                SupportsLanguages: false,
                ModeSummary: "Gen 3 • Seen / Caught + Unown/Spinda"),

            SAV4 => new PokedexCapabilities(
                PokedexGenerationMode.Gen4Zukan,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: true,
                SupportsUnownPid: false,
                SupportsSpindaPid: true,
                SupportsGenderFlags: true,
                SupportsShinyFlags: false,
                SupportsForms: true,
                SupportsLanguages: true,
                ModeSummary: "Gen 4 • Zukan4 (Forms, Gender, Lang)"),

            SAV5 => new PokedexCapabilities(
                PokedexGenerationMode.Gen5Zukan,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: true,
                SupportsUnownPid: false,
                SupportsSpindaPid: true,
                SupportsGenderFlags: true,
                SupportsShinyFlags: true,
                SupportsForms: true,
                SupportsLanguages: true,
                ModeSummary: "Gen 5 • Zukan5 (Forms, Gender, Shiny, Lang)"),

            SAV6XY or SAV6AO => new PokedexCapabilities(
                PokedexGenerationMode.Gen6Zukan,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: true,
                SupportsUnownPid: false,
                SupportsSpindaPid: true,
                SupportsGenderFlags: true,
                SupportsShinyFlags: true,
                SupportsForms: true,
                SupportsLanguages: true,
                ModeSummary: "Gen 6 • Zukan6 (Forms, Gender, Shiny, Lang)"),

            SAV7SM or SAV7USUM => new PokedexCapabilities(
                PokedexGenerationMode.Gen7Zukan,
                saveFile.MaxSpeciesID,
                SupportsNationalDex: false,
                SupportsUnownPid: false,
                SupportsSpindaPid: false,
                SupportsGenderFlags: true,
                SupportsShinyFlags: true,
                SupportsForms: true,
                SupportsLanguages: true,
                ModeSummary: "Gen 7 • Zukan7 (Forms, Gender, Shiny, Lang)"),

            _ => new PokedexCapabilities(
                PokedexGenerationMode.Unsupported,
                saveFile.MaxSpeciesID,
                false,
                false,
                false,
                false,
                false,
                false,
                false,
                $"Gen {saveFile.Generation} • Unsupported"),
        };
    }

    public PokedexOverview GetOverview(SaveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        PkhexRuntimeInfo.EnsureInitialized();

        var save = session.SaveFile;
        var caps = GetCapabilities(save);
        if (caps.Mode == PokedexGenerationMode.Unsupported)
        {
            return new PokedexOverview(caps, 0, 0, 0, false, []);
        }

        var speciesNames = GameInfo.Strings.specieslist;
        var entries = new List<PokedexEntrySummary>(caps.MaxSpecies);
        var seenCount = 0;
        var caughtCount = 0;

        for (ushort s = 1; s <= caps.MaxSpecies; s++)
        {
            var seen = save.GetSeen(s);
            var caught = save.GetCaught(s);
            if (seen) seenCount++;
            if (caught) caughtCount++;

            var name = s < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[s])
                ? speciesNames[s]
                : $"#{s:000}";

            var (formCount, seenFormCount) = GetFormCounts(save, s);
            var defaultGender = GetDefaultGender(save, s);
            var spritePath = SpritePaths.GetPokemonSprite(s, save.Context, isEgg: false, form: 0, gender: defaultGender);

            entries.Add(new PokedexEntrySummary(
                Species: s,
                SpeciesName: name,
                Seen: seen,
                Caught: caught,
                SpritePath: spritePath,
                HasForms: formCount > 0,
                FormCount: formCount,
                SeenFormCount: seenFormCount));
        }

        var natDex = GetNationalDexUnlocked(save);
        return new PokedexOverview(caps, seenCount, caughtCount, caps.MaxSpecies, natDex, entries);
    }

    public IReadOnlyList<PokedexEntrySummary> FilterEntries(
        IReadOnlyList<PokedexEntrySummary> entries,
        PokedexFilterStatus status,
        string? query)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var q = query?.Trim();
        var hasQuery = !string.IsNullOrEmpty(q);
        var results = new List<PokedexEntrySummary>(entries.Count);

        foreach (var entry in entries)
        {
            var statusMatch = status switch
            {
                PokedexFilterStatus.Caught => entry.Caught,
                PokedexFilterStatus.SeenOnly => entry.Seen && !entry.Caught,
                PokedexFilterStatus.Unseen => !entry.Seen && !entry.Caught,
                _ => true,
            };
            if (!statusMatch)
            {
                continue;
            }

            if (hasQuery &&
                !entry.SpeciesName.Contains(q!, StringComparison.OrdinalIgnoreCase) &&
                !entry.Species.ToString().Contains(q!, StringComparison.OrdinalIgnoreCase) &&
                !entry.Species.ToString("000").Contains(q!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            results.Add(entry);
        }

        return results;
    }

    public PokedexEntryDetail GetEntryDetail(SaveSession session, ushort species)
    {
        ArgumentNullException.ThrowIfNull(session);
        PkhexRuntimeInfo.EnsureInitialized();

        var save = session.SaveFile;
        ValidateSpecies(save, species);

        var caps = GetCapabilities(save);
        var speciesNames = GameInfo.Strings.specieslist;
        var speciesName = species < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[species])
            ? speciesNames[species]
            : $"#{species:000}";

        var pi = save.Personal.GetFormEntry(species, 0);
        var defaultGender = pi.OnlyFemale ? (byte)1 : (byte)0;
        var spritePath = SpritePaths.GetPokemonSprite(species, save.Context, isEgg: false, form: 0, gender: defaultGender);

        var seen = save.GetSeen(species);
        var caught = save.GetCaught(species);

        bool seenMale = false, seenFemale = false, seenShinyMale = false, seenShinyFemale = false;
        IReadOnlyList<PokedexFormFlag> forms = [];
        bool supportsLang = false;
        IReadOnlyList<PokedexLanguageFlag> languages = [];
        bool hasUnownPid = false;
        uint unownPid = 0;
        byte unownForm = 0;
        bool hasSpindaPid = false;
        uint spindaPid = 0;

        switch (save)
        {
            case SAV3 sav3:
                if (species == (ushort)Species.Unown)
                {
                    hasUnownPid = true;
                    unownPid = sav3.SmallBlock.DexPIDUnown;
                    unownForm = EntityPID.GetUnownForm3(unownPid);
                }
                else if (species == (ushort)Species.Spinda)
                {
                    hasSpindaPid = true;
                    spindaPid = sav3.SmallBlock.DexPIDSpinda;
                }
                break;

            case SAV4 sav4:
                (seenMale, seenFemale) = ReadZukan4GenderFlags(sav4, species, pi);
                forms = ReadZukan4Forms(sav4, species);
                supportsLang = sav4.Dex.HasLanguage(species);
                if (supportsLang)
                {
                    languages = ReadZukan4Languages(sav4, species);
                }
                if (species == (ushort)Species.Spinda)
                {
                    hasSpindaPid = true;
                    spindaPid = sav4.Dex.SpindaPID;
                }
                break;

            case SAV5 sav5:
                (seenMale, seenFemale, seenShinyMale, seenShinyFemale) = ReadZukan5GenderShinyFlags(sav5, species, pi);
                forms = ReadZukan5Forms(sav5, species);
                supportsLang = species <= Gen5MaxLanguageSpecies;
                if (supportsLang)
                {
                    languages = ReadZukan5Languages(sav5, species);
                }
                if (species == (ushort)Species.Spinda)
                {
                    hasSpindaPid = true;
                    spindaPid = sav5.Zukan.Spinda;
                }
                break;

            case SAV6XY or SAV6AO:
                var sav6 = (SAV6)save;
                (seenMale, seenFemale, seenShinyMale, seenShinyFemale) = ReadZukan6GenderShinyFlags(sav6, species, pi);
                forms = ReadZukan6Forms(sav6, species);
                supportsLang = true;
                languages = ReadZukan6Languages(sav6, species);
                if (species == (ushort)Species.Spinda)
                {
                    hasSpindaPid = true;
                    spindaPid = GetZukan6(sav6).Spinda;
                }
                break;

            case SAV7SM or SAV7USUM:
                var sav7 = (SAV7)save;
                (seenMale, seenFemale, seenShinyMale, seenShinyFemale) = ReadZukan7GenderShinyFlags(sav7, species, pi);
                forms = ReadZukan7Forms(sav7, species);
                supportsLang = true;
                languages = ReadZukan7Languages(sav7, species);
                break;
        }

        return new PokedexEntryDetail(
            Species: species,
            SpeciesName: speciesName,
            SpritePath: spritePath,
            Mode: caps.Mode,
            Seen: seen,
            Caught: caught,
            IsDualGender: pi.IsDualGender,
            OnlyMale: pi.OnlyMale,
            OnlyFemale: pi.OnlyFemale,
            Genderless: pi.Genderless,
            SeenMale: seenMale,
            SeenFemale: seenFemale,
            SeenShinyMale: seenShinyMale,
            SeenShinyFemale: seenShinyFemale,
            Forms: forms,
            SupportsLanguages: supportsLang,
            Languages: languages,
            HasUnownPid: hasUnownPid,
            UnownPid: unownPid,
            UnownForm: unownForm,
            HasSpindaPid: hasSpindaPid,
            SpindaPid: spindaPid);
    }

    public PokedexEntryDetail SetSpeciesState(SaveSession session, ushort species, bool seen, bool caught)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        if (caught)
        {
            seen = true;
        }
        else if (!seen)
        {
            caught = false;
        }

        var defaultGender = GetDefaultGender(save, species);

        switch (save)
        {
            case SAV1 or SAV2:
                save.SetSeen(species, seen);
                save.SetCaught(species, caught);
                break;

            case SAV3 sav3:
                sav3.SetSeen(species, seen);
                sav3.SetCaught(species, caught);
                if (!seen && species == (ushort)Species.Unown)
                    sav3.SmallBlock.DexPIDUnown = 0;
                if (!seen && species == (ushort)Species.Spinda)
                    sav3.SmallBlock.DexPIDSpinda = 0;
                sav3.MirrorSeenFlags();
                break;

            case SAV4 sav4:
                if (!seen)
                {
                    sav4.Dex.ClearDexEntryAll(species);
                }
                else
                {
                    var wasSeen = sav4.Dex.GetSeen(species);
                    sav4.Dex.SetSeen(species, true);
                    if (!wasSeen)
                    {
                        sav4.Dex.SetSeenGenderNewFlag(species, defaultGender);
                    }
                    sav4.Dex.SetCaught(species, caught);
                }
                break;

            case SAV5 sav5:
                if (!seen)
                {
                    ClearGen5Entry(sav5, species);
                }
                else
                {
                    if (!sav5.Zukan.GetSeen(species))
                    {
                        sav5.Zukan.SetSeen(species, defaultGender, isShiny: false, value: true);
                    }
                    RefreshGen5Display(sav5.Zukan, species);
                    sav5.Zukan.SetCaught(species, caught);
                    if (!caught)
                        sav5.Zukan.SetAllLanguage(species, false);
                    if (caught && species <= Gen5MaxLanguageSpecies && !HasAnyGen5Language(sav5, species))
                    {
                        var lang = ResolveGen5Language(sav5.Language);
                        sav5.Zukan.SetLanguageFlag(species, lang, true);
                    }
                }
                break;

            case SAV6XY or SAV6AO:
                SetGen6SpeciesState((SAV6)save, species, seen, caught, defaultGender);
                break;

            case SAV7SM or SAV7USUM:
                SetGen7SpeciesState((SAV7)save, species, seen, caught, defaultGender);
                break;
        }

        session.MarkDirty();
        return GetEntryDetail(session, species);
    }

    public PokedexEntryDetail ToggleSeen(SaveSession session, ushort species)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        var currentlySeen = save.GetSeen(species);
        return SetSpeciesState(session, species, seen: !currentlySeen, caught: !currentlySeen && save.GetCaught(species));
    }

    public PokedexEntryDetail ToggleCaught(SaveSession session, ushort species)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        var currentlyCaught = save.GetCaught(species);
        return currentlyCaught
            ? SetSpeciesState(session, species, seen: true, caught: false)
            : SetSpeciesState(session, species, seen: true, caught: true);
    }

    public PokedexEntryDetail SetGenderShinyFlags(
        SaveSession session,
        ushort species,
        bool seenMale,
        bool seenFemale,
        bool seenShinyMale = false,
        bool seenShinyFemale = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        var pi = save.Personal.GetFormEntry(species, 0);

        if (save is SAV4 sav4)
        {
            if (pi.OnlyMale || pi.Genderless)
            {
                if (seenMale)
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderNewFlag(species, 0);
                }
                else
                {
                    sav4.Dex.ClearDexEntryAll(species);
                }
            }
            else if (pi.OnlyFemale)
            {
                if (seenFemale)
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderNewFlag(species, 1);
                }
                else
                {
                    sav4.Dex.ClearDexEntryAll(species);
                }
            }
            else
            {
                if (!seenMale && !seenFemale)
                {
                    sav4.Dex.ClearDexEntryAll(species);
                }
                else if (seenMale && seenFemale)
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderFirst(species, 0);
                    sav4.Dex.SetSeenGenderSecond(species, 1);
                }
                else if (seenMale)
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderFirst(species, 0);
                    sav4.Dex.SetSeenGenderSecond(species, 0);
                }
                else
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderFirst(species, 1);
                    sav4.Dex.SetSeenGenderSecond(species, 1);
                }
            }

            session.MarkDirty();
        }
        else if (save is SAV5 sav5)
        {
            var allowMale = !pi.OnlyFemale;
            var allowFemale = !pi.OnlyMale && !pi.Genderless;

            var mNorm = allowMale && seenMale;
            var fNorm = allowFemale && seenFemale;
            var mShiny = allowMale && seenShinyMale;
            var fShiny = allowFemale && seenShinyFemale;

            var any = mNorm || fNorm || mShiny || fShiny;
            if (!any)
            {
                ClearGen5Entry(sav5, species);
            }
            else
            {
                if (allowMale)
                {
                    sav5.Zukan.SetSeen(species, 0, false, mNorm);
                    sav5.Zukan.SetSeen(species, 0, true, mShiny);
                }
                if (allowFemale)
                {
                    sav5.Zukan.SetSeen(species, 1, false, fNorm);
                    sav5.Zukan.SetSeen(species, 1, true, fShiny);
                }

                RefreshGen5Display(sav5.Zukan, species);
            }

            session.MarkDirty();
        }
        else if (save is SAV6XY or SAV6AO)
        {
            SetGen6GenderShinyFlags((SAV6)save, species, pi, seenMale, seenFemale, seenShinyMale, seenShinyFemale);
            session.MarkDirty();
        }
        else if (save is SAV7SM or SAV7USUM)
        {
            SetGen7GenderShinyFlags((SAV7)save, species, pi, seenMale, seenFemale, seenShinyMale, seenShinyFemale);
            session.MarkDirty();
        }

        return GetEntryDetail(session, species);
    }

    public PokedexEntryDetail SetFormSeen(
        SaveSession session,
        ushort species,
        byte formIndex,
        bool seenNormal,
        bool seenShiny = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        if (save is SAV4 sav4)
        {
            var existing = sav4.Dex.GetForms(species);
            if (existing.Length > 0 && formIndex < existing.Length)
            {
                var seenSet = new List<byte>(existing.Length);
                foreach (var f in existing)
                {
                    if (f != Zukan4.FORM_NONE && !seenSet.Contains(f))
                    {
                        seenSet.Add(f);
                    }
                }

                if (seenNormal)
                {
                    if (!seenSet.Contains(formIndex))
                    {
                        seenSet.Add(formIndex);
                    }
                }
                else
                {
                    seenSet.Remove(formIndex);
                }

                var buffer = new byte[existing.Length];
                Array.Fill(buffer, Zukan4.FORM_NONE);
                for (var i = 0; i < seenSet.Count && i < buffer.Length; i++)
                {
                    buffer[i] = seenSet[i];
                }

                sav4.Dex.SetForms(species, buffer);
                if (seenNormal && !sav4.Dex.GetSeen(species))
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderNewFlag(species, GetDefaultGender(sav4, species));
                }

                session.MarkDirty();
            }
        }
        else if (save is SAV5 sav5)
        {
            var (baseIdx, count) = sav5.Zukan.GetFormIndex(species);
            if (count > 0 && formIndex < count)
            {
                var absIdx = baseIdx + formIndex;
                sav5.Zukan.SetFormSeen(absIdx, isShiny: false, seenNormal);
                sav5.Zukan.SetFormSeen(absIdx, isShiny: true, seenShiny);

                RefreshGen5FormDisplay(sav5.Zukan, baseIdx, count);

                if ((seenNormal || seenShiny) && !sav5.Zukan.GetSeen(species))
                {
                    var defaultGender = GetDefaultGender(sav5, species);
                    sav5.Zukan.SetSeen(species, defaultGender, isShiny: !seenNormal && seenShiny, true);
                    if (!sav5.Zukan.GetDisplayedAny(species))
                    {
                        sav5.Zukan.SetDisplayed(species, defaultGender, isShiny: !seenNormal && seenShiny, true);
                    }
                }

                session.MarkDirty();
            }
        }
        else if (save is SAV6XY or SAV6AO)
        {
            if (SetGen6FormSeen((SAV6)save, species, formIndex, seenNormal, seenShiny))
                session.MarkDirty();
        }
        else if (save is SAV7SM or SAV7USUM)
        {
            if (SetGen7FormSeen((SAV7)save, species, formIndex, seenNormal, seenShiny))
                session.MarkDirty();
        }

        return GetEntryDetail(session, species);
    }

    public PokedexEntryDetail SetAllFormsSeen(
        SaveSession session,
        ushort species,
        bool seen,
        bool includeShiny = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        if (save is SAV4 sav4)
        {
            var existing = sav4.Dex.GetForms(species);
            if (existing.Length > 0)
            {
                var buffer = new byte[existing.Length];
                if (seen)
                {
                    for (byte i = 0; i < buffer.Length; i++)
                    {
                        buffer[i] = i;
                    }
                }
                else
                {
                    Array.Fill(buffer, Zukan4.FORM_NONE);
                }

                sav4.Dex.SetForms(species, buffer);
                if (seen && !sav4.Dex.GetSeen(species))
                {
                    sav4.Dex.SetSeen(species, true);
                    sav4.Dex.SetSeenGenderNewFlag(species, GetDefaultGender(sav4, species));
                }

                session.MarkDirty();
            }
        }
        else if (save is SAV5 sav5)
        {
            var (baseIdx, count) = sav5.Zukan.GetFormIndex(species);
            if (count > 0)
            {
                for (var f = 0; f < count; f++)
                {
                    sav5.Zukan.SetFormSeen(baseIdx + f, isShiny: false, seen);
                    sav5.Zukan.SetFormSeen(baseIdx + f, isShiny: true, seen && includeShiny);
                }

                RefreshGen5FormDisplay(sav5.Zukan, baseIdx, count);

                if (seen && !sav5.Zukan.GetSeen(species))
                {
                    var defaultGender = GetDefaultGender(sav5, species);
                    sav5.Zukan.SetSeen(species, defaultGender, isShiny: false, true);
                    if (!sav5.Zukan.GetDisplayedAny(species))
                    {
                        sav5.Zukan.SetDisplayed(species, defaultGender, isShiny: false, true);
                    }
                }

                session.MarkDirty();
            }
        }
        else if (save is SAV6XY or SAV6AO)
        {
            if (SetGen6AllFormsSeen((SAV6)save, species, seen, includeShiny))
                session.MarkDirty();
        }
        else if (save is SAV7SM or SAV7USUM)
        {
            if (SetGen7AllFormsSeen((SAV7)save, species, seen, includeShiny))
                session.MarkDirty();
        }

        return GetEntryDetail(session, species);
    }

    public PokedexEntryDetail SetLanguageFlag(
        SaveSession session,
        ushort species,
        int bitIndex,
        LanguageID languageId,
        bool value)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        ValidateSpecies(save, species);

        if (save is SAV4 sav4 && sav4.Dex.HasLanguage(species) && bitIndex is >= 0 and <= 5)
        {
            sav4.Dex.SetLanguageBitIndex(species, bitIndex, value);
            session.MarkDirty();
        }
        else if (save is SAV5 sav5 && species <= Gen5MaxLanguageSpecies)
        {
            sav5.Zukan.SetLanguageFlag(species, languageId, value);
            session.MarkDirty();
        }
        else if (save is SAV6XY or SAV6AO && bitIndex is >= 0 and < 7)
        {
            GetZukan6((SAV6)save).SetLanguageFlag(species, bitIndex, value);
            session.MarkDirty();
        }
        else if (save is SAV7SM or SAV7USUM && bitIndex is >= 0 and < 9)
        {
            var zukan = ((SAV7)save).Zukan;
            var flags = zukan.GetLanguageBitflags(species);
            flags[bitIndex] = value;
            zukan.SetLanguageBitflags(species, flags);
            session.MarkDirty();
        }

        return GetEntryDetail(session, species);
    }

    public bool SetNationalDex(SaveSession session, bool unlocked)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;

        switch (save)
        {
            case SAV3 sav3:
                sav3.NationalDex = unlocked;
                session.MarkDirty();
                return sav3.NationalDex;

            case SAV4 sav4:
                sav4.NationalDex = unlocked;
                session.MarkDirty();
                return sav4.NationalDex;

            case SAV5 sav5:
                sav5.Zukan.IsNationalDexUnlocked = unlocked;
                sav5.Zukan.IsNationalDexMode = unlocked;
                session.MarkDirty();
                return sav5.Zukan.IsNationalDexUnlocked;

            case SAV6XY or SAV6AO:
                var zukan6 = GetZukan6((SAV6)save);
                zukan6.IsNationalDexUnlocked = unlocked;
                zukan6.IsNationalDexMode = unlocked;
                session.MarkDirty();
                return zukan6.IsNationalDexUnlocked;

            default:
                return false;
        }
    }

    public static uint BuildGen3UnownPid(byte form)
    {
        var f = (uint)(form % 28);
        return (f & 0x03u)
            | (((f >> 2) & 0x03u) << 8)
            | (((f >> 4) & 0x03u) << 16)
            | (((f >> 6) & 0x03u) << 24);
    }

    public PokedexEntryDetail SetGen3UnownForm(SaveSession session, byte form)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.SaveFile is SAV3 sav3)
        {
            sav3.SmallBlock.DexPIDUnown = BuildGen3UnownPid(form);
            if (!sav3.GetSeen((ushort)Species.Unown))
            {
                sav3.SetSeen((ushort)Species.Unown, true);
                sav3.MirrorSeenFlags();
            }
            session.MarkDirty();
        }

        return GetEntryDetail(session, (ushort)Species.Unown);
    }

    public PokedexEntryDetail SetSpindaPid(SaveSession session, uint pid)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;

        switch (save)
        {
            case SAV3 sav3:
                sav3.SmallBlock.DexPIDSpinda = pid;
                if (!sav3.GetSeen((ushort)Species.Spinda))
                {
                    sav3.SetSeen((ushort)Species.Spinda, true);
                    sav3.MirrorSeenFlags();
                }
                session.MarkDirty();
                break;

            case SAV4 sav4:
                sav4.Dex.SpindaPID = pid;
                if (!sav4.Dex.GetSeen((ushort)Species.Spinda))
                {
                    sav4.Dex.SetSeen((ushort)Species.Spinda, true);
                    sav4.Dex.SetSeenGenderNewFlag((ushort)Species.Spinda, 0);
                }
                session.MarkDirty();
                break;

            case SAV5 sav5:
                sav5.Zukan.Spinda = pid;
                if (!sav5.Zukan.GetSeen((ushort)Species.Spinda))
                {
                    sav5.Zukan.SetSeen((ushort)Species.Spinda, 0, false, true);
                    if (!sav5.Zukan.GetDisplayedAny((ushort)Species.Spinda))
                    {
                        sav5.Zukan.SetDisplayed((ushort)Species.Spinda, 0, false, true);
                    }
                }
                session.MarkDirty();
                break;

            case SAV6XY or SAV6AO:
                var zukan6 = GetZukan6((SAV6)save);
                zukan6.Spinda = pid;
                if (!zukan6.GetSeen((ushort)Species.Spinda))
                {
                    zukan6.SetSeen((ushort)Species.Spinda, 0, false, true);
                    RefreshGen6Display(zukan6, (ushort)Species.Spinda);
                }
                session.MarkDirty();
                break;
        }

        return GetEntryDetail(session, (ushort)Species.Spinda);
    }

    public PokedexBatchResult MarkSeenAll(SaveSession session, bool includeShiny = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var max = save.MaxSpeciesID;

        switch (save)
        {
            case SAV1 or SAV2:
                for (ushort s = 1; s <= max; s++)
                {
                    save.SetSeen(s, true);
                }
                break;

            case SAV3 sav3:
                for (ushort s = 1; s <= max; s++)
                {
                    sav3.SetSeen(s, true);
                }
                sav3.MirrorSeenFlags();
                break;

            case SAV4 sav4:
                sav4.Dex.SeenAll(includeShiny);
                break;

            case SAV5 sav5:
                sav5.Zukan.SeenAll(includeShiny);
                break;

            case SAV6XY or SAV6AO:
                GetZukan6((SAV6)save).SeenAll(includeShiny);
                break;

            case SAV7SM or SAV7USUM:
                ((SAV7)save).Zukan.SeenAll(includeShiny);
                break;
        }

        session.MarkDirty();
        return BuildBatchResult(save, max);
    }

    public PokedexBatchResult MarkCaughtAll(SaveSession session, bool includeShiny = false, bool allLanguages = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var max = save.MaxSpeciesID;

        switch (save)
        {
            case SAV1 or SAV2:
                for (ushort s = 1; s <= max; s++)
                {
                    save.SetSeen(s, true);
                    save.SetCaught(s, true);
                }
                break;

            case SAV3 sav3:
                for (ushort s = 1; s <= max; s++)
                {
                    sav3.SetSeen(s, true);
                    sav3.SetCaught(s, true);
                }
                sav3.MirrorSeenFlags();
                break;

            case SAV4 sav4:
                sav4.Dex.CaughtAll(includeShiny);
                if (allLanguages)
                {
                    for (ushort species = 1; species <= max; species++)
                    {
                        if (!sav4.Dex.HasLanguage(species))
                            continue;
                        for (var bit = 0; bit < 6; bit++)
                            sav4.Dex.SetLanguageBitIndex(species, bit, true);
                    }
                }
                break;

            case SAV5 sav5:
                sav5.Zukan.SeenAll(includeShiny);
                sav5.Zukan.CaughtAll(ResolveGen5Language(sav5.Language), allLanguages);
                break;

            case SAV6XY or SAV6AO:
                MarkGen6CaughtAll((SAV6)save, includeShiny, allLanguages);
                break;

            case SAV7SM or SAV7USUM:
                MarkGen7CaughtAll((SAV7)save, includeShiny, allLanguages);
                break;
        }

        session.MarkDirty();
        return BuildBatchResult(save, max);
    }

    public PokedexBatchResult SyncFromOwned(SaveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var max = save.MaxSpeciesID;
        var syncedSpecies = new HashSet<ushort>();

        void Register(PKM pkm)
        {
            if (pkm.Species == 0 || pkm.IsEgg || pkm.Species > max)
            {
                return;
            }

            syncedSpecies.Add(pkm.Species);
            switch (save)
            {
                case SAV1 or SAV2:
                    save.SetSeen(pkm.Species, true);
                    save.SetCaught(pkm.Species, true);
                    break;

                case SAV3 sav3:
                    var firstSeen = !sav3.GetSeen(pkm.Species);
                    sav3.SetSeen(pkm.Species, true);
                    sav3.SetCaught(pkm.Species, true);
                    if (firstSeen && pkm.Species == (ushort)Species.Unown)
                    {
                        sav3.SmallBlock.DexPIDUnown = pkm.PID;
                    }
                    else if (firstSeen && pkm.Species == (ushort)Species.Spinda)
                    {
                        sav3.SmallBlock.DexPIDSpinda = pkm.PID;
                    }
                    break;

                case SAV4 sav4:
                    sav4.Dex.SetDex(pkm);
                    break;

                case SAV5 sav5:
                    sav5.Zukan.SetDex(pkm);
                    RefreshGen5Display(sav5.Zukan, pkm.Species);
                    var (start, count) = sav5.Zukan.GetFormIndex(pkm.Species);
                    if (pkm.Form < count)
                    {
                        sav5.Zukan.SetFormSeen(start + pkm.Form, pkm.IsShiny);
                        RefreshGen5FormDisplay(sav5.Zukan, start, count);
                    }
                    break;

                case SAV6XY or SAV6AO:
                    SyncGen6Owned((SAV6)save, pkm);
                    break;

                case SAV7SM or SAV7USUM:
                    SyncGen7Owned((SAV7)save, pkm);
                    break;
            }
        }

        for (var i = 0; i < session.PartyCount; i++)
        {
            Register(session.GetPartySlot(i));
        }

        for (var b = 0; b < session.BoxCount; b++)
        {
            for (var s = 0; s < session.BoxSlotCount; s++)
            {
                Register(session.GetBoxSlot(b, s));
            }
        }

        if (save is SAV3 s3)
        {
            s3.MirrorSeenFlags();
        }

        if (syncedSpecies.Count > 0)
        {
            session.MarkDirty();
        }

        return BuildBatchResult(save, syncedSpecies.Count);
    }

    public PokedexBatchResult ClearAll(SaveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var max = save.MaxSpeciesID;

        switch (save)
        {
            case SAV1 or SAV2:
                for (ushort s = 1; s <= max; s++)
                {
                    save.SetCaught(s, false);
                    save.SetSeen(s, false);
                }
                break;

            case SAV3 sav3:
                for (ushort s = 1; s <= max; s++)
                {
                    sav3.SetCaught(s, false);
                    sav3.SetSeen(s, false);
                }
                sav3.SmallBlock.DexPIDUnown = 0;
                sav3.SmallBlock.DexPIDSpinda = 0;
                sav3.MirrorSeenFlags();
                break;

            case SAV4 sav4:
                sav4.Dex.CaughtNone();
                sav4.Dex.SeenNone();
                sav4.Dex.ClearUnownForms();
                sav4.Dex.SpindaPID = 0;
                break;

            case SAV5 sav5:
                // Avoid Zukan5.Reset() which clears IsNationalDexUnlocked.
                sav5.Zukan.CaughtNone();
                sav5.Zukan.SeenNone();
                for (ushort species = 1; species <= max; species++)
                    sav5.Zukan.ClearDisplayed(species);
                sav5.Zukan.ClearFormSeen();
                sav5.Zukan.Spinda = 0;
                break;

            case SAV6XY or SAV6AO:
                ClearGen6All((SAV6)save, max);
                break;

            case SAV7SM or SAV7USUM:
                ClearGen7All((SAV7)save, max);
                break;
        }

        session.MarkDirty();
        return BuildBatchResult(save, max);
    }

    private static void ClearGen5Entry(SAV5 save, ushort species)
    {
        var dex = save.Zukan;
        dex.SetCaught(species, false);
        dex.ClearSeen(species);
        dex.ClearDisplayed(species);
        dex.SetAllLanguage(species, false);
        if (species == (ushort)Species.Spinda)
            dex.Spinda = 0;

        var (start, count) = dex.GetFormIndex(species);
        for (var index = start; index < start + count; index++)
        {
            dex.SetFormSeen(index, false, false);
            dex.SetFormSeen(index, true, false);
            dex.SetFormDisplayed(index, false, false);
            dex.SetFormDisplayed(index, true, false);
        }
    }

    private static void RefreshGen5Display(Zukan5 dex, ushort species)
    {
        var firstSeen = -1;
        for (var region = 0; region < 4; region++)
        {
            if (!dex.GetSeen(species, region))
                dex.SetDisplayed(species, region, false);
            else if (firstSeen == -1)
                firstSeen = region;
        }
        if (firstSeen >= 0 && !dex.GetDisplayedAny(species))
            dex.SetDisplayed(species, firstSeen);
    }

    private static void RefreshGen5FormDisplay(Zukan5 dex, int start, int count)
    {
        var firstSeen = -1;
        var firstSeenShiny = false;
        var hasDisplayed = false;
        for (var index = start; index < start + count; index++)
        {
            for (var region = 0; region < 2; region++)
            {
                var shiny = region == 1;
                if (!dex.GetFormSeen(index, shiny))
                {
                    dex.SetFormDisplayed(index, shiny, false);
                    continue;
                }
                hasDisplayed |= dex.GetFormFlag(index, region + 2);
                if (firstSeen == -1)
                {
                    firstSeen = index;
                    firstSeenShiny = shiny;
                }
            }
        }
        if (!hasDisplayed && firstSeen >= 0)
            dex.SetFormDisplayed(firstSeen, firstSeenShiny);
    }

    private static PokedexBatchResult BuildBatchResult(SaveFile save, int affectedCount) =>
        new(affectedCount, save.SeenCount, save.CaughtCount, save.MaxSpeciesID);

    private static bool GetNationalDexUnlocked(SaveFile save) => save switch
    {
        SAV3 sav3 => sav3.NationalDex,
        SAV4 sav4 => sav4.NationalDex,
        SAV5 sav5 => sav5.Zukan.IsNationalDexUnlocked,
        SAV6XY or SAV6AO => GetZukan6((SAV6)save).IsNationalDexUnlocked,
        _ => false,
    };

    private static byte GetDefaultGender(SaveFile save, ushort species)
    {
        var pi = save.Personal.GetFormEntry(species, 0);
        return pi.OnlyFemale ? (byte)1 : (byte)0;
    }

    private static (int FormCount, int SeenFormCount) GetFormCounts(SaveFile save, ushort species)
    {
        if (save is SAV4 sav4)
        {
            var forms = sav4.Dex.GetForms(species);
            if (forms.Length == 0)
            {
                return (0, 0);
            }

            var seen = 0;
            foreach (var f in forms)
            {
                if (f != Zukan4.FORM_NONE)
                {
                    seen++;
                }
            }
            return (forms.Length, seen);
        }

        if (save is SAV5 sav5)
        {
            var (idx, count) = sav5.Zukan.GetFormIndex(species);
            if (count == 0)
            {
                return (0, 0);
            }

            var seen = 0;
            for (var f = 0; f < count; f++)
            {
                if (sav5.Zukan.GetFormSeen(idx + f, false) || sav5.Zukan.GetFormSeen(idx + f, true))
                {
                    seen++;
                }
            }
            return (count, seen);
        }

        if (save is SAV6XY or SAV6AO)
            return GetGen6FormCounts((SAV6)save, species);

        if (save is SAV7SM or SAV7USUM)
            return GetGen7FormCounts((SAV7)save, species);

        return (0, 0);
    }

    private static (bool SeenMale, bool SeenFemale) ReadZukan4GenderFlags(SAV4 sav4, ushort species, IPersonalInfo pi)
    {
        if (!sav4.Dex.GetSeen(species))
        {
            return (false, false);
        }

        if (pi.Genderless || pi.OnlyMale)
        {
            return (true, false);
        }

        if (pi.OnlyFemale)
        {
            return (false, true);
        }

        if (sav4.Dex.GetSeenSingleGender(species))
        {
            var first = sav4.Dex.GetSeenGenderFirst(species);
            return first == 1 ? (false, true) : (true, false);
        }

        return (true, true);
    }

    private static IReadOnlyList<PokedexFormFlag> ReadZukan4Forms(SAV4 sav4, ushort species)
    {
        var raw = sav4.Dex.GetForms(species);
        if (raw.Length == 0)
        {
            return [];
        }

        var names = Zukan4.GetFormNames4Dex(species);
        var seenSet = new HashSet<byte>();
        foreach (var f in raw)
        {
            if (f != Zukan4.FORM_NONE)
            {
                seenSet.Add(f);
            }
        }

        var list = new List<PokedexFormFlag>(raw.Length);
        for (byte i = 0; i < raw.Length; i++)
        {
            var label = i < names.Length && !string.IsNullOrWhiteSpace(names[i]) ? names[i] : $"Form {i}";
            list.Add(new PokedexFormFlag(i, label, seenSet.Contains(i), SeenShiny: false));
        }
        return list;
    }

    private static IReadOnlyList<PokedexLanguageFlag> ReadZukan4Languages(SAV4 sav4, ushort species)
    {
        var list = new List<PokedexLanguageFlag>(Gen4Languages.Length);
        foreach (var (bit, lid, code, name) in Gen4Languages)
        {
            list.Add(new PokedexLanguageFlag(bit, lid, code, name, sav4.Dex.GetLanguageBitIndex(species, bit)));
        }
        return list;
    }

    private static (bool SeenMale, bool SeenFemale, bool SeenShinyMale, bool SeenShinyFemale) ReadZukan5GenderShinyFlags(
        SAV5 sav5,
        ushort species,
        IPersonalInfo pi)
    {
        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;

        return (
            allowMale && sav5.Zukan.GetSeen(species, 0, false),
            allowFemale && sav5.Zukan.GetSeen(species, 1, false),
            allowMale && sav5.Zukan.GetSeen(species, 0, true),
            allowFemale && sav5.Zukan.GetSeen(species, 1, true));
    }

    private static IReadOnlyList<PokedexFormFlag> ReadZukan5Forms(SAV5 sav5, ushort species)
    {
        var (baseIdx, count) = sav5.Zukan.GetFormIndex(species);
        if (count == 0)
        {
            return [];
        }

        var names = FormConverter.GetFormList(species, GameInfo.Strings.types, GameInfo.Strings.forms, EntityContext.Gen5);
        var list = new List<PokedexFormFlag>(count);
        for (byte f = 0; f < count; f++)
        {
            var label = f < names.Length && !string.IsNullOrWhiteSpace(names[f]) ? names[f] : $"Form {f}";
            list.Add(new PokedexFormFlag(
                f,
                label,
                sav5.Zukan.GetFormSeen(baseIdx + f, isShiny: false),
                sav5.Zukan.GetFormSeen(baseIdx + f, isShiny: true)));
        }
        return list;
    }

    private static IReadOnlyList<PokedexLanguageFlag> ReadZukan5Languages(SAV5 sav5, ushort species)
    {
        var list = new List<PokedexLanguageFlag>(Gen5Languages.Length);
        foreach (var (bit, lid, code, name) in Gen5Languages)
        {
            list.Add(new PokedexLanguageFlag(bit, lid, code, name, sav5.Zukan.GetLanguageFlag(species, lid)));
        }
        return list;
    }

    private static bool HasAnyGen5Language(SAV5 sav5, ushort species)
    {
        foreach (var (_, lid, _, _) in Gen5Languages)
        {
            if (sav5.Zukan.GetLanguageFlag(species, lid))
            {
                return true;
            }
        }
        return false;
    }

    private static LanguageID ResolveGen5Language(int saveLang) => (LanguageID)saveLang switch
    {
        LanguageID.Japanese or LanguageID.English or LanguageID.French or LanguageID.Italian
            or LanguageID.German or LanguageID.Spanish or LanguageID.Korean => (LanguageID)saveLang,
        _ => LanguageID.English,
    };

    private static void ValidateSpecies(SaveFile save, ushort species)
    {
        if (species == 0 || species > save.MaxSpeciesID)
        {
            throw new ArgumentOutOfRangeException(
                nameof(species),
                $"Species #{species} is outside the valid range 1..{save.MaxSpeciesID} for this save.");
        }
    }
}
