using PKHeX.Core;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Trainer;

public sealed record BadgeState(
    int BitIndex,
    string Name,
    string SpritePath,
    string Region,
    bool IsEarned);

public sealed record TrainerSnapshot(
    string OtName,
    int MaxOtLength,
    ushort Tid16,
    ushort Sid16,
    bool HasSid,
    uint? TrainerShinyValue,
    byte Gender,
    bool HasGender,
    string RivalName,
    bool HasRivalName,
    uint Money,
    uint MaxMoney,
    uint Coins,
    bool HasCoins,
    uint MaxCoins,
    string? ExtraCurrencyLabel,
    uint ExtraCurrencyValue,
    uint ExtraCurrencyMax,
    int PlayedHours,
    int PlayedMinutes,
    int PlayedSeconds,
    int MaxPlayedHours,
    IReadOnlyList<BadgeState> Badges)
{
    public bool UsesSevenDigitId { get; init; }
    public uint DisplayTid { get; init; } = Tid16;
    public uint DisplaySid { get; init; } = Sid16;
    public uint MaxDisplayTid => UsesSevenDigitId ? 999_999u : ushort.MaxValue;
    public uint MaxDisplaySid => UsesSevenDigitId ? 4_294u : ushort.MaxValue;
    public string ProgressTitle { get; init; } = "GYM BADGES";
    public bool UsesAlolaStamps { get; init; }
}

public static class TrainerInfoService
{
    public static bool HasGender(SaveFile save) =>
        save is not (SAV1 or SAV2 { Version: not GameVersion.C });

    public static bool HasSid(SaveFile save) => save.Generation >= 3;

    public static bool HasCoins(SaveFile save) => save is SAV1 or SAV2 or SAV3 or SAV4;

    public static bool HasRivalName(SaveFile save) => save is SAV1 or SAV2 or SAV3FRLG;

    public static int MaxPlayedHours(SaveFile save) => save switch
    {
        SAV1 => byte.MaxValue,
        SAV6 or SAV7 => 999,
        _ => ushort.MaxValue,
    };

    public static bool UsesSevenDigitId(SaveFile save) =>
        save.GetTrainerIDFormat() == TrainerIDFormat.SixDigit;

    public static uint? GetTrainerShinyValue(SaveFile save)
    {
        if (save.Generation < 3)
        {
            return null;
        }

        var shift = save.Generation >= 6 ? 4 : 3;
        return (uint)(save.SID16 ^ save.TID16) >> shift;
    }

    public static TrainerSnapshot GetSnapshot(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);

        var (extraLabel, extraValue, extraMax) = GetExtraCurrency(save);
        var usesSevenDigitId = UsesSevenDigitId(save);
        var usesAlolaStamps = save is SAV7;
        return new TrainerSnapshot(
            OtName: save.OT,
            MaxOtLength: save.MaxStringLengthTrainer,
            Tid16: save.TID16,
            Sid16: save.SID16,
            HasSid: HasSid(save),
            TrainerShinyValue: GetTrainerShinyValue(save),
            Gender: save.Gender,
            HasGender: HasGender(save),
            RivalName: GetRivalName(save),
            HasRivalName: HasRivalName(save),
            Money: save.Money,
            MaxMoney: (uint)save.MaxMoney,
            Coins: GetCoins(save),
            HasCoins: HasCoins(save),
            MaxCoins: (uint)save.MaxCoins,
            ExtraCurrencyLabel: extraLabel,
            ExtraCurrencyValue: extraValue,
            ExtraCurrencyMax: extraMax,
            PlayedHours: save.PlayedHours,
            PlayedMinutes: save.PlayedMinutes,
            PlayedSeconds: save.PlayedSeconds,
            MaxPlayedHours: MaxPlayedHours(save),
            Badges: GetBadgeStates(save))
        {
            UsesSevenDigitId = usesSevenDigitId,
            DisplayTid = usesSevenDigitId ? save.DisplayTID : save.TID16,
            DisplaySid = usesSevenDigitId ? save.DisplaySID : save.SID16,
            ProgressTitle = usesAlolaStamps ? "ALOLA STAMPS" : "GYM BADGES",
            UsesAlolaStamps = usesAlolaStamps,
        };
    }

    public static int SetOtName(SaveSession session, string newName, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var trimmed = (newName ?? string.Empty).Trim();
        if (trimmed.Length > save.MaxStringLengthTrainer)
        {
            trimmed = trimmed[..save.MaxStringLengthTrainer];
        }

        var oldName = save.OT;
        if (oldName == trimmed)
        {
            return 0;
        }

        save.OT = trimmed;
        if (oldName == save.OT)
        {
            return 0;
        }

        var synced = 0;
        if (syncOwnedPokemon)
        {
            synced = SyncPokemon(
                save,
                pkm => IsOtMatch(pkm, save.ID32, oldName, save.Gender),
                pkm => pkm.OriginalTrainerName = save.OT,
                pkm => IsHtMatch(pkm, oldName, oldGender: null),
                pkm => pkm.HandlingTrainerName = save.OT);
        }

        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static int SetTid(SaveSession session, ushort tid, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var oldId32 = save.ID32;
        if (save.TID16 == tid)
        {
            return 0;
        }

        save.TID16 = tid;
        var synced = syncOwnedPokemon ? SyncOtidToPokemon(save, oldId32) : 0;
        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static int SetSid(SaveSession session, ushort sid, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!HasSid(save) || save.SID16 == sid)
        {
            return 0;
        }

        var oldId32 = save.ID32;
        save.SID16 = sid;
        var synced = syncOwnedPokemon ? SyncOtidToPokemon(save, oldId32) : 0;
        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static int SetDisplayTid(SaveSession session, uint displayTid, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!UsesSevenDigitId(save))
        {
            return SetTid(session, (ushort)Math.Min(displayTid, ushort.MaxValue), syncOwnedPokemon);
        }

        var clampedTid = Math.Min(displayTid, 999_999u);
        var sid = save.DisplaySID;
        var combined = (ulong)sid * 1_000_000ul + clampedTid;
        if (combined > uint.MaxValue)
        {
            clampedTid = (uint)(uint.MaxValue - (ulong)sid * 1_000_000ul);
        }

        var oldId32 = save.ID32;
        var newId32 = (uint)((ulong)sid * 1_000_000ul + clampedTid);
        if (oldId32 == newId32)
        {
            return 0;
        }

        save.ID32 = newId32;
        var synced = syncOwnedPokemon ? SyncOtidToPokemon(save, oldId32) : 0;
        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static int SetDisplaySid(SaveSession session, uint displaySid, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!UsesSevenDigitId(save))
        {
            return SetSid(session, (ushort)Math.Min(displaySid, ushort.MaxValue), syncOwnedPokemon);
        }

        var clampedSid = Math.Min(displaySid, 4_294u);
        var tid = save.DisplayTID;
        var combined = (ulong)clampedSid * 1_000_000ul + tid;
        if (combined > uint.MaxValue)
        {
            tid = (uint)(uint.MaxValue - (ulong)clampedSid * 1_000_000ul);
        }

        var oldId32 = save.ID32;
        var newId32 = (uint)((ulong)clampedSid * 1_000_000ul + tid);
        if (oldId32 == newId32)
        {
            return 0;
        }

        save.ID32 = newId32;
        var synced = syncOwnedPokemon ? SyncOtidToPokemon(save, oldId32) : 0;
        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static int SetGender(SaveSession session, byte gender, bool syncOwnedPokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!HasGender(save))
        {
            return 0;
        }

        var normalized = gender == 0 ? (byte)0 : (byte)1;
        var oldGender = save.Gender;
        if (oldGender == normalized)
        {
            return 0;
        }

        save.Gender = normalized;
        var synced = 0;
        if (syncOwnedPokemon)
        {
            synced = SyncPokemon(
                save,
                pkm => IsOtMatch(pkm, save.ID32, save.OT, oldGender),
                pkm => pkm.OriginalTrainerGender = normalized,
                pkm => IsHtMatch(pkm, save.OT, oldGender),
                pkm => pkm.HandlingTrainerGender = normalized);
        }

        session.ApplyParseSettings();
        session.MarkDirty();
        return synced;
    }

    public static void SetRivalName(SaveSession session, string name)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!HasRivalName(save))
        {
            return;
        }

        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length > save.MaxStringLengthTrainer)
        {
            trimmed = trimmed[..save.MaxStringLengthTrainer];
        }

        switch (save)
        {
            case SAV1 sav1:
                sav1.RivalName = trimmed;
                break;
            case SAV2 sav2:
                sav2.RivalName = trimmed;
                break;
            case SAV3FRLG sav3FrLg:
                sav3FrLg.RivalName = trimmed;
                break;
            default:
                return;
        }

        session.MarkDirty();
    }

    public static void SetMoney(SaveSession session, uint amount)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var clamped = Math.Min(amount, (uint)save.MaxMoney);
        if (save.Money == clamped)
        {
            return;
        }

        save.Money = clamped;
        session.MarkDirty();
    }

    public static void SetCoins(SaveSession session, uint amount)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        if (!HasCoins(save))
        {
            return;
        }

        var clamped = Math.Min(amount, (uint)save.MaxCoins);
        if (GetCoins(save) == clamped)
        {
            return;
        }

        switch (save)
        {
            case SAV1 sav1:
                sav1.Coin = clamped;
                break;
            case SAV2 sav2:
                sav2.Coin = clamped;
                break;
            case SAV3 sav3:
                sav3.Coin = clamped;
                break;
            case SAV4 sav4:
                sav4.Coin = clamped;
                break;
            default:
                return;
        }

        session.MarkDirty();
    }

    public static void SetExtraCurrency(SaveSession session, uint amount)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        switch (save)
        {
            case SAV3E sav3E:
                sav3E.SmallBlock.BP = (ushort)Math.Min(amount, 9999u);
                break;
            case SAV4HGSS hgss:
                hgss.Pokeathlon.Points = Math.Min(amount, Pokeathlon4.MaxPoints);
                break;
            case SAV5 sav5:
                sav5.BattleSubway.BP = (int)Math.Min(amount, 9999u);
                break;
            case SAV6XY sav6Xy:
                sav6Xy.Misc.BP = (int)Math.Min(amount, 9999u);
                break;
            case SAV6AO sav6Ao:
                sav6Ao.Misc.BP = (int)Math.Min(amount, 9999u);
                break;
            case SAV7 sav7:
                sav7.Misc.BP = Math.Min(amount, 9999u);
                break;
            default:
                return;
        }

        session.MarkDirty();
    }

    public static void SetPlaytime(SaveSession session, int hours, int minutes, int seconds)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var clampedHours = Math.Clamp(hours, 0, MaxPlayedHours(save));
        var clampedMinutes = Math.Clamp(minutes, 0, 59);
        var clampedSeconds = Math.Clamp(seconds, 0, 59);

        save.PlayedHours = clampedHours;
        save.PlayedMinutes = clampedMinutes;
        save.PlayedSeconds = clampedSeconds;

        if (save is SAV1 sav1 && clampedHours < byte.MaxValue)
        {
            sav1.PlayedMaximum = false;
        }

        session.MarkDirty();
    }

    public static void ResetPlaytime(SaveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        save.PlayedHours = 0;
        save.PlayedMinutes = 0;
        save.PlayedSeconds = 0;
        if (save is SAV1 sav1)
        {
            sav1.PlayedMaximum = false;
            sav1.PlayedFrames = 0;
        }

        session.MarkDirty();
    }

    public static IReadOnlyList<BadgeState> GetBadgeStates(SaveFile save)
    {
        var defs = TrainerBadgeData.GetBadgesForSave(save);
        if (defs.Count == 0)
        {
            return [];
        }

        var mask = GetBadgeBitmask(save);
        var result = new List<BadgeState>(defs.Count);
        foreach (var def in defs)
        {
            result.Add(new BadgeState(
                BitIndex: def.BitIndex,
                Name: def.Name,
                SpritePath: def.SpriteIndex > 0 ? SpritePaths.GetBadgeSprite(def.SpriteIndex) : string.Empty,
                Region: def.Region,
                IsEarned: (mask & (1 << def.BitIndex)) != 0));
        }

        return result;
    }

    public static void ToggleBadge(SaveSession session, int bitIndex)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var defs = TrainerBadgeData.GetBadgesForSave(save);
        if ((uint)bitIndex >= (uint)defs.Count)
        {
            return;
        }

        var current = GetBadgeBitmask(save);
        SetBadgeBitmask(save, current ^ (1 << bitIndex));
        session.MarkDirty();
    }

    public static void SetAllBadges(SaveSession session, bool earned)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var defs = TrainerBadgeData.GetBadgesForSave(save);
        if (defs.Count == 0)
        {
            return;
        }

        var mask = earned ? (1 << defs.Count) - 1 : 0;
        SetBadgeBitmask(save, mask);
        session.MarkDirty();
    }

    private static int GetBadgeBitmask(SaveFile save) => save switch
    {
        SAV1 sav1 => sav1.Badges,
        SAV2 sav2 => sav2.Badges,
        SAV3 sav3 => sav3.Badges,
        SAV4DP sav4Dp => sav4Dp.Badges,
        SAV4Pt sav4Pt => sav4Pt.Badges,
        SAV4HGSS sav4Hgss => sav4Hgss.Badges | (sav4Hgss.Badges16 << 8),
        SAV5 sav5 => sav5.Misc.Badges,
        SAV6XY sav6Xy => sav6Xy.Misc.Badges,
        SAV6AO sav6Ao => sav6Ao.Misc.Badges,
        SAV7 sav7 => (int)(sav7.Misc.Stamps & 0x7FFFu),
        _ => 0,
    };

    private static void SetBadgeBitmask(SaveFile save, int mask)
    {
        switch (save)
        {
            case SAV1 sav1:
                sav1.Badges = mask & 0xFF;
                break;
            case SAV2 sav2:
                sav2.Badges = mask & 0xFFFF;
                break;
            case SAV3 sav3:
                sav3.Badges = mask & 0xFF;
                break;
            case SAV4DP sav4Dp:
                sav4Dp.Badges = (byte)(mask & 0xFF);
                break;
            case SAV4Pt sav4Pt:
                sav4Pt.Badges = (byte)(mask & 0xFF);
                break;
            case SAV4HGSS sav4Hgss:
                sav4Hgss.Badges = (byte)(mask & 0xFF);
                sav4Hgss.Badges16 = (mask >> 8) & 0xFF;
                break;
            case SAV5 sav5:
                sav5.Misc.Badges = mask & 0xFF;
                break;
            case SAV6XY sav6Xy:
                sav6Xy.Misc.Badges = mask & 0xFF;
                break;
            case SAV6AO sav6Ao:
                sav6Ao.Misc.Badges = mask & 0xFF;
                break;
            case SAV7 sav7:
                sav7.Misc.Stamps = (sav7.Misc.Stamps & ~0x7FFFu) | ((uint)mask & 0x7FFFu);
                break;
        }
    }

    private static string GetRivalName(SaveFile save) => save switch
    {
        SAV1 sav1 => sav1.RivalName,
        SAV2 sav2 => sav2.RivalName,
        SAV3FRLG sav3FrLg => sav3FrLg.RivalName,
        _ => string.Empty,
    };

    private static uint GetCoins(SaveFile save) => save switch
    {
        SAV1 sav1 => sav1.Coin,
        SAV2 sav2 => sav2.Coin,
        SAV3 sav3 => sav3.Coin,
        SAV4 sav4 => sav4.Coin,
        _ => 0u,
    };

    private static (string? Label, uint Value, uint Max) GetExtraCurrency(SaveFile save) => save switch
    {
        SAV3E sav3E => ("Battle Frontier BP", sav3E.SmallBlock.BP, 9999u),
        SAV4HGSS hgss => ("Pokéathlon Pts", hgss.Pokeathlon.Points, Pokeathlon4.MaxPoints),
        SAV5 sav5 => ("Battle Subway BP", (uint)Math.Max(0, sav5.BattleSubway.BP), 9999u),
        SAV6XY sav6Xy => ("Battle Maison BP", (uint)Math.Clamp(sav6Xy.Misc.BP, 0, 9999), 9999u),
        SAV6AO sav6Ao => ("Battle Maison BP", (uint)Math.Clamp(sav6Ao.Misc.BP, 0, 9999), 9999u),
        SAV7 sav7 => ("Battle Tree BP", Math.Min(sav7.Misc.BP, 9999u), 9999u),
        _ => (null, 0u, 0u),
    };

    private static int SyncOtidToPokemon(SaveFile save, uint oldId32)
    {
        if (save.ID32 == oldId32)
        {
            return 0;
        }

        var newTid = save.TID16;
        var newSid = save.SID16;
        return SyncPokemon(
            save,
            pkm => IsOtMatch(pkm, oldId32, save.OT, save.Gender),
            pkm =>
            {
                pkm.TID16 = newTid;
                pkm.SID16 = newSid;
            });
    }

    private static int SyncPokemon(
        SaveFile save,
        Func<PKM, bool> isOtMatch,
        Action<PKM> otMutate,
        Func<PKM, bool>? isHtMatch = null,
        Action<PKM>? htMutate = null)
    {
        var count = 0;

        for (var i = 0; i < save.PartyCount; i++)
        {
            var pkm = save.GetPartySlotAtIndex(i);
            if (!ApplySync(pkm, isOtMatch, otMutate, isHtMatch, htMutate))
            {
                continue;
            }

            pkm.RefreshChecksum();
            save.SetPartySlotAtIndex(pkm, i, EntityImportSettings.None);
            count++;
        }

        for (var box = 0; box < save.BoxCount; box++)
        {
            for (var slot = 0; slot < save.BoxSlotCount; slot++)
            {
                var pkm = save.GetBoxSlotAtIndex(box, slot);
                if (!ApplySync(pkm, isOtMatch, otMutate, isHtMatch, htMutate))
                {
                    continue;
                }

                pkm.RefreshChecksum();
                save.SetBoxSlotAtIndex(pkm, box, slot, EntityImportSettings.None);
                count++;
            }
        }

        return count;
    }

    private static bool ApplySync(
        PKM pkm,
        Func<PKM, bool> isOtMatch,
        Action<PKM> otMutate,
        Func<PKM, bool>? isHtMatch,
        Action<PKM>? htMutate)
    {
        var changed = false;
        if (isOtMatch(pkm))
        {
            otMutate(pkm);
            changed = true;
        }

        if (isHtMatch?.Invoke(pkm) == true && htMutate is not null)
        {
            htMutate(pkm);
            changed = true;
        }

        return changed;
    }

    private static bool IsOtMatch(PKM pkm, uint id32, string ot, byte gender) =>
        pkm.Species != 0 &&
        pkm.ID32 == id32 &&
        pkm.OriginalTrainerName == ot &&
        (pkm.Format <= 2 || pkm.OriginalTrainerGender == gender);

    private static bool IsHtMatch(PKM pkm, string htName, byte? oldGender) =>
        pkm.Species != 0 &&
        pkm.CurrentHandler == 1 &&
        pkm.HandlingTrainerName == htName &&
        (oldGender is null || pkm.HandlingTrainerGender == oldGender);
}
