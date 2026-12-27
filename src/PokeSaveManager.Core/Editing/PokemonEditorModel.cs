using PKHeX.Core;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Editing;

public sealed record PickerOption(int Id, string Name);

public sealed record StatRowSnapshot(
    int DisplayIndex,
    string Name,
    int BaseStat,
    int IvOrDv,
    int MaxIvOrDv,
    int EvOrStatExp,
    int MaxEvOrStatExp,
    int CalculatedStat,
    int NatureModifier);

public sealed class PokemonEditorModel
{
    public const int MaxIvGen3To5 = 31;
    public const int MaxEvPerStatGen3To5 = 252;
    public const int MaxTotalEvGen3To5 = 510;
    public const int MaxDvGen12 = 15;
    public const int MaxStatExpGen12 = 65535;

    public static readonly string[] StatDisplayNames = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
    // PKHeX.Core stores/returns stats in [HP, ATK, DEF, SPE, SPA, SPD] order.
    public static readonly int[] DisplayToPkhexStatIndices = [0, 1, 2, 4, 5, 3];

    private readonly LegalityFixService _fixService = new();
    private LegalityAnalysis? _cachedLegality;

    public SaveFile SaveFile { get; }
    public PKM Pokemon { get; private set; }
    public bool HasUnsavedChanges { get; private set; }
    public int Format => Pokemon.Format;

    public bool IsGen12 => Pokemon is GBPKM;
    public bool IsThreeDs => ThreeDsSave.Supports(SaveFile);
    public bool SupportsMetOtTab =>
        LegalizationService.SupportsEntity(Pokemon) && LegalizationService.SupportsSave(SaveFile);
    public bool SupportsLegalityRepairs => SupportsMetOtTab;
    public bool SupportsNature => Format >= 3;
    public bool SupportsAbility => Format >= 3;
    public bool SupportsHeldItem => Format >= 2;
    public bool SupportsGender => Format >= 2;
    public bool SupportsBall => Format >= 3;
    public bool SupportsPokerus => Format >= 2;
    public bool SupportsFriendship => Format >= 2;
    public bool SupportsEgg => Format >= 2;
    public bool SupportsOtGender => Format >= 2;
    public bool SupportsSid => Format >= 3;
    public bool UsesSevenDigitId => Pokemon is PK7;
    public bool SupportsHandlingTrainer => Pokemon is PK6 or PK7;
    public bool SupportsMetLocation => Format >= 2;
    public bool SupportsSuggestMetLocation => SupportsMetLocation && SupportsLegalityRepairs;
    public bool SupportsMetDate => Format >= 4;
    public bool SupportsEggMetInfo => Format >= 4;
    public bool SupportsLanguage => Format >= 3;
    public bool SupportsFatefulEncounter => Format >= 3;
    public bool SupportsHiddenPower => Format >= 2;
    public bool SupportsShiny => Format >= 2;
    public int MaxOtLength => Pokemon.MaxStringLengthTrainer;
    public uint DisplayTid => UsesSevenDigitId ? Pokemon.ID32 % 1_000_000u : Pokemon.TID16;
    public uint DisplaySid => UsesSevenDigitId ? Pokemon.ID32 / 1_000_000u : Pokemon.SID16;
    public uint MaxDisplayTid => UsesSevenDigitId ? 999_999u : ushort.MaxValue;
    public uint MaxDisplaySid => UsesSevenDigitId ? 4_294u : ushort.MaxValue;

    public static bool IsValidMetDate(DateOnly? date) =>
        date is null or { Year: >= 2000 and <= 2099 };

    public PokemonEditorModel(SaveFile saveFile, PKM sourcePokemon)
    {
        ArgumentNullException.ThrowIfNull(saveFile);
        ArgumentNullException.ThrowIfNull(sourcePokemon);

        SaveFile = saveFile;
        Pokemon = sourcePokemon.Clone();
        Pokemon.ResetPartyStats();
    }

    public string GetSpeciesDisplayName()
    {
        var list = GameInfo.Strings.specieslist;
        return Pokemon.Species < list.Length ? list[Pokemon.Species] : $"#{Pokemon.Species}";
    }

    public void ApplyPidIvSnapshot(PidIvSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        PidIvLiveGenerator.ApplySnapshot(Pokemon, snapshot);
        _cachedLegality = null;
        HasUnsavedChanges = true;
    }

    public void ReplacePokemon(PKM replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        Pokemon = replacement.Clone();
        FinalizeMutation();
    }

    public void SetSpecies(ushort species)
    {
        if (species == 0 || species > SaveFile.MaxSpeciesID || Pokemon.Species == species)
        {
            return;
        }

        Pokemon.Species = species;
        if (Pokemon.Form >= Pokemon.PersonalInfo.FormCount)
        {
            Pokemon.Form = 0;
        }

        if (SupportsGender && !Pokemon.PersonalInfo.IsDualGender)
        {
            Pokemon.Gender = Pokemon.GetSaneGender();
        }

        if (SupportsAbility)
        {
            RefreshAbilityForCurrentSlot();
        }

        if (!Pokemon.IsNicknamed)
        {
            var defaultName = SpeciesName.GetSpeciesNameGeneration(species, Pokemon.Language, Pokemon.Format);
            Pokemon.Nickname = string.IsNullOrWhiteSpace(defaultName)
                ? GetSpeciesDisplayName()
                : defaultName;
        }

        var level = Math.Clamp(Pokemon.CurrentLevel, (byte)1, (byte)100);
        Pokemon.EXP = Experience.GetEXP(level, Pokemon.PersonalInfo.EXPGrowth);
        FinalizeMutation();
    }

    public void SetNickname(string nickname, bool isNicknamed)
    {
        Pokemon.IsNicknamed = isNicknamed;
        if (isNicknamed)
        {
            Pokemon.Nickname = nickname.Trim();
        }
        else
        {
            var defaultName = SpeciesName.GetSpeciesNameGeneration(Pokemon.Species, Pokemon.Language, Pokemon.Format);
            Pokemon.Nickname = string.IsNullOrWhiteSpace(defaultName)
                ? GetSpeciesDisplayName()
                : defaultName;
        }

        FinalizeMutation();
    }

    public void SetLevel(byte level)
    {
        var clamped = Experience.ClampLevel(level);
        Pokemon.CurrentLevel = clamped;
        Pokemon.EXP = Experience.GetEXP(clamped, Pokemon.PersonalInfo.EXPGrowth);
        FinalizeMutation();
    }

    public void SetExp(uint exp)
    {
        var growth = Pokemon.PersonalInfo.EXPGrowth;
        var maxExp = Experience.GetEXP(100, growth);
        var clamped = Math.Min(exp, maxExp);
        Pokemon.EXP = clamped;
        Pokemon.CurrentLevel = Experience.GetLevel(clamped, growth);
        FinalizeMutation();
    }

    public void SetNature(Nature nature)
    {
        if (!SupportsNature)
        {
            return;
        }

        if (Format <= 4)
        {
            Pokemon.SetPIDNature(nature);
        }
        else
        {
            Pokemon.Nature = nature;
        }

        FinalizeMutation();
    }

    public void SetAbilityIndex(int abilitySlotIndex)
    {
        if (!SupportsAbility)
        {
            return;
        }

        var count = Pokemon.PersonalInfo.AbilityCount;
        var safeIndex = Math.Clamp(abilitySlotIndex, 0, Math.Max(0, count - 1));
        Pokemon.RefreshAbility(safeIndex);
        FinalizeMutation();
    }

    public void SetGender(byte gender)
    {
        if (!SupportsGender || !Pokemon.PersonalInfo.IsDualGender)
        {
            return;
        }

        var normalized = (byte)(gender == 1 ? 1 : 0);
        if (Format == 2)
        {
            ApplyGen2Gender(normalized);
        }
        else if (Format is 3 or 4 or 5)
        {
            Pokemon.SetPIDGender(normalized);
            Pokemon.Gender = normalized;
        }
        else
        {
            Pokemon.Gender = normalized;
        }

        FinalizeMutation();
    }

    private void ApplyGen2Gender(byte targetGender)
    {
        if (Pokemon.Gender == targetGender)
        {
            return;
        }

        var wasShiny = Pokemon.IsShiny;
        var originalAtk = Pokemon.IV_ATK;
        var bestFallback = -1;

        for (var dv = MaxDvGen12; dv >= 0; dv--)
        {
            Pokemon.IV_ATK = dv;
            if (Pokemon.Gender != targetGender)
            {
                continue;
            }

            if (bestFallback < 0)
            {
                bestFallback = dv;
            }

            if (Pokemon.IsShiny == wasShiny)
            {
                return;
            }
        }

        Pokemon.IV_ATK = bestFallback >= 0 ? bestFallback : originalAtk;
    }

    public void SetHeldItem(int itemId)
    {
        if (!SupportsHeldItem)
        {
            return;
        }

        Pokemon.HeldItem = Math.Clamp(itemId, 0, SaveFile.MaxItemID);
        FinalizeMutation();
    }

    public void SetForm(byte form)
    {
        var maxForms = Math.Max(1, (int)Pokemon.PersonalInfo.FormCount);
        Pokemon.Form = (byte)Math.Clamp(form, 0, maxForms - 1);
        if (SupportsAbility)
        {
            RefreshAbilityForCurrentSlot();
        }
        FinalizeMutation();
    }

    private void RefreshAbilityForCurrentSlot()
    {
        var count = Pokemon.PersonalInfo.AbilityCount;
        if (count <= 0)
        {
            return;
        }

        var slot = Pokemon.AbilityNumber switch
        {
            4 when count > 2 => 2,
            2 when count > 1 => 1,
            _ => 0,
        };
        Pokemon.RefreshAbility(slot);
    }

    public void SetBall(byte ball)
    {
        if (!SupportsBall)
        {
            return;
        }

        Pokemon.Ball = (byte)Math.Clamp(ball, 1, Pokemon.MaxBallID);
        FinalizeMutation();
    }

    public void SetShiny(bool shiny)
    {
        if (!SupportsShiny)
        {
            return;
        }

        CommonEdits.SetIsShiny(Pokemon, shiny);
        FinalizeMutation();
    }

    public void SetPokerus(int strain, int days)
    {
        if (!SupportsPokerus)
        {
            return;
        }

        Pokemon.PokerusStrain = Math.Clamp(strain, 0, 15);
        Pokemon.PokerusDays = Math.Clamp(days, 0, 15);
        FinalizeMutation();
    }

    public void SetFriendship(byte friendship)
    {
        if (!SupportsFriendship)
        {
            return;
        }

        Pokemon.CurrentFriendship = friendship;
        FinalizeMutation();
    }

    public void SetIsEgg(bool isEgg)
    {
        if (!SupportsEgg)
        {
            return;
        }

        Pokemon.IsEgg = isEgg;
        FinalizeMutation();
    }

    public IReadOnlyList<StatRowSnapshot> GetStatRows()
    {
        var pi = Pokemon.PersonalInfo;
        var calcStats = Pokemon.GetStats(pi);
        var (upRaw, downRaw) = SupportsNature
            ? NatureAmp.GetNatureModification(Pokemon.Nature)
            : (-1, -1);
        var (upStat, downStat) = upRaw != downRaw && upRaw >= 0 && downRaw >= 0
            ? (upRaw + 1, downRaw + 1)
            : (-1, -1);

        var rows = new StatRowSnapshot[6];
        for (var i = 0; i < 6; i++)
        {
            var pkhexIdx = DisplayToPkhexStatIndices[i];
            var baseStat = pkhexIdx switch
            {
                0 => pi.HP,
                1 => pi.ATK,
                2 => pi.DEF,
                3 => pi.SPE,
                4 => pi.SPA,
                _ => pi.SPD,
            };

            var natureMod = pkhexIdx == upStat ? 1 : pkhexIdx == downStat ? -1 : 0;

            rows[i] = new StatRowSnapshot(
                DisplayIndex: i,
                Name: StatDisplayNames[i],
                BaseStat: baseStat,
                IvOrDv: GetIvOrDv(i),
                MaxIvOrDv: IsGen12 ? MaxDvGen12 : MaxIvGen3To5,
                EvOrStatExp: GetEvOrStatExp(i),
                MaxEvOrStatExp: IsGen12 ? MaxStatExpGen12 : MaxEvPerStatGen3To5,
                CalculatedStat: calcStats[pkhexIdx],
                NatureModifier: natureMod);
        }

        return rows;
    }

    public int GetIvOrDv(int displayIndex) => displayIndex switch
    {
        0 => Pokemon.IV_HP,
        1 => Pokemon.IV_ATK,
        2 => Pokemon.IV_DEF,
        3 => Pokemon.IV_SPA,
        4 => Pokemon.IV_SPD,
        5 => Pokemon.IV_SPE,
        _ => throw new ArgumentOutOfRangeException(nameof(displayIndex)),
    };

    public void SetIvOrDv(int displayIndex, int value)
    {
        if (IsGen12 && displayIndex == 0)
            return;
        displayIndex = PokemonStatValues.EditableIndex(Pokemon, displayIndex);
        var max = IsGen12 ? MaxDvGen12 : MaxIvGen3To5;
        var clamped = Math.Clamp(value, 0, max);

        switch (displayIndex)
        {
            case 0: Pokemon.IV_HP = clamped; break;
            case 1: Pokemon.IV_ATK = clamped; break;
            case 2: Pokemon.IV_DEF = clamped; break;
            case 3: Pokemon.IV_SPA = clamped; break;
            case 4: Pokemon.IV_SPD = clamped; break;
            case 5: Pokemon.IV_SPE = clamped; break;
            default: throw new ArgumentOutOfRangeException(nameof(displayIndex));
        }

        FinalizeMutation();
    }

    public int GetEvOrStatExp(int displayIndex) => displayIndex switch
    {
        0 => Pokemon.EV_HP,
        1 => Pokemon.EV_ATK,
        2 => Pokemon.EV_DEF,
        3 => Pokemon.EV_SPA,
        4 => Pokemon.EV_SPD,
        5 => Pokemon.EV_SPE,
        _ => throw new ArgumentOutOfRangeException(nameof(displayIndex)),
    };

    public void SetEvOrStatExp(int displayIndex, int value)
    {
        displayIndex = PokemonStatValues.EditableIndex(Pokemon, displayIndex);
        int clamped;
        if (IsGen12)
        {
            clamped = Math.Clamp(value, 0, MaxStatExpGen12);
        }
        else
        {
            var otherTotal = 0;
            for (var i = 0; i < 6; i++)
            {
                if (i != displayIndex)
                {
                    otherTotal += GetEvOrStatExp(i);
                }
            }

            var remainingBudget = Math.Max(0, MaxTotalEvGen3To5 - otherTotal);
            clamped = Math.Clamp(value, 0, Math.Min(MaxEvPerStatGen3To5, remainingBudget));
        }

        switch (displayIndex)
        {
            case 0: Pokemon.EV_HP = clamped; break;
            case 1: Pokemon.EV_ATK = clamped; break;
            case 2: Pokemon.EV_DEF = clamped; break;
            case 3: Pokemon.EV_SPA = clamped; break;
            case 4: Pokemon.EV_SPD = clamped; break;
            case 5: Pokemon.EV_SPE = clamped; break;
            default: throw new ArgumentOutOfRangeException(nameof(displayIndex));
        }

        FinalizeMutation();
    }

    public void SetAllIvsMax()
    {
        var max = IsGen12 ? MaxDvGen12 : MaxIvGen3To5;
        Pokemon.IV_ATK = max;
        Pokemon.IV_DEF = max;
        Pokemon.IV_SPE = max;
        Pokemon.IV_SPA = max;
        if (!IsGen12)
        {
            Pokemon.IV_HP = max;
            Pokemon.IV_SPD = max;
        }
        FinalizeMutation();
    }

    public void ClearAllEvs()
    {
        Pokemon.EV_HP = 0;
        Pokemon.EV_ATK = 0;
        Pokemon.EV_DEF = 0;
        Pokemon.EV_SPA = 0;
        Pokemon.EV_SPD = 0;
        Pokemon.EV_SPE = 0;
        FinalizeMutation();
    }

    public int GetIvTotal() => PokemonStatValues.IvTotal(Pokemon);

    public int GetEvTotal() => PokemonStatValues.EffortTotal(Pokemon);

    public string GetHiddenPowerDisplay()
    {
        if (!SupportsHiddenPower)
        {
            return "N/A (Gen 1)";
        }

        var hpType = Pokemon.HPType;
        var types = GameInfo.Strings.HiddenPowerTypes;
        var typeName = (uint)hpType < (uint)types.Length ? types[hpType] : $"Type {hpType}";
        return $"{typeName} • {Pokemon.HPPower}";
    }

    public void SetMove(int moveSlot, ushort moveId)
    {
        if ((uint)moveSlot >= 4)
        {
            throw new ArgumentOutOfRangeException(nameof(moveSlot));
        }

        var clamped = Math.Min(moveId, SaveFile.MaxMoveID);
        Pokemon.SetMove(moveSlot, clamped);
        Pokemon.HealPPIndex(moveSlot);
        FinalizeMutation();
    }

    public void SetMovePp(int moveSlot, int pp)
    {
        var safePp = Math.Clamp(pp, 0, 99);
        switch (moveSlot)
        {
            case 0: Pokemon.Move1_PP = safePp; break;
            case 1: Pokemon.Move2_PP = safePp; break;
            case 2: Pokemon.Move3_PP = safePp; break;
            case 3: Pokemon.Move4_PP = safePp; break;
            default: throw new ArgumentOutOfRangeException(nameof(moveSlot));
        }
        FinalizeMutation();
    }

    public void SetMovePpUps(int moveSlot, int ppUps)
    {
        var clamped = Math.Clamp(ppUps, 0, 3);
        switch (moveSlot)
        {
            case 0: Pokemon.Move1_PPUps = clamped; break;
            case 1: Pokemon.Move2_PPUps = clamped; break;
            case 2: Pokemon.Move3_PPUps = clamped; break;
            case 3: Pokemon.Move4_PPUps = clamped; break;
            default: throw new ArgumentOutOfRangeException(nameof(moveSlot));
        }

        Pokemon.HealPPIndex(moveSlot);
        FinalizeMutation();
    }

    public void HealAllPp()
    {
        Pokemon.HealPP();
        FinalizeMutation();
    }

    public void SetOriginVersion(GameVersion version)
    {
        if (!GetAllowedOriginVersions().Contains(version))
        {
            return;
        }

        Pokemon.Version = version;
        FinalizeMutation();
    }

    public void SetMetLocation(ushort location)
    {
        if (!SupportsMetLocation)
        {
            return;
        }

        Pokemon.MetLocation = location;
        FinalizeMutation();
    }

    public void SetMetLevel(byte level)
    {
        if (!SupportsMetLocation)
        {
            return;
        }

        Pokemon.MetLevel = Math.Clamp(level, (byte)0, (byte)100);
        FinalizeMutation();
    }

    public void SetMetDate(DateOnly? date)
    {
        if (!SupportsMetDate || !IsValidMetDate(date))
        {
            return;
        }

        Pokemon.MetDate = date;
        FinalizeMutation();
    }

    public void SetEggLocation(ushort location)
    {
        if (!SupportsEggMetInfo)
        {
            return;
        }

        Pokemon.EggLocation = location;
        FinalizeMutation();
    }

    public void SetEggMetDate(DateOnly? date)
    {
        if (!SupportsEggMetInfo || !IsValidMetDate(date))
        {
            return;
        }

        Pokemon.EggMetDate = date;
        FinalizeMutation();
    }

    public void SetFatefulEncounter(bool value)
    {
        if (!SupportsFatefulEncounter)
        {
            return;
        }

        Pokemon.FatefulEncounter = value;
        FinalizeMutation();
    }

    public void SetOtName(string otName)
    {
        var trimmed = (otName ?? string.Empty).Trim();
        if (trimmed.Length > MaxOtLength)
        {
            trimmed = trimmed[..MaxOtLength];
        }

        Pokemon.OriginalTrainerName = trimmed;
        FinalizeMutation();
    }

    public void SetOtGender(byte gender)
    {
        if (!SupportsOtGender)
        {
            return;
        }

        Pokemon.OriginalTrainerGender = (byte)(gender == 1 ? 1 : 0);
        FinalizeMutation();
    }

    public void SetTid(ushort tid)
    {
        Pokemon.TID16 = tid;
        FinalizeMutation();
    }

    public void SetSid(ushort sid)
    {
        if (!SupportsSid)
        {
            return;
        }

        Pokemon.SID16 = sid;
        FinalizeMutation();
    }

    public void SetDisplayTid(uint displayTid)
    {
        if (!UsesSevenDigitId)
        {
            SetTid((ushort)Math.Min(displayTid, ushort.MaxValue));
            return;
        }

        var clampedTid = Math.Min(displayTid, 999_999u);
        var sid = DisplaySid;
        var combined = (ulong)sid * 1_000_000ul + clampedTid;
        if (combined > uint.MaxValue)
        {
            clampedTid = (uint)(uint.MaxValue - (ulong)sid * 1_000_000ul);
        }

        Pokemon.ID32 = (uint)((ulong)sid * 1_000_000ul + clampedTid);
        FinalizeMutation();
    }

    public void SetDisplaySid(uint displaySid)
    {
        if (!SupportsSid)
        {
            return;
        }

        if (!UsesSevenDigitId)
        {
            SetSid((ushort)Math.Min(displaySid, ushort.MaxValue));
            return;
        }

        var clampedSid = Math.Min(displaySid, 4_294u);
        var tid = DisplayTid;
        var combined = (ulong)clampedSid * 1_000_000ul + tid;
        if (combined > uint.MaxValue)
        {
            tid = (uint)(uint.MaxValue - (ulong)clampedSid * 1_000_000ul);
        }

        Pokemon.ID32 = (uint)((ulong)clampedSid * 1_000_000ul + tid);
        FinalizeMutation();
    }

    public void SetHandlingTrainerName(string htName)
    {
        if (!SupportsHandlingTrainer)
        {
            return;
        }

        var trimmed = (htName ?? string.Empty).Trim();
        if (trimmed.Length > MaxOtLength)
        {
            trimmed = trimmed[..MaxOtLength];
        }

        Pokemon.HandlingTrainerName = trimmed;
        if (string.IsNullOrEmpty(trimmed))
        {
            Pokemon.CurrentHandler = 0;
        }

        FinalizeMutation();
    }

    public void SetHandlingTrainerGender(byte gender)
    {
        if (!SupportsHandlingTrainer)
        {
            return;
        }

        Pokemon.HandlingTrainerGender = (byte)(gender == 1 ? 1 : 0);
        FinalizeMutation();
    }

    public void SetCurrentHandler(byte handler)
    {
        if (!SupportsHandlingTrainer)
        {
            return;
        }

        var normalized = (byte)(handler == 1 ? 1 : 0);
        if (normalized == 1 && string.IsNullOrWhiteSpace(Pokemon.HandlingTrainerName))
        {
            var saveOt = (SaveFile.OT ?? string.Empty).Trim();
            if (saveOt.Length > MaxOtLength)
            {
                saveOt = saveOt[..MaxOtLength];
            }

            if (string.IsNullOrEmpty(saveOt))
            {
                return;
            }

            Pokemon.HandlingTrainerName = saveOt;
            Pokemon.HandlingTrainerGender = (byte)(SaveFile.Gender == 1 ? 1 : 0);
        }

        Pokemon.CurrentHandler = normalized;
        FinalizeMutation();
    }

    public void SetLanguage(int languageId)
    {
        if (!SupportsLanguage || GetLanguageOptions().All(o => o.Id != languageId))
        {
            return;
        }

        Pokemon.Language = languageId;
        FinalizeMutation();
    }

    public LegalityAnalysis AnalyzeLegality() => _cachedLegality ??= LegalityReportService.AnalyzePokemon(Pokemon, SaveFile);

    public string GetNatureDisplayName()
    {
        var nature = Pokemon.Nature;
        var names = GameInfo.Strings.natures;
        var idx = (int)nature;
        var baseName = (uint)idx < (uint)names.Length ? names[idx] : nature.ToString();
        var (upRaw, downRaw) = NatureAmp.GetNatureModification(nature);
        var suffix = upRaw != downRaw
            ? $" (+{GetPkhexStatShort(upRaw + 1)}/-{GetPkhexStatShort(downRaw + 1)})"
            : " (Neutral)";
        return $"{baseName}{suffix}";
    }

    public string GetOriginVersionDisplayName() =>
        SaveDiscoveryService.GetGameDisplayName(Pokemon.Version, (byte)Format);

    public string GetMetLocationDisplayName(bool isEgg = false)
    {
        var locId = isEgg ? Pokemon.EggLocation : Pokemon.MetLocation;
        if (isEgg && locId == 0)
        {
            return "(None)";
        }

        var name = GameInfo.GetLocationName(isEgg, locId, Pokemon.Format, Pokemon.Generation, Pokemon.Version);
        return string.IsNullOrWhiteSpace(name) ? $"Loc #{locId}" : name;
    }

    public string GetLanguageDisplayName() => (LanguageID)Pokemon.Language switch
    {
        LanguageID.Japanese => "JPN",
        LanguageID.English => "ENG",
        LanguageID.French => "FRA",
        LanguageID.Italian => "ITA",
        LanguageID.German => "GER",
        LanguageID.Spanish => "SPA",
        LanguageID.Korean => "KOR",
        LanguageID.ChineseS => "CHS",
        LanguageID.ChineseT => "CHT",
        _ => $"Lang {Pokemon.Language}",
    };

    public FixOutcome ApplySuggestMoves()
    {
        if (!SupportsLegalityRepairs)
        {
            return new FixOutcome(false, false, "Suggest Moves is not supported for this save format.");
        }

        var outcome = _fixService.SuggestMoves(Pokemon);
        if (outcome.Changed) FinalizeMutation();
        return outcome;
    }

    public FixOutcome ApplySuggestBall()
    {
        if (!SupportsLegalityRepairs)
        {
            return new FixOutcome(false, false, "Suggest Ball is not supported for this save format.");
        }

        var la = AnalyzeLegality();
        var outcome = _fixService.SuggestBall(Pokemon, la);
        if (outcome.Changed) FinalizeMutation();
        return outcome;
    }

    public FixOutcome ApplySuggestMetLocation()
    {
        if (!SupportsSuggestMetLocation)
        {
            return new FixOutcome(false, false, "Suggest Met Location is not supported for this save format.");
        }

        var outcome = _fixService.SuggestMetLocation(Pokemon);
        if (outcome.Changed) FinalizeMutation();
        return outcome;
    }

    public FixOutcome ApplyRemoveInvalidRibbons()
    {
        if (!SupportsLegalityRepairs)
        {
            return new FixOutcome(false, false, "Remove Invalid Ribbons is not supported for this save format.");
        }

        var la = AnalyzeLegality();
        var outcome = _fixService.RemoveInvalidRibbons(Pokemon, la);
        if (outcome.Changed) FinalizeMutation();
        return outcome;
    }

    public IReadOnlyList<PickerOption> GetSpeciesOptions()
    {
        var maxSpecies = Math.Min((int)Pokemon.MaxSpeciesID, SaveFile.MaxSpeciesID);
        var names = GameInfo.Strings.specieslist;
        var list = new List<PickerOption>(maxSpecies);
        for (var i = 1; i <= maxSpecies && i < names.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, $"#{i:000} {names[i]}"));
            }
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetItemOptions()
    {
        var names = GameInfo.Strings.itemlist;
        var maxItem = Math.Min(SaveFile.MaxItemID, names.Length - 1);
        var list = new List<PickerOption>(maxItem + 1) { new(0, "(None)") };
        for (var i = 1; i <= maxItem; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]) && !names[i].StartsWith("???", StringComparison.Ordinal))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetMoveOptions()
    {
        var names = GameInfo.Strings.movelist;
        var maxMove = Math.Min((int)SaveFile.MaxMoveID, names.Length - 1);
        var list = new List<PickerOption>(maxMove + 1) { new(0, "(Empty)") };
        for (var i = 1; i <= maxMove; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetBallOptions()
    {
        var names = GameInfo.Strings.balllist;
        var maxBall = Math.Min(Pokemon.MaxBallID, names.Length - 1);
        var list = new List<PickerOption>(maxBall);
        for (var i = 1; i <= maxBall; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                list.Add(new PickerOption(i, names[i]));
            }
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetNatureOptions()
    {
        var names = GameInfo.Strings.natures;
        var list = new List<PickerOption>(Math.Min(25, names.Length));
        for (var i = 0; i < 25 && i < names.Length; i++)
        {
            var (upRaw, downRaw) = NatureAmp.GetNatureModification((Nature)i);
            var suffix = upRaw != downRaw
                ? $" (+{GetPkhexStatShort(upRaw + 1)}/-{GetPkhexStatShort(downRaw + 1)})"
                : " (Neutral)";
            list.Add(new PickerOption(i, $"{names[i]}{suffix}"));
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetFormOptions()
    {
        var forms = FormConverter.GetFormList(
            Pokemon.Species,
            GameInfo.Strings.types,
            GameInfo.Strings.forms,
            GameInfo.GenderSymbolASCII,
            Pokemon.Context);

        var list = new List<PickerOption>(forms.Length);
        for (var i = 0; i < forms.Length; i++)
        {
            list.Add(new PickerOption(i, string.IsNullOrWhiteSpace(forms[i]) ? $"Form {i}" : forms[i]));
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetAbilityOptions()
    {
        var pi = Pokemon.PersonalInfo;
        var names = GameInfo.Strings.abilitylist;
        var count = pi.AbilityCount;
        var list = new List<PickerOption>(count);
        for (var i = 0; i < count; i++)
        {
            var abilityId = pi.GetAbilityAtIndex(i);
            var abilityName = (uint)abilityId < (uint)names.Length ? names[abilityId] : $"#{abilityId}";
            var slotLabel = i switch
            {
                0 => "1",
                1 => "2",
                2 => "H",
                _ => (i + 1).ToString(),
            };
            list.Add(new PickerOption(i, $"[{slotLabel}] {abilityName}"));
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetMetLocationOptions(bool isEgg = false)
    {
        var locations = GameInfo.GetLocationList(Pokemon.Version, Pokemon.Context, isEgg);
        return locations
            .Select(c => new PickerOption(c.Value, c.Text))
            .ToList();
    }

    private GameVersion[] GetAllowedOriginVersions() => Pokemon switch
    {
        PK1 => [GameVersion.RD, GameVersion.BU, GameVersion.GN, GameVersion.YW],
        PK2 => [GameVersion.GD, GameVersion.SI, GameVersion.C],
        PK3 => [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD],
        PK4 => [GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS, GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD],
        PK5 => [GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2, GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS, GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD],
        PK6 => [GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS, GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2, GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS, GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD],
        PK7 => [GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM, GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS, GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2, GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS, GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD, GameVersion.RD, GameVersion.BU, GameVersion.GN, GameVersion.YW, GameVersion.GD, GameVersion.SI, GameVersion.C],
        _ => [],
    };

    public IReadOnlyList<PickerOption> GetOriginVersionOptions()
    {
        var versions = GetAllowedOriginVersions();
        var list = new List<PickerOption>(versions.Length);
        foreach (var v in versions)
        {
            var label = SaveDiscoveryService.GetGameDisplayName(v, (byte)Format)
                .Replace("Pokémon ", string.Empty, StringComparison.Ordinal);
            list.Add(new PickerOption((int)v, label));
        }
        return list;
    }

    public IReadOnlyList<PickerOption> GetLanguageOptions()
    {
        List<PickerOption> list =
        [
            new((int)LanguageID.Japanese, "JPN"),
            new((int)LanguageID.English, "ENG"),
            new((int)LanguageID.French, "FRA"),
            new((int)LanguageID.Italian, "ITA"),
            new((int)LanguageID.German, "GER"),
            new((int)LanguageID.Spanish, "SPA"),
            new((int)LanguageID.Korean, "KOR"),
        ];
        if (Pokemon is PK7)
        {
            list.Add(new((int)LanguageID.ChineseS, "CHS"));
            list.Add(new((int)LanguageID.ChineseT, "CHT"));
        }
        return list;
    }

    private void FinalizeMutation()
    {
        Pokemon.ResetPartyStats();
        Pokemon.RefreshChecksum();
        _cachedLegality = null;
        HasUnsavedChanges = true;
    }

    private static string GetPkhexStatShort(int pkhexStatIndex) => pkhexStatIndex switch
    {
        1 => "Atk",
        2 => "Def",
        3 => "Spe",
        4 => "SpA",
        5 => "SpD",
        _ => "HP",
    };
}
