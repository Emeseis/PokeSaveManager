using PKHeX.Core;
using PokeSaveManager.Core.Rtc;
using Xunit;

namespace PokeSaveManager.Core.Tests;

public sealed class RtcServiceTests
{
    private readonly RtcService _service = new();

    private static SaveFile LoadFixture(string fileName)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fileName);
        return SaveUtil.GetSaveFile(bytes)
            ?? throw new InvalidOperationException($"Could not load fixture '{fileName}'.");
    }

    [Fact]
    public void GetCapabilities_Null_IsUnsupported()
    {
        var caps = _service.GetCapabilities(null);
        Assert.False(caps.IsSupported);
        Assert.Equal(RtcSupportMode.Unsupported, caps.Mode);
        Assert.False(string.IsNullOrWhiteSpace(caps.UnavailableReason));
    }

    [Theory]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav", RtcSupportMode.Gen2Gsc)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", RtcSupportMode.Gen2Gsc)]
    [InlineData("POKEMON RUBY_AXVE-0.sav", RtcSupportMode.Gen3Hoenn)]
    [InlineData("POKEMON SAPP_AXPE-0.sav", RtcSupportMode.Gen3Hoenn)]
    [InlineData("POKEMON EMER_BPEE-0.sav", RtcSupportMode.Gen3Hoenn)]
    public void GetCapabilities_SupportedSaves_ReturnsExpectedMode(string fileName, RtcSupportMode expected)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);

        Assert.True(caps.IsSupported);
        Assert.Equal(expected, caps.Mode);
        Assert.Null(caps.UnavailableReason);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("POKEMON YELLOW-0.sav")]
    [InlineData("POKEMON FIRE_BPRE-0.sav")]
    [InlineData("POKEMON LEAF_BPGE-0.sav")]
    [InlineData("Manaphy Pearl.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Pokemon Heart Gold  (JP)old.sav")]
    [InlineData("Black - Full Completion.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void GetCapabilities_UnsupportedSaves_ReturnsUnsupportedWithReason(string fileName)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);

        Assert.False(caps.IsSupported);
        Assert.Equal(RtcSupportMode.Unsupported, caps.Mode);
        Assert.False(string.IsNullOrWhiteSpace(caps.UnavailableReason));
    }

    [Theory]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    public void Gen2_ReadEditResetAndRoundTrip_PreservesChecksumsAndFooter(string fileName)
    {
        var sav = LoadFixture(fileName);
        var initial = _service.Read(sav);

        Assert.NotNull(initial.Gen2);
        Assert.Equal(5, initial.Gen2.FormattedResetPassword.Length);
        Assert.True(initial.Gen2.HasEmulatorFooter);

        _service.UpdateGen2(sav, startDayOfWeek: 3, hour: 14, minute: 25, second: 36, dstEnabled: true);
        _service.SetGen2ResetFlag(sav, triggerReset: true);

        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var after = _service.Read(reloaded);
        Assert.NotNull(after.Gen2);
        Assert.Equal(3, after.Gen2.StartDayOfWeek);
        Assert.Equal(14, after.Gen2.StartHour);
        Assert.Equal(25, after.Gen2.StartMinute);
        Assert.Equal(36, after.Gen2.StartSecond);
        Assert.True(after.Gen2.DaylightSavingsEnabled);
        Assert.True(after.Gen2.ResetPending);
        Assert.True(after.Gen2.HasEmulatorFooter);

        _service.SetGen2ResetFlag(reloaded, triggerReset: false);
        Assert.False(_service.Read(reloaded).Gen2!.ResetPending);
    }

    [Theory]
    [InlineData("POKEMON RUBY_AXVE-0.sav")]
    [InlineData("POKEMON SAPP_AXPE-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    public void Gen3Hoenn_ReadEditResetSyncAdvanceAndRoundTrip_PreservesChecksums(string fileName)
    {
        var sav = LoadFixture(fileName);
        var initial = _service.Read(sav);
        Assert.NotNull(initial.Gen3);

        _service.UpdateGen3(
            sav,
            new RtcClockValue(120, 8, 15, 30),
            new RtcClockValue(450, 19, 42, 55));

        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var after = _service.Read(reloaded);
        Assert.NotNull(after.Gen3);
        Assert.Equal(new RtcClockValue(120, 8, 15, 30), after.Gen3.Offset);
        Assert.Equal(new RtcClockValue(450, 19, 42, 55), after.Gen3.LastBerryUpdate);
        Assert.Equal(330, after.Gen3.LastBerryUpdate.Day - after.Gen3.Offset.Day);

        _service.AdvanceGen3ElapsedDays(reloaded, 1);
        Assert.Equal(451, _service.Read(reloaded).Gen3!.LastBerryUpdate.Day);

        var emulatorRtc = new RtcClockValue(122, 8, 15, 29);
        _service.AlignGen3Clock(reloaded, emulatorRtc, reset: false);
        Assert.Equal(new RtcClockValue(1, 23, 59, 59), _service.Read(reloaded).Gen3!.LastBerryUpdate);
        Assert.Equal((ushort)1, ((SAV3)reloaded).GetWork(0x40));

        _service.AlignGen3Clock(reloaded, emulatorRtc, reset: true);
        var resetCopy = SaveUtil.GetSaveFile(reloaded.Write().ToArray())!;
        var resetState = _service.Read(resetCopy).Gen3!;
        Assert.Equal(emulatorRtc, resetState.Offset);
        Assert.Equal(new RtcClockValue(0, 0, 0, 0), resetState.LastBerryUpdate);
        Assert.Equal((ushort)0, ((SAV3)resetCopy).GetWork(0x40));
        Assert.True(resetCopy.ChecksumsValid);
    }

    [Fact]
    public void UpdateGen3_ClampsOutOfRangeValues()
    {
        var sav = LoadFixture("POKEMON EMER_BPEE-0.sav");
        _service.UpdateGen3(
            sav,
            new RtcClockValue(-5, 99, 120, -1),
            new RtcClockValue(99999, -2, 60, 61));

        var state = _service.Read(sav).Gen3!;
        Assert.Equal(new RtcClockValue(-5, 23, 59, 0), state.Offset);
        Assert.Equal(new RtcClockValue(RtcService.Gen3MaxDay, 0, 59, 59), state.LastBerryUpdate);
    }
}
