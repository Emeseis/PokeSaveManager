using PKHeX.Core;

namespace PokeSaveManager.Core.Rtc;

public sealed class RtcService
{
    public const int Gen3MaxDay = 65535;

    public RtcCapabilities GetCapabilities(SaveFile? save) => save switch
    {
        null => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Needs Save",
            Summary: "Open a save in Saves tab first",
            UnavailableReason: "Open a save in the Saves tab to inspect or edit RTC."),

        SAV2 => new RtcCapabilities(
            RtcSupportMode.Gen2Gsc,
            IsSupported: true,
            ShortBadge: "Gen 2 RTC",
            Summary: "GSC Start Time, DST & Reset Password"),

        SAV3 { SmallBlock: ISaveBlock3SmallHoenn } => new RtcCapabilities(
            RtcSupportMode.Gen3Hoenn,
            IsSupported: true,
            ShortBadge: "Gen 3 RSE",
            Summary: "Hoenn Initial & Elapsed RTC"),

        SAV1 => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Gen 2/RSE",
            Summary: "Not available in Gen 1",
            UnavailableReason: "Generation 1 (Red/Blue/Yellow) has no Real-Time Clock."),

        SAV3FRLG => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Gen 2/RSE",
            Summary: "Not available in FRLG",
            UnavailableReason: "FireRed and LeafGreen do not have a Real-Time Clock."),

        SAV4 => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Gen 2/RSE",
            Summary: "Uses DS system clock",
            UnavailableReason: "Generation 4 uses the Nintendo DS system clock directly."),

        SAV5 => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Gen 2/RSE",
            Summary: "Uses DS system clock",
            UnavailableReason: "Generation 5 uses the Nintendo DS system clock directly."),

        _ => new RtcCapabilities(
            RtcSupportMode.Unsupported,
            IsSupported: false,
            ShortBadge: "Gen 2/RSE",
            Summary: "Not supported for this save",
            UnavailableReason: "This save file does not expose an editable RTC block."),
    };

    public RtcSnapshot Read(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var caps = GetCapabilities(save);

        if (save is SAV2 sav2)
        {
            var offsets = new SAV2Offsets(sav2);
            var dstOfs = offsets.DaylightSavings;
            var dstEnabled = (sav2.Data[dstOfs] & 0x80) != 0;
            var startDay = sav2.Data[dstOfs + 2] % 7;
            var startHour = Math.Clamp((int)sav2.Data[dstOfs + 3], 0, 23);
            var startMinute = Math.Clamp((int)sav2.Data[dstOfs + 4], 0, 59);
            var startSecond = Math.Clamp((int)sav2.Data[dstOfs + 5], 0, 59);
            var resetPending = (sav2.Data[offsets.RTCFlags] & 0x80) != 0;

            var gen2 = new Gen2RtcState(
                StartDayOfWeek: startDay,
                StartHour: startHour,
                StartMinute: startMinute,
                StartSecond: startSecond,
                DaylightSavingsEnabled: dstEnabled,
                ResetPending: resetPending,
                ResetPassword: sav2.ResetKey,
                HasEmulatorFooter: sav2.Metadata.HasFooter);

            return new RtcSnapshot(caps, gen2, null);
        }

        if (save is SAV3 { SmallBlock: ISaveBlock3SmallHoenn hoenn })
        {
            var ci = hoenn.ClockInitial;
            var ce = hoenn.ClockElapsed;
            var initial = new RtcClockValue(
                Math.Clamp(ci.Day, 0, Gen3MaxDay),
                Math.Clamp(ci.Hour, 0, 23),
                Math.Clamp(ci.Minute, 0, 59),
                Math.Clamp(ci.Second, 0, 59));
            var elapsed = new RtcClockValue(
                Math.Clamp(ce.Day, 0, Gen3MaxDay),
                Math.Clamp(ce.Hour, 0, 23),
                Math.Clamp(ce.Minute, 0, 59),
                Math.Clamp(ce.Second, 0, 59));

            var gen3 = new Gen3RtcState(initial, elapsed, elapsed.Day - initial.Day);
            return new RtcSnapshot(caps, null, gen3);
        }

        return new RtcSnapshot(caps, null, null);
    }

    public void UpdateGen2(
        SaveFile save,
        int startDayOfWeek,
        int hour,
        int minute,
        int second,
        bool dstEnabled)
    {
        ArgumentNullException.ThrowIfNull(save);
        if (save is not SAV2 sav2)
        {
            throw new InvalidOperationException("Gen 2 RTC editing is only supported on Gold, Silver, and Crystal saves.");
        }

        var offsets = new SAV2Offsets(sav2);
        var dstOfs = offsets.DaylightSavings;
        var currentDst = sav2.Data[dstOfs];
        sav2.Data[dstOfs] = dstEnabled ? (byte)(currentDst | 0x80) : (byte)(currentDst & 0x7F);
        sav2.Data[dstOfs + 2] = (byte)Math.Clamp(startDayOfWeek, 0, 6);
        sav2.Data[dstOfs + 3] = (byte)Math.Clamp(hour, 0, 23);
        sav2.Data[dstOfs + 4] = (byte)Math.Clamp(minute, 0, 59);
        sav2.Data[dstOfs + 5] = (byte)Math.Clamp(second, 0, 59);
    }

    public void SetGen2ResetFlag(SaveFile save, bool triggerReset)
    {
        ArgumentNullException.ThrowIfNull(save);
        if (save is not SAV2 sav2)
        {
            throw new InvalidOperationException("Gen 2 RTC reset is only supported on Gold, Silver, and Crystal saves.");
        }

        if (triggerReset)
        {
            sav2.ResetRTC();
        }
        else
        {
            var offsets = new SAV2Offsets(sav2);
            sav2.Data[offsets.RTCFlags] &= 0x7F;
        }
    }

    public void ResetGen2(SaveFile save, bool triggerInGameReset = true)
    {
        UpdateGen2(save, 0, 0, 0, 0, dstEnabled: false);
        SetGen2ResetFlag(save, triggerInGameReset);
    }

    public void UpdateGen3(SaveFile save, RtcClockValue initial, RtcClockValue elapsed)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(elapsed);

        if (save is not SAV3 { SmallBlock: ISaveBlock3SmallHoenn hoenn })
        {
            throw new InvalidOperationException("Gen 3 RTC editing is only supported on Ruby, Sapphire, and Emerald saves.");
        }

        var ci = hoenn.ClockInitial;
        ci.Day = Math.Clamp(initial.Day, 0, Gen3MaxDay);
        ci.Hour = Math.Clamp(initial.Hour, 0, 23);
        ci.Minute = Math.Clamp(initial.Minute, 0, 59);
        ci.Second = Math.Clamp(initial.Second, 0, 59);
        hoenn.ClockInitial = ci;

        var ce = hoenn.ClockElapsed;
        ce.Day = Math.Clamp(elapsed.Day, 0, Gen3MaxDay);
        ce.Hour = Math.Clamp(elapsed.Hour, 0, 23);
        ce.Minute = Math.Clamp(elapsed.Minute, 0, 59);
        ce.Second = Math.Clamp(elapsed.Second, 0, 59);
        hoenn.ClockElapsed = ce;
    }

    public void ResetGen3(SaveFile save) =>
        UpdateGen3(save, new RtcClockValue(0, 0, 0, 0), new RtcClockValue(0, 0, 0, 0));

    public void SyncGen3ElapsedToInitial(SaveFile save)
    {
        var snapshot = Read(save);
        if (snapshot.Gen3 is null)
        {
            throw new InvalidOperationException("Gen 3 RTC sync is only supported on Ruby, Sapphire, and Emerald saves.");
        }

        UpdateGen3(save, snapshot.Gen3.Initial, snapshot.Gen3.Initial);
    }

    public void AdvanceGen3ElapsedDays(SaveFile save, int deltaDays)
    {
        var snapshot = Read(save);
        if (snapshot.Gen3 is null)
        {
            throw new InvalidOperationException("Gen 3 RTC advance is only supported on Ruby, Sapphire, and Emerald saves.");
        }

        var nextDay = Math.Clamp(snapshot.Gen3.Elapsed.Day + deltaDays, 0, Gen3MaxDay);
        var updatedElapsed = snapshot.Gen3.Elapsed with { Day = nextDay };
        UpdateGen3(save, snapshot.Gen3.Initial, updatedElapsed);
    }
}
