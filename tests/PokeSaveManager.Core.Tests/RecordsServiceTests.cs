using PKHeX.Core;
using PokeSaveManager.Core.Records;
using Xunit;

namespace PokeSaveManager.Core.Tests;

public sealed class RecordsServiceTests
{
    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Black - Full Completion.sav")]
    public void SetRecordValue_RejectsForeignDescriptorsAndUsesActualStorageLimit(string fixture)
    {
        var save = LoadFixture(fixture);
        var other = LoadFixture(fixture);
        var all = _service.GetAllRecords(save);
        if (save is SAV4Pt)
        {
            Assert.Equal("Steps", all.Single(record => record.Id == 0).Name);
            Assert.Equal("Times Entered Hall of Fame", all.Single(record => record.Id == 73).Name);
        }

        var entry = all.Last();
        Assert.Throws<InvalidOperationException>(() => _service.SetRecordValue(other, entry, uint.MaxValue));
        Assert.Throws<InvalidOperationException>(() => _service.SetRecordValue(save, entry with { RawIndex = -1 }, 0));

        var actual = _service.SetRecordValue(save, entry with { MaxValue = 0 }, uint.MaxValue);
        Assert.Equal(entry.MaxValue, actual);
        Assert.Equal(actual, _service.GetAllRecords(save).Last().Value);
    }

    private readonly RecordsService _service = new();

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
        Assert.Equal(RecordsSupportMode.Unsupported, caps.Mode);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("POKEMON YELLOW-0.sav")]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    public void GetCapabilities_Gen1And2_AreUnsupported(string fileName)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);

        Assert.False(caps.IsSupported);
        Assert.Equal(RecordsSupportMode.Unsupported, caps.Mode);
        Assert.False(string.IsNullOrWhiteSpace(caps.UnavailableReason));
    }

    [Theory]
    [InlineData("POKEMON RUBY_AXVE-0.sav", 50)]
    [InlineData("POKEMON SAPP_AXPE-0.sav", 50)]
    [InlineData("POKEMON EMER_BPEE-0.sav", 52)]
    [InlineData("POKEMON FIRE_BPRE-0.sav", 52)]
    [InlineData("POKEMON LEAF_BPGE-0.sav", 52)]
    public void Gen3_ReadEditAndRoundTrip_PreservesChecksums(string fileName, int expectedCount)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);
        Assert.True(caps.IsSupported);
        Assert.Equal(RecordsSupportMode.Gen3, caps.Mode);
        Assert.Equal(expectedCount, caps.TotalCount);

        var all = _service.GetAllRecords(sav);
        Assert.Equal(expectedCount, all.Count);

        var steps = all.First(r => r.RawIndex == 5);
        var updated = _service.SetRecordValue(sav, steps, steps.Value + 123u);
        Assert.Equal(steps.Value + 123u, updated);

        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var reloadedSteps = _service.GetAllRecords(reloaded).First(r => r.RawIndex == 5);
        Assert.Equal(updated, reloadedSteps.Value);
    }

    [Theory]
    [InlineData("Manaphy Pearl.sav", 44, 0)]
    [InlineData("Pokemon Platinum.sav", 71, 1)]
    [InlineData("Pokemon Heart Gold  (JP)old.sav", 72, 2)]
    public void Gen4_ReadEdit32And16AndRoundTrip_PreservesChecksums(
        string fileName,
        int expectedR32,
        int expectedScoreIndex)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);
        Assert.True(caps.IsSupported);
        Assert.Equal(RecordsSupportMode.Gen4, caps.Mode);
        Assert.Equal(expectedR32, caps.Record32Count);
        Assert.Equal(Record4.Record16, caps.Record16Count);

        var all = _service.GetAllRecords(sav);
        Assert.Equal(expectedR32 + Record4.Record16, all.Count);

        var score = all.First(r => r.Kind == RecordStorageKind.Record32 && r.RawIndex == expectedScoreIndex);
        Assert.Equal("Trainer Score", score.Name);

        var r16 = all.First(r => r.Kind == RecordStorageKind.Record16 && r.RawIndex == 0);

        var newScore = _service.SetRecordValue(sav, score, score.Value + 50u);
        var newR16 = _service.SetRecordValue(sav, r16, 12345u);
        Assert.True(newR16 <= r16.MaxValue);

        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var reloadedAll = _service.GetAllRecords(reloaded);
        Assert.Equal(newScore, reloadedAll.First(r => r.Kind == RecordStorageKind.Record32 && r.RawIndex == expectedScoreIndex).Value);
        Assert.Equal(newR16, reloadedAll.First(r => r.Kind == RecordStorageKind.Record16 && r.RawIndex == 0).Value);
    }

    [Theory]
    [InlineData("Black - Full Completion.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void Gen5_ReadEdit32And16AndRoundTrip_PreservesChecksums(string fileName)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);
        Assert.True(caps.IsSupported);
        Assert.Equal(RecordsSupportMode.Gen5, caps.Mode);
        Assert.Equal(Record5.Record32 + Record5.Record16, caps.TotalCount);

        var all = _service.GetAllRecords(sav);
        Assert.Equal(Record5.Record32 + Record5.Record16, all.Count);
        Assert.DoesNotContain(all, r => r.Name == "???");

        var r32 = all.First(r => r.Kind == RecordStorageKind.Record32 && r.RawIndex == 0);
        var r16 = all.First(r => r.Kind == RecordStorageKind.Record16 && r.RawIndex == 0);

        var newR32 = _service.SetRecordValue(sav, r32, r32.Value + 7u);
        var newR16 = _service.SetRecordValue(sav, r16, (uint)(r16.Value + 3u));

        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var reloadedAll = _service.GetAllRecords(reloaded);
        Assert.Equal(newR32, reloadedAll.First(r => r.Kind == RecordStorageKind.Record32 && r.RawIndex == 0).Value);
        Assert.Equal(newR16, reloadedAll.First(r => r.Kind == RecordStorageKind.Record16 && r.RawIndex == 0).Value);
    }

    [Fact]
    public void FilterRecords_AppliesFilterModesAndSearchQuery()
    {
        var sav = LoadFixture("Black - Full Completion.sav");
        var all = _service.GetAllRecords(sav);

        var keyOnly = _service.FilterRecords(all, RecordFilterMode.KeyOnly, null);
        Assert.NotEmpty(keyOnly);
        Assert.All(keyOnly, r => Assert.True(r.IsKeyRecord));

        var nonZero = _service.FilterRecords(all, RecordFilterMode.NonZero, null);
        Assert.NotEmpty(nonZero);
        Assert.All(nonZero, r => Assert.True(r.Value > 0));

        var only16 = _service.FilterRecords(all, RecordFilterMode.Only16Bit, null);
        Assert.Equal(Record5.Record16, only16.Count);
        Assert.All(only16, r => Assert.Equal(RecordStorageKind.Record16, r.Kind));

        var searched = _service.FilterRecords(all, RecordFilterMode.All, "Battle");
        Assert.NotEmpty(searched);
        Assert.All(searched, r => Assert.Contains("Battle", r.Name, StringComparison.OrdinalIgnoreCase));
    }
}
