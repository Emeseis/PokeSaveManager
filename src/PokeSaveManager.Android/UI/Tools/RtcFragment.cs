using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Rtc;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class RtcFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnBack;
    private TextView? _tvModeBadge;
    private TextView? _btnResetTop;
    private TextView? _tvFooter;
    private TextView? _tvUnsupported;

    private LinearLayout? _llGen2;
    private TextView? _tvGen2StartValue;
    private TextView? _btnGen2Day;
    private TextView? _btnGen2Hour;
    private TextView? _btnGen2Min;
    private TextView? _btnGen2Sec;
    private TextView? _btnGen2Dst;
    private TextView? _tvGen2FooterNote;
    private TextView? _tvGen2Password;
    private TextView? _tvGen2ResetStatus;
    private TextView? _btnGen2ToggleResetFlag;

    private LinearLayout? _llGen3;
    private TextView? _tvGen3InitValue;
    private TextView? _tvGen3ElapValue;
    private TextView? _tvGen3Delta;
    private TextView? _btnInitDay;
    private TextView? _btnInitHour;
    private TextView? _btnInitMin;
    private TextView? _btnInitSec;
    private TextView? _btnElapDay;
    private TextView? _btnElapHour;
    private TextView? _btnElapMin;
    private TextView? _btnElapSec;
    private TextView? _btnSyncElapsed;
    private TextView? _btnAdvanceDay;
    private TextView? _btnResetGen3;

    private RtcSnapshot? _snapshot;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_rtc, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnRtcBack);
        _tvModeBadge = view.FindViewById<TextView>(Resource.Id.tvRtcModeBadge);
        _btnResetTop = view.FindViewById<TextView>(Resource.Id.btnRtcResetTop);
        _tvFooter = view.FindViewById<TextView>(Resource.Id.tvRtcFooter);
        _tvUnsupported = view.FindViewById<TextView>(Resource.Id.tvRtcUnsupported);

        _llGen2 = view.FindViewById<LinearLayout>(Resource.Id.llRtcGen2Container);
        _tvGen2StartValue = view.FindViewById<TextView>(Resource.Id.tvRtcGen2StartValue);
        _btnGen2Day = view.FindViewById<TextView>(Resource.Id.btnRtcGen2Day);
        _btnGen2Hour = view.FindViewById<TextView>(Resource.Id.btnRtcGen2Hour);
        _btnGen2Min = view.FindViewById<TextView>(Resource.Id.btnRtcGen2Min);
        _btnGen2Sec = view.FindViewById<TextView>(Resource.Id.btnRtcGen2Sec);
        _btnGen2Dst = view.FindViewById<TextView>(Resource.Id.btnRtcGen2Dst);
        _tvGen2FooterNote = view.FindViewById<TextView>(Resource.Id.tvRtcGen2FooterNote);
        _tvGen2Password = view.FindViewById<TextView>(Resource.Id.tvRtcGen2Password);
        _tvGen2ResetStatus = view.FindViewById<TextView>(Resource.Id.tvRtcGen2ResetStatus);
        _btnGen2ToggleResetFlag = view.FindViewById<TextView>(Resource.Id.btnRtcGen2ToggleResetFlag);

        _llGen3 = view.FindViewById<LinearLayout>(Resource.Id.llRtcGen3Container);
        _tvGen3InitValue = view.FindViewById<TextView>(Resource.Id.tvRtcGen3InitValue);
        _tvGen3ElapValue = view.FindViewById<TextView>(Resource.Id.tvRtcGen3ElapValue);
        _tvGen3Delta = view.FindViewById<TextView>(Resource.Id.tvRtcGen3Delta);
        _btnInitDay = view.FindViewById<TextView>(Resource.Id.btnRtcInitDay);
        _btnInitHour = view.FindViewById<TextView>(Resource.Id.btnRtcInitHour);
        _btnInitMin = view.FindViewById<TextView>(Resource.Id.btnRtcInitMin);
        _btnInitSec = view.FindViewById<TextView>(Resource.Id.btnRtcInitSec);
        _btnElapDay = view.FindViewById<TextView>(Resource.Id.btnRtcElapDay);
        _btnElapHour = view.FindViewById<TextView>(Resource.Id.btnRtcElapHour);
        _btnElapMin = view.FindViewById<TextView>(Resource.Id.btnRtcElapMin);
        _btnElapSec = view.FindViewById<TextView>(Resource.Id.btnRtcElapSec);
        _btnSyncElapsed = view.FindViewById<TextView>(Resource.Id.btnRtcSyncElapsed);
        _btnAdvanceDay = view.FindViewById<TextView>(Resource.Id.btnRtcAdvanceDay);
        _btnResetGen3 = view.FindViewById<TextView>(Resource.Id.btnRtcResetGen3);

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnResetTop is not null) _btnResetTop.Click += (_, _) => ConfirmResetRtc();

        if (_btnGen2Day is not null) _btnGen2Day.Click += (_, _) => PickGen2Weekday();
        if (_btnGen2Hour is not null) _btnGen2Hour.Click += (_, _) => EditGen2Field("Start Hour", s => s.StartHour, 0, 23, (s, v) => (s.StartDayOfWeek, v, s.StartMinute, s.StartSecond, s.DaylightSavingsEnabled));
        if (_btnGen2Min is not null) _btnGen2Min.Click += (_, _) => EditGen2Field("Start Minute", s => s.StartMinute, 0, 59, (s, v) => (s.StartDayOfWeek, s.StartHour, v, s.StartSecond, s.DaylightSavingsEnabled));
        if (_btnGen2Sec is not null) _btnGen2Sec.Click += (_, _) => EditGen2Field("Start Second", s => s.StartSecond, 0, 59, (s, v) => (s.StartDayOfWeek, s.StartHour, s.StartMinute, v, s.DaylightSavingsEnabled));
        if (_btnGen2Dst is not null) _btnGen2Dst.Click += (_, _) => ToggleGen2Dst();
        if (_btnGen2ToggleResetFlag is not null) _btnGen2ToggleResetFlag.Click += (_, _) => ToggleGen2ResetFlag();

        if (_btnInitDay is not null) _btnInitDay.Click += (_, _) => EditGen3Field("Initial Day", true, c => c.Day, 0, RtcService.Gen3MaxDay, (c, v) => c with { Day = v });
        if (_btnInitHour is not null) _btnInitHour.Click += (_, _) => EditGen3Field("Initial Hour", true, c => c.Hour, 0, 23, (c, v) => c with { Hour = v });
        if (_btnInitMin is not null) _btnInitMin.Click += (_, _) => EditGen3Field("Initial Minute", true, c => c.Minute, 0, 59, (c, v) => c with { Minute = v });
        if (_btnInitSec is not null) _btnInitSec.Click += (_, _) => EditGen3Field("Initial Second", true, c => c.Second, 0, 59, (c, v) => c with { Second = v });

        if (_btnElapDay is not null) _btnElapDay.Click += (_, _) => EditGen3Field("Elapsed Day", false, c => c.Day, 0, RtcService.Gen3MaxDay, (c, v) => c with { Day = v });
        if (_btnElapHour is not null) _btnElapHour.Click += (_, _) => EditGen3Field("Elapsed Hour", false, c => c.Hour, 0, 23, (c, v) => c with { Hour = v });
        if (_btnElapMin is not null) _btnElapMin.Click += (_, _) => EditGen3Field("Elapsed Minute", false, c => c.Minute, 0, 59, (c, v) => c with { Minute = v });
        if (_btnElapSec is not null) _btnElapSec.Click += (_, _) => EditGen3Field("Elapsed Second", false, c => c.Second, 0, 59, (c, v) => c with { Second = v });

        if (_btnSyncElapsed is not null) _btnSyncElapsed.Click += (_, _) => SyncGen3Elapsed();
        if (_btnAdvanceDay is not null) _btnAdvanceDay.Click += (_, _) => AdvanceGen3Day();
        if (_btnResetGen3 is not null) _btnResetGen3.Click += (_, _) => ConfirmResetRtc();

        RefreshUi();
        FocusPrimaryControl();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            if (_snapshot?.Capabilities.Mode == RtcSupportMode.Gen2Gsc)
            {
                ToggleGen2Dst();
                return true;
            }

            if (_snapshot?.Capabilities.Mode == RtcSupportMode.Gen3Hoenn)
            {
                AdvanceGen3Day();
                return true;
            }
        }

        if (GamepadInputHelper.IsSwapAction(keyCode) && _snapshot?.Capabilities.IsSupported == true)
        {
            ConfirmResetRtc();
            return true;
        }

        return false;
    }

    private void RefreshUi()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            ShowUnsupported("Open a save in the Saves tab first.");
            return;
        }

        _snapshot = AppSessionHolder.RtcService.Read(session.SaveFile);
        var caps = _snapshot.Capabilities;
        if (_tvModeBadge is not null) _tvModeBadge.Text = caps.ShortBadge;

        if (!caps.IsSupported)
        {
            ShowUnsupported(caps.UnavailableReason ?? "RTC editing is not available for this save.");
            return;
        }

        if (_tvUnsupported is not null) _tvUnsupported.Visibility = ViewStates.Gone;
        if (_btnResetTop is not null) _btnResetTop.Visibility = ViewStates.Visible;

        if (caps.Mode == RtcSupportMode.Gen2Gsc && _snapshot.Gen2 is { } g2)
        {
            if (_llGen2 is not null) _llGen2.Visibility = ViewStates.Visible;
            if (_llGen3 is not null) _llGen3.Visibility = ViewStates.Gone;

            if (_tvGen2StartValue is not null) _tvGen2StartValue.Text = g2.FormattedStartTime;
            if (_btnGen2Day is not null) _btnGen2Day.Text = $"Day: {RtcClockValue.WeekdayNames[g2.StartDayOfWeek][..3]}";
            if (_btnGen2Hour is not null) _btnGen2Hour.Text = $"H: {g2.StartHour:D2}";
            if (_btnGen2Min is not null) _btnGen2Min.Text = $"M: {g2.StartMinute:D2}";
            if (_btnGen2Sec is not null) _btnGen2Sec.Text = $"S: {g2.StartSecond:D2}";
            if (_btnGen2Dst is not null)
            {
                _btnGen2Dst.Text = g2.DaylightSavingsEnabled
                    ? "Daylight Saving Time (DST): ON (X)"
                    : "Daylight Saving Time (DST): OFF (X)";
                if (Context is not null)
                {
                    _btnGen2Dst.SetTextColor(UiHelpers.GetThemeColor(
                        Context,
                        g2.DaylightSavingsEnabled ? Resource.Color.status_legal : Resource.Color.text_secondary));
                }
            }

            if (_tvGen2Password is not null) _tvGen2Password.Text = g2.FormattedResetPassword;
            if (_tvGen2ResetStatus is not null)
            {
                _tvGen2ResetStatus.Text = g2.ResetPending
                    ? "Reset Flag: PENDING (prompts on next boot)"
                    : "Reset Flag: Normal";
                if (Context is not null)
                {
                    _tvGen2ResetStatus.SetTextColor(UiHelpers.GetThemeColor(
                        Context,
                        g2.ResetPending ? Resource.Color.status_fishy : Resource.Color.text_primary));
                }
            }

            if (_btnGen2ToggleResetFlag is not null)
            {
                _btnGen2ToggleResetFlag.Text = g2.ResetPending
                    ? "Clear Pending Reset Flag"
                    : "Flag Clock Reset on Next Boot";
            }

            if (_tvGen2FooterNote is not null)
            {
                _tvGen2FooterNote.Text = g2.HasEmulatorFooter
                    ? "Emulator RTC footer detected and preserved automatically on save."
                    : "No emulator RTC footer detected (raw SRAM save).";
            }

            if (_tvFooter is not null)
            {
                _tvFooter.Text = "A: Edit Field • X: Toggle DST • Y: Reset RTC • B: Hub • Start: Save";
            }
        }
        else if (caps.Mode == RtcSupportMode.Gen3Hoenn && _snapshot.Gen3 is { } g3)
        {
            if (_llGen2 is not null) _llGen2.Visibility = ViewStates.Gone;
            if (_llGen3 is not null) _llGen3.Visibility = ViewStates.Visible;

            if (_tvGen3InitValue is not null) _tvGen3InitValue.Text = g3.Initial.FormatDayTime();
            if (_btnInitDay is not null) _btnInitDay.Text = $"Day: {g3.Initial.Day}";
            if (_btnInitHour is not null) _btnInitHour.Text = $"Hour: {g3.Initial.Hour:D2}";
            if (_btnInitMin is not null) _btnInitMin.Text = $"Min: {g3.Initial.Minute:D2}";
            if (_btnInitSec is not null) _btnInitSec.Text = $"Sec: {g3.Initial.Second:D2}";

            if (_tvGen3ElapValue is not null) _tvGen3ElapValue.Text = g3.Elapsed.FormatDayTime();
            if (_btnElapDay is not null) _btnElapDay.Text = $"Day: {g3.Elapsed.Day}";
            if (_btnElapHour is not null) _btnElapHour.Text = $"Hour: {g3.Elapsed.Hour:D2}";
            if (_btnElapMin is not null) _btnElapMin.Text = $"Min: {g3.Elapsed.Minute:D2}";
            if (_btnElapSec is not null) _btnElapSec.Text = $"Sec: {g3.Elapsed.Second:D2}";

            if (_tvGen3Delta is not null)
            {
                _tvGen3Delta.Text = $"Elapsed - Initial delta: {g3.ElapsedDeltaDays:+#;-#;0} days";
            }

            if (_tvFooter is not null)
            {
                _tvFooter.Text = "A: Edit Field • X: +1 Elapsed Day • Y: Reset Both • B: Hub • Start: Save";
            }
        }
    }

    private void ShowUnsupported(string reason)
    {
        if (_llGen2 is not null) _llGen2.Visibility = ViewStates.Gone;
        if (_llGen3 is not null) _llGen3.Visibility = ViewStates.Gone;
        if (_btnResetTop is not null) _btnResetTop.Visibility = ViewStates.Gone;
        if (_tvUnsupported is not null)
        {
            _tvUnsupported.Text = reason;
            _tvUnsupported.Visibility = ViewStates.Visible;
        }
    }

    private void FocusPrimaryControl()
    {
        if (_snapshot?.Capabilities.Mode == RtcSupportMode.Gen2Gsc)
        {
            _btnGen2Day?.RequestFocus();
        }
        else if (_snapshot?.Capabilities.Mode == RtcSupportMode.Gen3Hoenn)
        {
            _btnInitDay?.RequestFocus();
        }
        else
        {
            _btnBack?.RequestFocus();
        }
    }

    private void PickGen2Weekday()
    {
        if (Context is null || _snapshot?.Gen2 is not { } g2) return;
        var options = RtcClockValue.WeekdayNames
            .Select((name, idx) => new PickerOption(idx, name))
            .ToList();

        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Select Start Weekday",
            options,
            g2.StartDayOfWeek,
            chosen =>
            {
                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                AppSessionHolder.RtcService.UpdateGen2(
                    session.SaveFile,
                    chosen.Id,
                    g2.StartHour,
                    g2.StartMinute,
                    g2.StartSecond,
                    g2.DaylightSavingsEnabled);
                MarkDirtyAndRefresh($"Updated Gen 2 RTC start weekday to {chosen.Name}.");
            });
    }

    private void EditGen2Field(
        string title,
        Func<Gen2RtcState, int> selector,
        int min,
        int max,
        Func<Gen2RtcState, int, (int Day, int Hour, int Min, int Sec, bool Dst)> updater)
    {
        if (Context is null || _snapshot?.Gen2 is not { } g2) return;
        GamepadStepperDialog.Show(
            Context,
            title,
            selector(g2),
            min,
            max,
            newVal =>
            {
                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                var next = updater(g2, newVal);
                AppSessionHolder.RtcService.UpdateGen2(
                    session.SaveFile,
                    next.Day,
                    next.Hour,
                    next.Min,
                    next.Sec,
                    next.Dst);
                MarkDirtyAndRefresh($"Updated Gen 2 RTC {title} to {newVal}.");
            });
    }

    private void ToggleGen2Dst()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _snapshot?.Gen2 is not { } g2) return;

        var nextDst = !g2.DaylightSavingsEnabled;
        AppSessionHolder.RtcService.UpdateGen2(
            session.SaveFile,
            g2.StartDayOfWeek,
            g2.StartHour,
            g2.StartMinute,
            g2.StartSecond,
            nextDst);
        MarkDirtyAndRefresh($"Toggled Gen 2 DST to {(nextDst ? "ON" : "OFF")}.");
    }

    private void ToggleGen2ResetFlag()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _snapshot?.Gen2 is not { } g2) return;

        var nextFlag = !g2.ResetPending;
        AppSessionHolder.RtcService.SetGen2ResetFlag(session.SaveFile, nextFlag);
        MarkDirtyAndRefresh(nextFlag
            ? "Gen 2 RTC reset flag set (game will prompt to set clock on next boot)."
            : "Gen 2 RTC reset flag cleared.");
    }

    private void EditGen3Field(
        string title,
        bool isInitial,
        Func<RtcClockValue, int> selector,
        int min,
        int max,
        Func<RtcClockValue, int, RtcClockValue> updater)
    {
        if (Context is null || _snapshot?.Gen3 is not { } g3) return;
        var target = isInitial ? g3.Initial : g3.Elapsed;
        GamepadStepperDialog.Show(
            Context,
            title,
            selector(target),
            min,
            max,
            newVal =>
            {
                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                var updated = updater(target, newVal);
                AppSessionHolder.RtcService.UpdateGen3(
                    session.SaveFile,
                    isInitial ? updated : g3.Initial,
                    isInitial ? g3.Elapsed : updated);
                MarkDirtyAndRefresh($"Updated Gen 3 RTC {title} to {newVal}.");
            });
    }

    private void SyncGen3Elapsed()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _snapshot?.Gen3 is null) return;

        AppSessionHolder.RtcService.SyncGen3ElapsedToInitial(session.SaveFile);
        MarkDirtyAndRefresh("Synced Gen 3 ClockElapsed to ClockInitial.");
    }

    private void AdvanceGen3Day()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _snapshot?.Gen3 is null) return;

        AppSessionHolder.RtcService.AdvanceGen3ElapsedDays(session.SaveFile, 1);
        MarkDirtyAndRefresh("Advanced Gen 3 ClockElapsed by +1 day.");
    }

    private void ConfirmResetRtc()
    {
        var session = AppSessionHolder.CurrentSession;
        if (Context is null || session is null || _snapshot?.Capabilities.IsSupported != true) return;

        var msg = _snapshot.Capabilities.Mode == RtcSupportMode.Gen2Gsc
            ? "Reset Gen 2 Start Time to Sunday 00:00:00, turn DST off, and flag the game to prompt for a new clock on next boot?"
            : "Reset both ClockInitial and ClockElapsed to 0d 00:00:00?";

        UiHelpers.ShowConfirmationDialog(
            Context,
            "Reset Real-Time Clock",
            msg,
            "Reset",
            "Cancel",
            () =>
            {
                if (_snapshot.Capabilities.Mode == RtcSupportMode.Gen2Gsc)
                {
                    AppSessionHolder.RtcService.ResetGen2(session.SaveFile, triggerInGameReset: true);
                    MarkDirtyAndRefresh("Reset Gen 2 RTC and flagged in-game clock prompt.");
                }
                else
                {
                    AppSessionHolder.RtcService.ResetGen3(session.SaveFile);
                    MarkDirtyAndRefresh("Reset Gen 3 Initial and Elapsed RTC to 0d 00:00:00.");
                }
            });
    }

    private void MarkDirtyAndRefresh(string logMessage)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;

        session.MarkDirty();
        AppSessionHolder.NotifySessionStateChanged();
        Log.Info(LogTag, logMessage);
        RefreshUi();
    }
}
