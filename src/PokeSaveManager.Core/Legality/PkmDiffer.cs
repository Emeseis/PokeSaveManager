using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PKHeX.Core;

namespace PokeSaveManager.Core.Legality;

/// <summary>Calcula diferenças campo a campo entre dois <see cref="PKM" /> antes e depois da legalização.</summary>
public static class PkmDiffer
{
    private static readonly string[] MarkingSlotNames =
        ["Circle", "Triangle", "Square", "Heart", "Star", "Diamond"];

    public static LegalizationChanges Diff(PKM? before, PKM? after)
    {
        if (before is null || after is null)
        {
            return LegalizationChanges.Empty;
        }

        var changes = new List<LegalizationChange>();

        AddIdentity(before, after, changes);
        AddOrigin(before, after, changes);
        AddBattle(before, after, changes);
        AddStats(before, after, changes);
        AddCosmetic(before, after, changes);
        AddInternal(before, after, changes);

        return changes.Count == 0
            ? LegalizationChanges.Empty
            : new LegalizationChanges(changes);
    }

    private static void AddIdentity(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b.Species != a.Species)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Species",
                SafeSpecies(b.Species), SafeSpecies(a.Species)));
        }

        if (b.Form != a.Form)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Form",
                b.Form.ToString(CultureInfo.InvariantCulture),
                a.Form.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.Equals(b.Nickname, a.Nickname, StringComparison.Ordinal))
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Nickname", b.Nickname, a.Nickname));
        }

        if (b.IsNicknamed != a.IsNicknamed)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Is Nicknamed",
                b.IsNicknamed.ToString(), a.IsNicknamed.ToString()));
        }

        if (b.Gender != a.Gender)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Gender",
                FormatGender(b.Gender), FormatGender(a.Gender)));
        }

        if (b.Language != a.Language)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Language",
                FormatLanguage(b.Language), FormatLanguage(a.Language)));
        }

        if (b.IsEgg != a.IsEgg)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Identity, "Egg",
                b.IsEgg ? "Yes" : "No", a.IsEgg ? "Yes" : "No"));
        }
    }

    private static void AddOrigin(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b.Format >= 3 && a.Format >= 3 && b.Ball != a.Ball)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Ball",
                FormatBall(b.Ball), FormatBall(a.Ball)));
        }

        if (b.MetLocation != a.MetLocation)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Met Location",
                FormatLocation(b, isEgg: false), FormatLocation(a, isEgg: false)));
        }

        if (b.MetLevel != a.MetLevel)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Met Level",
                b.MetLevel.ToString(CultureInfo.InvariantCulture),
                a.MetLevel.ToString(CultureInfo.InvariantCulture)));
        }

        if (b.MetDate != a.MetDate)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Met Date",
                FormatDate(b.MetDate), FormatDate(a.MetDate)));
        }

        if (b.EggLocation != a.EggLocation)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Egg Location",
                FormatLocation(b, isEgg: true), FormatLocation(a, isEgg: true)));
        }

        if (b.EggMetDate != a.EggMetDate)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Egg Date",
                FormatDate(b.EggMetDate), FormatDate(a.EggMetDate)));
        }

        if (!string.Equals(b.OriginalTrainerName, a.OriginalTrainerName, StringComparison.Ordinal))
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "OT Name",
                b.OriginalTrainerName, a.OriginalTrainerName));
        }

        if (b.OriginalTrainerGender != a.OriginalTrainerGender)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "OT Gender",
                FormatGender(b.OriginalTrainerGender), FormatGender(a.OriginalTrainerGender)));
        }

        if (b is PK7 && a is PK7)
        {
            var bTid = b.ID32 % 1_000_000u;
            var aTid = a.ID32 % 1_000_000u;
            if (bTid != aTid)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "TID",
                    bTid.ToString("D6", CultureInfo.InvariantCulture),
                    aTid.ToString("D6", CultureInfo.InvariantCulture)));
            }

            var bSid = b.ID32 / 1_000_000u;
            var aSid = a.ID32 / 1_000_000u;
            if (bSid != aSid)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "SID",
                    bSid.ToString("D4", CultureInfo.InvariantCulture),
                    aSid.ToString("D4", CultureInfo.InvariantCulture)));
            }
        }
        else
        {
            if (b.TID16 != a.TID16)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "TID",
                    b.TID16.ToString(CultureInfo.InvariantCulture),
                    a.TID16.ToString(CultureInfo.InvariantCulture)));
            }

            if (b.Format >= 3 && a.Format >= 3 && b.SID16 != a.SID16)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "SID",
                    b.SID16.ToString(CultureInfo.InvariantCulture),
                    a.SID16.ToString(CultureInfo.InvariantCulture)));
            }
        }

        if (b is PK6 or PK7 && a is PK6 or PK7)
        {
            if (b.CurrentHandler != a.CurrentHandler)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "Handler",
                    b.CurrentHandler == 1 ? "HT" : "OT",
                    a.CurrentHandler == 1 ? "HT" : "OT"));
            }

            if (!string.Equals(b.HandlingTrainerName, a.HandlingTrainerName, StringComparison.Ordinal))
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "HT Name",
                    string.IsNullOrEmpty(b.HandlingTrainerName) ? "—" : b.HandlingTrainerName,
                    string.IsNullOrEmpty(a.HandlingTrainerName) ? "—" : a.HandlingTrainerName));
            }

            if (b.HandlingTrainerGender != a.HandlingTrainerGender)
            {
                changes.Add(new LegalizationChange(
                    LegalizationChangeCategory.Origin, "HT Gender",
                    FormatGender(b.HandlingTrainerGender),
                    FormatGender(a.HandlingTrainerGender)));
            }
        }

        if (b.Version != a.Version)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Origin Game",
                b.Version.ToString(), a.Version.ToString()));
        }

        if (b.FatefulEncounter != a.FatefulEncounter)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Origin, "Fateful Encounter",
                b.FatefulEncounter.ToString(), a.FatefulEncounter.ToString()));
        }
    }

    private static void AddBattle(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b.PartyStatsPresent && a.PartyStatsPresent)
        {
            AddIntDiff(changes, LegalizationChangeCategory.Battle, "Current HP", b.Stat_HPCurrent, a.Stat_HPCurrent);
            AddIntDiff(changes, LegalizationChangeCategory.Battle, "Status condition", b.Status_Condition, a.Status_Condition);
        }
        AddMoveDiff(changes, "Move 1", b.Move1, a.Move1, b.Move1_PPUps, a.Move1_PPUps, b.Move1_PP, a.Move1_PP);
        AddMoveDiff(changes, "Move 2", b.Move2, a.Move2, b.Move2_PPUps, a.Move2_PPUps, b.Move2_PP, a.Move2_PP);
        AddMoveDiff(changes, "Move 3", b.Move3, a.Move3, b.Move3_PPUps, a.Move3_PPUps, b.Move3_PP, a.Move3_PP);
        AddMoveDiff(changes, "Move 4", b.Move4, a.Move4, b.Move4_PPUps, a.Move4_PPUps, b.Move4_PP, a.Move4_PP);

        AddRelearnDiff(changes, "Relearn 1", b.RelearnMove1, a.RelearnMove1);
        AddRelearnDiff(changes, "Relearn 2", b.RelearnMove2, a.RelearnMove2);
        AddRelearnDiff(changes, "Relearn 3", b.RelearnMove3, a.RelearnMove3);
        AddRelearnDiff(changes, "Relearn 4", b.RelearnMove4, a.RelearnMove4);

        if (b.HeldItem != a.HeldItem)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, "Held Item",
                SafeItem(b), SafeItem(a)));
        }

        if (b.Ability != a.Ability)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, "Ability",
                SafeAbility(b.Ability), SafeAbility(a.Ability)));
        }

        if (b.Format >= 3 && a.Format >= 3 && b.AbilityNumber != a.AbilityNumber)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, "Ability Slot",
                FormatAbilitySlot(b.AbilityNumber), FormatAbilitySlot(a.AbilityNumber)));
        }
    }

    private static void AddMoveDiff(
        List<LegalizationChange> changes, string label,
        ushort beforeMove, ushort afterMove, int beforePpUps, int afterPpUps, int beforePp, int afterPp)
    {
        if (beforeMove != afterMove)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, label,
                SafeMove(beforeMove), SafeMove(afterMove)));
            return;
        }

        if (beforePpUps != afterPpUps)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, $"{label} PP Ups",
                beforePpUps.ToString(CultureInfo.InvariantCulture),
                afterPpUps.ToString(CultureInfo.InvariantCulture)));
        }

        if (beforePp != afterPp)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Battle, $"{label} PP",
                beforePp.ToString(CultureInfo.InvariantCulture),
                afterPp.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static void AddRelearnDiff(
        List<LegalizationChange> changes, string label, ushort beforeMove, ushort afterMove)
    {
        if (beforeMove == afterMove)
        {
            return;
        }

        changes.Add(new LegalizationChange(
            LegalizationChangeCategory.Battle, label,
            SafeMove(beforeMove), SafeMove(afterMove)));
    }

    private static void AddStats(PKM b, PKM a, List<LegalizationChange> changes)
    {
        AddIntDiff(changes, LegalizationChangeCategory.Stats, "Level", b.CurrentLevel, a.CurrentLevel);

        var classic = b is GBPKM && a is GBPKM;
        var ivUnit = classic ? "DV" : "IV";
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"HP {ivUnit}", b.IV_HP, a.IV_HP);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Atk {ivUnit}", b.IV_ATK, a.IV_ATK);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Def {ivUnit}", b.IV_DEF, a.IV_DEF);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, classic ? "Special DV" : "SpA IV", b.IV_SPA, a.IV_SPA);
        if (!classic)
            AddIntDiff(changes, LegalizationChangeCategory.Stats, "SpD IV", b.IV_SPD, a.IV_SPD);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Spe {ivUnit}", b.IV_SPE, a.IV_SPE);

        var evUnit = b is GBPKM || a is GBPKM ? "Stat EXP" : "EV";
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"HP {evUnit}", b.EV_HP, a.EV_HP);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Atk {evUnit}", b.EV_ATK, a.EV_ATK);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Def {evUnit}", b.EV_DEF, a.EV_DEF);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, classic ? "Special Stat EXP" : "SpA EV", b.EV_SPA, a.EV_SPA);
        if (!classic)
            AddIntDiff(changes, LegalizationChangeCategory.Stats, "SpD EV", b.EV_SPD, a.EV_SPD);
        AddIntDiff(changes, LegalizationChangeCategory.Stats, $"Spe {evUnit}", b.EV_SPE, a.EV_SPE);

        if (b.Format >= 3 && a.Format >= 3 && b.Nature != a.Nature)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Stats, "Nature",
                SafeNature((int)b.Nature), SafeNature((int)a.Nature)));
        }
    }

    private static void AddCosmetic(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b.IsShiny != a.IsShiny)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Cosmetic, "Shiny",
                b.IsShiny.ToString(), a.IsShiny.ToString()));
        }

        if (b.Format >= 2 && a.Format >= 2 && b.OriginalTrainerFriendship != a.OriginalTrainerFriendship)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Cosmetic, "OT Friendship",
                b.OriginalTrainerFriendship.ToString(CultureInfo.InvariantCulture),
                a.OriginalTrainerFriendship.ToString(CultureInfo.InvariantCulture)));
        }

        if (b.Format >= 2 && a.Format >= 2 && (b.PokerusStrain != a.PokerusStrain || b.PokerusDays != a.PokerusDays))
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Cosmetic, "Pokérus",
                FormatPokerus(b), FormatPokerus(a)));
        }

        AddMarkingDiff(b, a, changes);
        AddRibbonDelta(b, a, changes);
    }

    private static void AddMarkingDiff(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b is IAppliedMarkings<MarkingColor> bColors && a is IAppliedMarkings<MarkingColor> aColors)
        {
            DiffMarkingSlots(bColors, aColors, changes,
                static v => v == MarkingColor.None ? "None" : v.ToString());
        }
        else if (b is IAppliedMarkings<bool> bBools && a is IAppliedMarkings<bool> aBools)
        {
            DiffMarkingSlots(bBools, aBools, changes,
                static v => v ? "Set" : "Unset");
        }
    }

    private static void DiffMarkingSlots<T>(
        IAppliedMarkings<T> before,
        IAppliedMarkings<T> after,
        List<LegalizationChange> changes,
        Func<T, string> format)
        where T : unmanaged
    {
        var slots = Math.Min(Math.Min(before.MarkingCount, after.MarkingCount), MarkingSlotNames.Length);
        for (var i = 0; i < slots; i++)
        {
            var bv = before.GetMarking(i);
            var av = after.GetMarking(i);
            if (EqualityComparer<T>.Default.Equals(bv, av))
            {
                continue;
            }

            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Cosmetic,
                $"Marking ({MarkingSlotNames[i]})",
                format(bv),
                format(av)));
        }
    }

    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026",
        Justification = "All PKM types and their members are preserved via PreservePkmTypes.xml.")]
    private static void AddRibbonDelta(PKM b, PKM a, List<LegalizationChange> changes)
    {
        var beforeRibbons = RibbonInfo.GetRibbonInfo(b);
        var afterRibbons = RibbonInfo.GetRibbonInfo(a);
        var afterByName = new Dictionary<string, RibbonInfo>(afterRibbons.Count, StringComparer.Ordinal);
        foreach (var ribbon in afterRibbons)
        {
            afterByName[ribbon.Name] = ribbon;
        }

        var added = 0;
        var removed = 0;
        foreach (var beforeRibbon in beforeRibbons)
        {
            if (!afterByName.TryGetValue(beforeRibbon.Name, out var afterRibbon))
            {
                continue;
            }

            switch (beforeRibbon.Type)
            {
                case RibbonValueType.Boolean when beforeRibbon.HasRibbon != afterRibbon.HasRibbon:
                    if (afterRibbon.HasRibbon) added++;
                    else removed++;
                    break;
                case RibbonValueType.Byte when beforeRibbon.RibbonCount != afterRibbon.RibbonCount:
                    var delta = afterRibbon.RibbonCount - beforeRibbon.RibbonCount;
                    if (delta > 0) added += delta;
                    else removed += -delta;
                    break;
            }
        }

        if (added > 0 || removed > 0)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Cosmetic,
                "Ribbons",
                null,
                $"+{added} / -{removed}"));
        }
    }

    private static void AddInternal(PKM b, PKM a, List<LegalizationChange> changes)
    {
        if (b.Format >= 3 && a.Format >= 3 && b.PID != a.PID)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Internal, "PID",
                b.PID.ToString("X8", CultureInfo.InvariantCulture),
                a.PID.ToString("X8", CultureInfo.InvariantCulture)));
        }

        if (b.Format >= 6 && a.Format >= 6 && b.EncryptionConstant != a.EncryptionConstant)
        {
            changes.Add(new LegalizationChange(
                LegalizationChangeCategory.Internal, "Encryption Constant",
                b.EncryptionConstant.ToString("X8", CultureInfo.InvariantCulture),
                a.EncryptionConstant.ToString("X8", CultureInfo.InvariantCulture)));
        }
    }

    private static void AddIntDiff(
        List<LegalizationChange> changes, LegalizationChangeCategory category,
        string label, int before, int after)
    {
        if (before == after)
        {
            return;
        }

        changes.Add(new LegalizationChange(
            category, label,
            before.ToString(CultureInfo.InvariantCulture),
            after.ToString(CultureInfo.InvariantCulture)));
    }

    private static string SafeSpecies(ushort species)
    {
        var names = GameInfo.Strings.specieslist;
        return species < names.Length && !string.IsNullOrWhiteSpace(names[species])
            ? names[species]
            : $"#{species}";
    }

    private static string SafeMove(ushort moveId)
    {
        if (moveId == 0)
        {
            return "—";
        }

        var names = GameInfo.Strings.movelist;
        return moveId < names.Length && !string.IsNullOrWhiteSpace(names[moveId])
            ? names[moveId]
            : $"#{moveId}";
    }

    private static string SafeItem(PKM pkm)
    {
        var itemId = pkm.HeldItem;
        if (itemId <= 0)
        {
            return "—";
        }

        var names = pkm.Format >= 2
            ? GameInfo.Strings.GetItemStrings(pkm.Context, pkm.Version)
            : GameInfo.Strings.itemlist;
        return (uint)itemId < (uint)names.Length && !string.IsNullOrWhiteSpace(names[itemId])
            ? names[itemId]
            : $"#{itemId}";
    }

    private static string FormatPokerus(PKM pk)
    {
        if (pk.PokerusStrain <= 0)
        {
            return "None";
        }

        return pk.PokerusDays > 0
            ? $"Infected (S{pk.PokerusStrain}, {pk.PokerusDays}d)"
            : $"Cured (S{pk.PokerusStrain})";
    }

    private static string SafeAbility(int abilityId)
    {
        var names = GameInfo.Strings.abilitylist;
        return (uint)abilityId < (uint)names.Length && !string.IsNullOrWhiteSpace(names[abilityId])
            ? names[abilityId]
            : $"#{abilityId}";
    }

    private static string SafeNature(int natureId)
    {
        var names = GameInfo.Strings.natures;
        return (uint)natureId < (uint)names.Length && !string.IsNullOrWhiteSpace(names[natureId])
            ? names[natureId]
            : $"#{natureId}";
    }

    private static string FormatGender(byte gender) => gender switch
    {
        0 => "♂",
        1 => "♀",
        2 => "—",
        _ => gender.ToString(CultureInfo.InvariantCulture),
    };

    private static string FormatLanguage(int language) =>
        Enum.IsDefined(typeof(LanguageID), (byte)language)
            ? ((LanguageID)language).ToString()
            : language.ToString(CultureInfo.InvariantCulture);

    private static string FormatBall(byte ball)
    {
        var balls = GameInfo.Strings.balllist;
        return ball < balls.Length && !string.IsNullOrEmpty(balls[ball])
            ? balls[ball]
            : $"(Ball #{ball:000})";
    }

    private static string FormatLocation(PKM pkm, bool isEgg)
    {
        var locId = isEgg ? pkm.EggLocation : pkm.MetLocation;
        return GameInfo.GetLocationName(isEgg, locId, pkm.Format, pkm.Generation, pkm.Version);
    }

    private static string FormatDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";

    private static string FormatAbilitySlot(int abilityNumber) => abilityNumber switch
    {
        1 => "1 (primary)",
        2 => "2 (secondary)",
        4 => "Hidden",
        _ => abilityNumber.ToString(CultureInfo.InvariantCulture),
    };
}
