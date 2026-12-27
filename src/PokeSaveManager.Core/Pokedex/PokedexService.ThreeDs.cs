using PKHeX.Core;

namespace PokeSaveManager.Core.Pokedex;

public sealed partial class PokedexService
{
    private static readonly (int BitIndex, LanguageID LanguageId, string Code, string Name)[] Gen6Languages =
    [
        (0, LanguageID.Japanese, "JPN", "Japanese"),
        (1, LanguageID.English, "ENG", "English"),
        (2, LanguageID.French, "FRE", "French"),
        (3, LanguageID.Italian, "ITA", "Italian"),
        (4, LanguageID.German, "GER", "German"),
        (5, LanguageID.Spanish, "SPA", "Spanish"),
        (6, LanguageID.Korean, "KOR", "Korean"),
    ];

    private static readonly (int BitIndex, LanguageID LanguageId, string Code, string Name)[] Gen7Languages =
    [
        (0, LanguageID.Japanese, "JPN", "Japanese"),
        (1, LanguageID.English, "ENG", "English"),
        (2, LanguageID.French, "FRE", "French"),
        (3, LanguageID.Italian, "ITA", "Italian"),
        (4, LanguageID.German, "GER", "German"),
        (5, LanguageID.Spanish, "SPA", "Spanish"),
        (6, LanguageID.Korean, "KOR", "Korean"),
        (7, LanguageID.ChineseS, "CHS", "Chinese (S)"),
        (8, LanguageID.ChineseT, "CHT", "Chinese (T)"),
    ];

    private static Zukan6 GetZukan6(SAV6 save) => save switch
    {
        SAV6XY xy => xy.Zukan,
        SAV6AO ao => ao.Zukan,
        _ => throw new NotSupportedException("Unsupported Gen 6 save format."),
    };

    private static void SetGen6SpeciesState(SAV6 save, ushort species, bool seen, bool caught, byte defaultGender)
    {
        if (!seen)
        {
            ClearGen6Entry(save, species);
            return;
        }

        var dex = GetZukan6(save);
        if (!dex.GetSeen(species))
        {
            dex.SetSeen(species, defaultGender, isShiny: false, value: true);
        }

        RefreshGen6Display(dex, species);
        dex.SetCaught(species, caught);
        if (!caught)
        {
            dex.SetAllLanguage(species, false);
        }
        else if (!HasAnyGen6Language(save, species))
        {
            dex.SetLanguageFlag(species, ResolveGen6LanguageBit(save.Language), true);
        }
    }

    private static void SetGen6GenderShinyFlags(
        SAV6 save,
        ushort species,
        IPersonalInfo pi,
        bool seenMale,
        bool seenFemale,
        bool seenShinyMale,
        bool seenShinyFemale)
    {
        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;

        var mNorm = allowMale && seenMale;
        var fNorm = allowFemale && seenFemale;
        var mShiny = allowMale && seenShinyMale;
        var fShiny = allowFemale && seenShinyFemale;

        if (!(mNorm || fNorm || mShiny || fShiny))
        {
            ClearGen6Entry(save, species);
            return;
        }

        var dex = GetZukan6(save);
        if (allowMale)
        {
            dex.SetSeen(species, 0, false, mNorm);
            dex.SetSeen(species, 0, true, mShiny);
        }

        if (allowFemale)
        {
            dex.SetSeen(species, 1, false, fNorm);
            dex.SetSeen(species, 1, true, fShiny);
        }

        RefreshGen6Display(dex, species);
    }

    private static bool SetGen6FormSeen(SAV6 save, ushort species, byte formIndex, bool seenNormal, bool seenShiny)
    {
        var dex = GetZukan6(save);
        var (baseIdx, count) = dex.GetFormIndex(species);
        if (count == 0 || formIndex >= count)
        {
            return false;
        }

        var absIdx = baseIdx + formIndex;
        dex.SetFormSeen(absIdx, isShiny: false, seenNormal);
        dex.SetFormSeen(absIdx, isShiny: true, seenShiny);
        RefreshGen6FormDisplay(dex, baseIdx, count);

        if ((seenNormal || seenShiny) && !dex.GetSeen(species))
        {
            var defaultGender = GetDefaultGender(save, species);
            dex.SetSeen(species, defaultGender, isShiny: !seenNormal && seenShiny, true);
            RefreshGen6Display(dex, species);
        }

        return true;
    }

    private static bool SetGen6AllFormsSeen(SAV6 save, ushort species, bool seen, bool includeShiny)
    {
        var dex = GetZukan6(save);
        var (baseIdx, count) = dex.GetFormIndex(species);
        if (count == 0)
        {
            return false;
        }

        for (var f = 0; f < count; f++)
        {
            dex.SetFormSeen(baseIdx + f, isShiny: false, seen);
            dex.SetFormSeen(baseIdx + f, isShiny: true, seen && includeShiny);
        }

        RefreshGen6FormDisplay(dex, baseIdx, count);

        if (seen && !dex.GetSeen(species))
        {
            var defaultGender = GetDefaultGender(save, species);
            dex.SetSeen(species, defaultGender, isShiny: false, true);
            RefreshGen6Display(dex, species);
        }

        return true;
    }

    private static void MarkGen6CaughtAll(SAV6 save, bool includeShiny, bool allLanguages)
    {
        var dex = GetZukan6(save);
        dex.SeenAll(includeShiny);
        var saveLang = ResolveGen5Language(save.Language);
        dex.CaughtAll(saveLang, allLanguages);
        if (allLanguages)
        {
            for (ushort s = 1; s <= save.MaxSpeciesID; s++)
            {
                dex.SetAllLanguage(s, true);
            }
        }
        else if (saveLang == LanguageID.Korean)
        {
            for (ushort s = 1; s <= save.MaxSpeciesID; s++)
            {
                dex.SetLanguageFlag(s, 6, true);
            }
        }
    }

    private static void SyncGen6Owned(SAV6 save, PKM pkm)
    {
        var dex = GetZukan6(save);
        dex.SetDex(pkm);
        RefreshGen6Display(dex, pkm.Species);
        var (start, count) = dex.GetFormIndex(pkm.Species);
        if (pkm.Form < count)
        {
            dex.SetFormSeen(start + pkm.Form, pkm.IsShiny, true);
            RefreshGen6FormDisplay(dex, start, count);
        }
    }

    private static void ClearGen6All(SAV6 save, ushort max)
    {
        var dex = GetZukan6(save);
        dex.CaughtNone();
        dex.SeenNone();
        for (ushort species = 1; species <= max; species++)
        {
            dex.ClearDisplayed(species);
            dex.SetAllLanguage(species, false);
        }

        dex.ClearFormSeen();
        dex.Spinda = 0;
    }

    private static void ClearGen6Entry(SAV6 save, ushort species)
    {
        var dex = GetZukan6(save);
        dex.SetCaught(species, false);
        dex.ClearSeen(species);
        dex.ClearDisplayed(species);
        dex.SetAllLanguage(species, false);
        if (species == (ushort)Species.Spinda)
        {
            dex.Spinda = 0;
        }

        var (start, count) = dex.GetFormIndex(species);
        for (var index = start; index < start + count; index++)
        {
            dex.SetFormSeen(index, false, false);
            dex.SetFormSeen(index, true, false);
            dex.SetFormDisplayed(index, false, false);
            dex.SetFormDisplayed(index, true, false);
        }
    }

    private static void RefreshGen6Display(Zukan6 dex, ushort species)
    {
        var firstSeen = -1;
        for (var region = 0; region < 4; region++)
        {
            if (!dex.GetSeen(species, region))
            {
                dex.SetDisplayed(species, region, false);
            }
            else if (firstSeen == -1)
            {
                firstSeen = region;
            }
        }

        if (firstSeen >= 0 && !dex.GetDisplayedAny(species))
        {
            dex.SetDisplayed(species, firstSeen, true);
        }
    }

    private static void RefreshGen6FormDisplay(Zukan6 dex, int start, int count)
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
        {
            dex.SetFormDisplayed(firstSeen, firstSeenShiny, true);
        }
    }

    private static (int FormCount, int SeenFormCount) GetGen6FormCounts(SAV6 save, ushort species)
    {
        var dex = GetZukan6(save);
        var (idx, count) = dex.GetFormIndex(species);
        if (count == 0)
        {
            return (0, 0);
        }

        var seen = 0;
        for (var f = 0; f < count; f++)
        {
            if (dex.GetFormSeen(idx + f, false) || dex.GetFormSeen(idx + f, true))
            {
                seen++;
            }
        }

        return (count, seen);
    }

    private static (bool SeenMale, bool SeenFemale, bool SeenShinyMale, bool SeenShinyFemale) ReadZukan6GenderShinyFlags(
        SAV6 save,
        ushort species,
        IPersonalInfo pi)
    {
        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;
        var dex = GetZukan6(save);

        return (
            allowMale && dex.GetSeen(species, 0, false),
            allowFemale && dex.GetSeen(species, 1, false),
            allowMale && dex.GetSeen(species, 0, true),
            allowFemale && dex.GetSeen(species, 1, true));
    }

    private static IReadOnlyList<PokedexFormFlag> ReadZukan6Forms(SAV6 save, ushort species)
    {
        var dex = GetZukan6(save);
        var (baseIdx, count) = dex.GetFormIndex(species);
        if (count == 0)
        {
            return [];
        }

        var names = FormConverter.GetFormList(species, GameInfo.Strings.types, GameInfo.Strings.forms, EntityContext.Gen6);
        var list = new List<PokedexFormFlag>(count);
        for (byte f = 0; f < count; f++)
        {
            var label = f < names.Length && !string.IsNullOrWhiteSpace(names[f]) ? names[f] : $"Form {f}";
            list.Add(new PokedexFormFlag(
                f,
                label,
                dex.GetFormSeen(baseIdx + f, isShiny: false),
                dex.GetFormSeen(baseIdx + f, isShiny: true)));
        }

        return list;
    }

    private static IReadOnlyList<PokedexLanguageFlag> ReadZukan6Languages(SAV6 save, ushort species)
    {
        var dex = GetZukan6(save);
        var list = new List<PokedexLanguageFlag>(Gen6Languages.Length);
        foreach (var (bit, lid, code, name) in Gen6Languages)
        {
            list.Add(new PokedexLanguageFlag(bit, lid, code, name, dex.GetLanguageFlag(species, bit)));
        }

        return list;
    }

    private static bool HasAnyGen6Language(SAV6 save, ushort species)
    {
        var dex = GetZukan6(save);
        for (var bit = 0; bit < Gen6Languages.Length; bit++)
        {
            if (dex.GetLanguageFlag(species, bit))
            {
                return true;
            }
        }

        return false;
    }

    private static int ResolveGen6LanguageBit(int saveLang) => (LanguageID)saveLang switch
    {
        LanguageID.Japanese => 0,
        LanguageID.English => 1,
        LanguageID.French => 2,
        LanguageID.Italian => 3,
        LanguageID.German => 4,
        LanguageID.Spanish => 5,
        LanguageID.Korean => 6,
        _ => 1,
    };

    private static void SetGen7SpeciesState(SAV7 save, ushort species, bool seen, bool caught, byte defaultGender)
    {
        if (!seen)
        {
            ClearGen7Entry(save, species);
            return;
        }

        var dex = save.Zukan;
        var baseEntry = dex.GetEntryIndex(species, 0);
        if (baseEntry >= 0 && !dex.GetSeen(species))
        {
            dex.SetSeen((ushort)(baseEntry + 1), defaultGender, true);
            RefreshGen7Display(dex, baseEntry);
        }

        dex.SetCaught(species, caught);
        if (!caught)
        {
            dex.ToggleLanguageFlagsSingle(species, false);
        }
        else if (!HasAnyGen7Language(save, species))
        {
            var flags = dex.GetLanguageBitflags(species);
            flags[ResolveGen7LanguageBit(save.Language)] = true;
            dex.SetLanguageBitflags(species, flags);
        }
    }

    private static void SetGen7GenderShinyFlags(
        SAV7 save,
        ushort species,
        IPersonalInfo pi,
        bool seenMale,
        bool seenFemale,
        bool seenShinyMale,
        bool seenShinyFemale)
    {
        var dex = save.Zukan;
        var baseEntry = dex.GetEntryIndex(species, 0);
        if (baseEntry < 0)
        {
            return;
        }

        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;

        var mNorm = allowMale && seenMale;
        var fNorm = allowFemale && seenFemale;
        var mShiny = allowMale && seenShinyMale;
        var fShiny = allowFemale && seenShinyFemale;

        if (!(mNorm || fNorm || mShiny || fShiny))
        {
            ClearGen7Entry(save, species);
            return;
        }

        var seenBit = (ushort)(baseEntry + 1);
        dex.SetSeen(seenBit, 0, mNorm);
        dex.SetSeen(seenBit, 1, fNorm);
        dex.SetSeen(seenBit, 2, mShiny);
        dex.SetSeen(seenBit, 3, fShiny);
        RefreshGen7Display(dex, baseEntry);
    }

    private static bool SetGen7FormSeen(SAV7 save, ushort species, byte formIndex, bool seenNormal, bool seenShiny)
    {
        var entries = GetGen7FormEntries(save, species);
        var match = entries.FirstOrDefault(e => e.Form == formIndex);
        if (match.EntryIndex < 0 && entries.All(e => e.Form != formIndex))
        {
            return false;
        }

        ApplyGen7FormFlags(save, species, match.Form, match.EntryIndex, seenNormal, seenShiny);

        if ((seenNormal || seenShiny) && !save.Zukan.GetSeen(species))
        {
            var baseEntry = save.Zukan.GetEntryIndex(species, 0);
            if (baseEntry >= 0)
            {
                var region = GetDefaultGender(save, species) + (!seenNormal && seenShiny ? 2 : 0);
                save.Zukan.SetSeen((ushort)(baseEntry + 1), region, true);
                RefreshGen7Display(save.Zukan, baseEntry);
            }
        }

        return true;
    }

    private static bool SetGen7AllFormsSeen(SAV7 save, ushort species, bool seen, bool includeShiny)
    {
        var entries = GetGen7FormEntries(save, species);
        if (entries.Count == 0)
        {
            return false;
        }

        foreach (var (form, entryIndex) in entries)
        {
            ApplyGen7FormFlags(save, species, form, entryIndex, seen, seen && includeShiny);
        }

        if (seen && !save.Zukan.GetSeen(species))
        {
            var baseEntry = save.Zukan.GetEntryIndex(species, 0);
            if (baseEntry >= 0)
            {
                save.Zukan.SetSeen((ushort)(baseEntry + 1), GetDefaultGender(save, species), true);
                RefreshGen7Display(save.Zukan, baseEntry);
            }
        }

        return true;
    }

    private static void ApplyGen7FormFlags(
        SAV7 save,
        ushort species,
        byte form,
        int entryIndex,
        bool seenNormal,
        bool seenShiny)
    {
        var pi = save.Personal.GetFormEntry(species, form);
        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;
        var seenBit = (ushort)(entryIndex + 1);
        var dex = save.Zukan;

        dex.SetSeen(seenBit, 0, allowMale && seenNormal);
        dex.SetSeen(seenBit, 1, allowFemale && seenNormal);
        dex.SetSeen(seenBit, 2, allowMale && seenShiny);
        dex.SetSeen(seenBit, 3, allowFemale && seenShiny);
        RefreshGen7Display(dex, entryIndex);
    }

    private static void MarkGen7CaughtAll(SAV7 save, bool includeShiny, bool allLanguages)
    {
        var dex = save.Zukan;
        dex.SeenAll(includeShiny);
        dex.CaughtAll(includeShiny);
        if (allLanguages)
        {
            dex.ToggleLanguageFlagsAll(true);
        }
    }

    private static void SyncGen7Owned(SAV7 save, PKM pkm)
    {
        var dex = save.Zukan;
        dex.SetDex(pkm);
        var entryIndex = dex.GetEntryIndex(pkm.Species, pkm.Form);
        if (entryIndex >= 0)
        {
            var gender = pkm.Gender == 1 ? 1 : 0;
            var region = gender + (pkm.IsShiny ? 2 : 0);
            dex.SetSeen((ushort)(entryIndex + 1), region, true);
            RefreshGen7Display(dex, entryIndex);
        }
    }

    private static void ClearGen7All(SAV7 save, ushort max)
    {
        var dex = save.Zukan;
        dex.CaughtNone();
        dex.SeenNone();
        dex.ToggleLanguageFlagsAll(false);
        for (ushort species = 1; species <= max; species++)
        {
            ClearGen7Entry(save, species);
        }
    }

    private static void ClearGen7Entry(SAV7 save, ushort species)
    {
        var dex = save.Zukan;
        dex.ClearDexEntryAll(species);
        dex.ToggleLanguageFlagsSingle(species, false);
        var baseEntry = dex.GetEntryIndex(species, 0);
        if (baseEntry >= 0)
        {
            ClearGen7EntryIndex(dex, baseEntry);
        }

        foreach (var entryIndex in dex.GetAllFormEntries(species))
        {
            if (entryIndex >= 0)
            {
                ClearGen7EntryIndex(dex, entryIndex);
            }
        }
    }

    private static void ClearGen7EntryIndex(Zukan7 dex, int entryIndex)
    {
        var seenBit = (ushort)(entryIndex + 1);
        for (var region = 0; region < 4; region++)
        {
            dex.SetSeen(seenBit, region, false);
            dex.SetDisplayed(entryIndex, region, false);
        }
    }

    private static void RefreshGen7Display(Zukan7 dex, int entryIndex)
    {
        var seenBit = (ushort)(entryIndex + 1);
        var firstSeen = -1;
        var hasDisplayed = false;
        for (var region = 0; region < 4; region++)
        {
            if (!dex.GetSeen(seenBit, region))
            {
                dex.SetDisplayed(entryIndex, region, false);
            }
            else
            {
                hasDisplayed |= dex.GetDisplayed(entryIndex, region);
                if (firstSeen == -1)
                {
                    firstSeen = region;
                }
            }
        }

        if (!hasDisplayed && firstSeen >= 0)
        {
            dex.SetDisplayed(entryIndex, firstSeen, true);
        }
    }

    private static List<(byte Form, int EntryIndex)> GetGen7FormEntries(SAV7 save, ushort species)
    {
        var formCount = save.Personal[species].FormCount;
        if (formCount <= 1 || !save.Zukan.GetAllFormEntries(species).Any())
        {
            return [];
        }

        var seenEntries = new HashSet<int>();
        var result = new List<(byte Form, int EntryIndex)>(formCount);
        for (byte f = 0; f < formCount; f++)
        {
            var idx = save.Zukan.GetEntryIndex(species, f);
            if (idx >= 0 && seenEntries.Add(idx))
            {
                result.Add((f, idx));
            }
        }

        return result.Count > 1 ? result : [];
    }

    private static (int FormCount, int SeenFormCount) GetGen7FormCounts(SAV7 save, ushort species)
    {
        var entries = GetGen7FormEntries(save, species);
        if (entries.Count == 0)
        {
            return (0, 0);
        }

        var dex = save.Zukan;
        var seen = 0;
        foreach (var (_, entryIndex) in entries)
        {
            var seenBit = (ushort)(entryIndex + 1);
            if (dex.GetSeen(seenBit, 0) || dex.GetSeen(seenBit, 1) ||
                dex.GetSeen(seenBit, 2) || dex.GetSeen(seenBit, 3))
            {
                seen++;
            }
        }

        return (entries.Count, seen);
    }

    private static (bool SeenMale, bool SeenFemale, bool SeenShinyMale, bool SeenShinyFemale) ReadZukan7GenderShinyFlags(
        SAV7 save,
        ushort species,
        IPersonalInfo pi)
    {
        var entryIndex = save.Zukan.GetEntryIndex(species, 0);
        if (entryIndex < 0)
        {
            return (false, false, false, false);
        }

        var allowMale = !pi.OnlyFemale;
        var allowFemale = !pi.OnlyMale && !pi.Genderless;
        var seenBit = (ushort)(entryIndex + 1);
        var dex = save.Zukan;

        return (
            allowMale && dex.GetSeen(seenBit, 0),
            allowFemale && dex.GetSeen(seenBit, 1),
            allowMale && dex.GetSeen(seenBit, 2),
            allowFemale && dex.GetSeen(seenBit, 3));
    }

    private static IReadOnlyList<PokedexFormFlag> ReadZukan7Forms(SAV7 save, ushort species)
    {
        var entries = GetGen7FormEntries(save, species);
        if (entries.Count == 0)
        {
            return [];
        }

        var names = FormConverter.GetFormList(species, GameInfo.Strings.types, GameInfo.Strings.forms, EntityContext.Gen7);
        var dex = save.Zukan;
        var list = new List<PokedexFormFlag>(entries.Count);
        foreach (var (form, entryIndex) in entries)
        {
            var label = form < names.Length && !string.IsNullOrWhiteSpace(names[form]) ? names[form] : $"Form {form}";
            var seenBit = (ushort)(entryIndex + 1);
            var seenNormal = dex.GetSeen(seenBit, 0) || dex.GetSeen(seenBit, 1);
            var seenShiny = dex.GetSeen(seenBit, 2) || dex.GetSeen(seenBit, 3);
            list.Add(new PokedexFormFlag(form, label, seenNormal, seenShiny));
        }

        return list;
    }

    private static IReadOnlyList<PokedexLanguageFlag> ReadZukan7Languages(SAV7 save, ushort species)
    {
        var flags = save.Zukan.GetLanguageBitflags(species);
        var list = new List<PokedexLanguageFlag>(Gen7Languages.Length);
        foreach (var (bit, lid, code, name) in Gen7Languages)
        {
            list.Add(new PokedexLanguageFlag(bit, lid, code, name, bit < flags.Length && flags[bit]));
        }

        return list;
    }

    private static bool HasAnyGen7Language(SAV7 save, ushort species)
    {
        foreach (var flag in save.Zukan.GetLanguageBitflags(species))
        {
            if (flag)
            {
                return true;
            }
        }

        return false;
    }

    private static int ResolveGen7LanguageBit(int saveLang) => (LanguageID)saveLang switch
    {
        LanguageID.Japanese => 0,
        LanguageID.English => 1,
        LanguageID.French => 2,
        LanguageID.Italian => 3,
        LanguageID.German => 4,
        LanguageID.Spanish => 5,
        LanguageID.Korean => 6,
        LanguageID.ChineseS => 7,
        LanguageID.ChineseT => 8,
        _ => 1,
    };
}
