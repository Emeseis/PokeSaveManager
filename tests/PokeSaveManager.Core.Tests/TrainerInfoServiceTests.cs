using PKHeX.Core;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trainer;

namespace PokeSaveManager.Core.Tests;

public sealed class TrainerInfoServiceTests
{
    [Fact]
    public void Emerald_EditTrainerAndSyncOtTidSid_PersistsThroughRoundTrip()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");

        var initial = TrainerInfoService.GetSnapshot(session.SaveFile);
        Assert.True(initial.HasSid);
        Assert.True(initial.HasGender);
        Assert.True(initial.HasCoins);
        Assert.Equal("Battle Frontier BP", initial.ExtraCurrencyLabel);
        Assert.Equal(8, initial.Badges.Count);

        TrainerInfoService.SetOtName(session, "MAYCON", syncOwnedPokemon: true);
        TrainerInfoService.SetTid(session, 12345, syncOwnedPokemon: true);
        TrainerInfoService.SetSid(session, 54321, syncOwnedPokemon: true);
        TrainerInfoService.SetMoney(session, 500_000);
        TrainerInfoService.SetCoins(session, 9999);
        TrainerInfoService.SetExtraCurrency(session, 4321);
        TrainerInfoService.SetPlaytime(session, 120, 34, 56);
        TrainerInfoService.SetAllBadges(session, true);

        Assert.True(session.IsDirty);

        var exported = session.SerializeForExport();
        var reloaded = SaveSession.OpenFromBytes(exported, "emerald.sav");
        var after = TrainerInfoService.GetSnapshot(reloaded.SaveFile);

        Assert.Equal("MAYCON", after.OtName);
        Assert.Equal((ushort)12345, after.Tid16);
        Assert.Equal((ushort)54321, after.Sid16);
        Assert.Equal(500_000u, after.Money);
        Assert.Equal(9999u, after.Coins);
        Assert.Equal(4321u, after.ExtraCurrencyValue);
        Assert.Equal(120, after.PlayedHours);
        Assert.Equal(34, after.PlayedMinutes);
        Assert.Equal(56, after.PlayedSeconds);
        Assert.All(after.Badges, b => Assert.True(b.IsEarned));
    }

    [Fact]
    public void HeartGold_And_Crystal_ToggleAll16Badges_PreservesHighKantoBits()
    {
        foreach (var fileName in new[] { "Pokemon Heart Gold  (JP)old.sav", "PM_CRYSTAL_BXTJ-0.sav" })
        {
            var session = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);
            var initial = TrainerInfoService.GetSnapshot(session.SaveFile);
            Assert.Equal(16, initial.Badges.Count);

            TrainerInfoService.SetAllBadges(session, false);
            Assert.All(TrainerInfoService.GetBadgeStates(session.SaveFile), b => Assert.False(b.IsEarned));

            // Toggle first Johto badge (bit 0) and last Kanto badge (bit 15).
            TrainerInfoService.ToggleBadge(session, 0);
            TrainerInfoService.ToggleBadge(session, 15);

            var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), fileName);
            var badges = TrainerInfoService.GetBadgeStates(reloaded.SaveFile);
            Assert.True(badges[0].IsEarned);
            Assert.True(badges[15].IsEarned);
            Assert.False(badges[1].IsEarned);
            Assert.False(badges[8].IsEarned);
        }
    }

    [Fact]
    public void Red_Gen1Capabilities_PlaytimeCapAndRivalName()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON RED-0.sav"),
            "red.sav");

        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        Assert.False(snap.HasSid);
        Assert.False(snap.HasGender);
        Assert.True(snap.HasRivalName);
        Assert.Equal(255, snap.MaxPlayedHours);

        TrainerInfoService.SetRivalName(session, "BLUE");
        TrainerInfoService.SetPlaytime(session, 999, 75, 90);
        var capped = TrainerInfoService.GetSnapshot(session.SaveFile);
        Assert.Equal(255, capped.PlayedHours);
        Assert.Equal(59, capped.PlayedMinutes);
        Assert.Equal(59, capped.PlayedSeconds);
        Assert.Equal("BLUE", capped.RivalName);

        TrainerInfoService.ResetPlaytime(session);
        var reset = TrainerInfoService.GetSnapshot(session.SaveFile);
        Assert.Equal(0, reset.PlayedHours);
        Assert.Equal(0, reset.PlayedMinutes);
        Assert.Equal(0, reset.PlayedSeconds);
    }

    [Fact]
    public void White2_Gen5BadgesAndBattleSubwayBp()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Test-Save-White-2.sav"),
            "white2.sav");

        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        Assert.Equal("Battle Subway BP", snap.ExtraCurrencyLabel);
        Assert.Equal(8, snap.Badges.Count);
        Assert.Equal("Toxic", snap.Badges[1].Name);

        TrainerInfoService.SetExtraCurrency(session, 777);
        TrainerInfoService.SetAllBadges(session, true);

        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "white2.sav");
        var after = TrainerInfoService.GetSnapshot(reloaded.SaveFile);
        Assert.Equal(777u, after.ExtraCurrencyValue);
        Assert.All(after.Badges, b => Assert.True(b.IsEarned));
    }
}
