namespace PokeSaveManager.Core.Rtc;

public enum RtcSupportMode
{
    Unsupported = 0,
    Gen2Gsc = 1,
    Gen3Hoenn = 2,
}

public sealed record RtcCapabilities(
    RtcSupportMode Mode,
    bool IsSupported,
    string ShortBadge,
    string Summary,
    string? UnavailableReason = null);

public sealed record RtcClockValue(int Day, int Hour, int Minute, int Second)
{
    public static readonly string[] WeekdayNames =
    [
        "Sunday",
        "Monday",
        "Tuesday",
        "Wednesday",
        "Thursday",
        "Friday",
        "Saturday",
    ];

    public string FormatDayTime() => $"{Day}d {Hour:D2}:{Minute:D2}:{Second:D2}";

    public string FormatWeekdayTime()
    {
        var idx = ((Day % 7) + 7) % 7;
        return $"{WeekdayNames[idx]} {Hour:D2}:{Minute:D2}:{Second:D2}";
    }
}

public sealed record Gen2RtcState(
    int StartDayOfWeek,
    int StartHour,
    int StartMinute,
    int StartSecond,
    bool DaylightSavingsEnabled,
    bool ResetPending,
    ushort ResetPassword,
    bool HasEmulatorFooter)
{
    public string FormattedStartTime =>
        new RtcClockValue(StartDayOfWeek, StartHour, StartMinute, StartSecond).FormatWeekdayTime();

    public string FormattedResetPassword => ResetPassword.ToString("D5");
}

public sealed record Gen3RtcState(
    RtcClockValue Offset,
    RtcClockValue LastBerryUpdate,
    ushort LastDailyEventDay);

public sealed record RtcSnapshot(
    RtcCapabilities Capabilities,
    Gen2RtcState? Gen2,
    Gen3RtcState? Gen3);
