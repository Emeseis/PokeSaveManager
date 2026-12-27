using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsMetOtTests
{
    private static SaveSession OpenFixture(string fixture) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fixture), "main");

    private static SaveSession OpenSynthetic(SaveFile save)
    {
        var bytes = save.Write().ToArray();
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        return SaveSession.OpenFromBytes(bytes, "main");
    }

    private static SaveSession CreateOrasSession()
    {
        var save = new SAV6AO
        {
            Version = GameVersion.OR,
            OT = "BRENDAN",
            Gender = 0,
            TID16 = 12345,
            SID16 = 54321,
            Language = (int)LanguageID.English,
        };
        var pk = new PK6
        {
            Species = (ushort)Species.Mudkip,
            CurrentLevel = 10,
            Version = GameVersion.OR,
            MetLocation = 204, // Route 101
            MetLevel = 5,
            MetDate = new DateOnly(2014, 11, 21),
            OriginalTrainerName = "BRENDAN",
            OriginalTrainerGender = 0,
            TID16 = 12345,
            SID16 = 54321,
            Language = (int)LanguageID.English,
            EncryptionConstant = 0x11223344,
            PID = 0x55667788,
        };
        pk.RefreshChecksum();
        save.SetPartySlotAtIndex(pk, 0, EntityImportSettings.None);
        return OpenSynthetic(save);
    }

    private static SaveSession CreateUsumSession()
    {
        var save = new SAV7USUM
        {
            Version = GameVersion.US,
            OT = "ELIO",
            Gender = 0,
            Language = (int)LanguageID.English,
        };
        save.ID32 = 1234_654321u;
        var pk = new PK7
        {
            Species = (ushort)Species.Rowlet,
            CurrentLevel = 12,
            Version = GameVersion.US,
            MetLocation = 10, // Route 1
            MetLevel = 5,
            MetDate = new DateOnly(2017, 11, 17),
            OriginalTrainerName = "ELIO",
            OriginalTrainerGender = 0,
            ID32 = save.ID32,
            Language = (int)LanguageID.English,
            EncryptionConstant = 0xAABBCCDD,
            PID = 0x13579BDF,
        };
        pk.RefreshChecksum();
        save.SetPartySlotAtIndex(pk, 0, EntityImportSettings.None);
        return OpenSynthetic(save);
    }

    [Fact]
    public void MetOt_XYFixture_EditsAllFieldsAndRoundTripsPreservingEcAndPid()
    {
        var session = OpenFixture("x.sav");
        var slot = PokemonSlotRef.Party(0);
        var original = session.GetSlot(slot);
        var originalEc = original.EncryptionConstant;
        var originalPid = original.PID;

        var editor = new PokemonEditorModel(session.SaveFile, original);
        Assert.True(editor.IsThreeDs);
        Assert.True(editor.SupportsMetOtTab);
        Assert.True(editor.SupportsHandlingTrainer);
        Assert.False(editor.UsesSevenDigitId);
        Assert.False(editor.SupportsSuggestMetLocation);
        Assert.Equal(12, editor.MaxOtLength);
        Assert.Equal(ushort.MaxValue, (int)editor.MaxDisplayTid);
        Assert.Equal(ushort.MaxValue, (int)editor.MaxDisplaySid);

        // Suggest Met Location must remain blocked on 3DS (legality repair).
        var suggest = editor.ApplySuggestMetLocation();
        Assert.False(suggest.Success);
        Assert.False(suggest.Changed);
        Assert.False(editor.HasUnsavedChanges);

        // Origin versions for PK6 include Gen 6 + Gen 3–5, never Gen 7 or VC.
        var originOptions = editor.GetOriginVersionOptions();
        Assert.Contains(originOptions, o => o.Id == (int)GameVersion.X);
        Assert.Contains(originOptions, o => o.Id == (int)GameVersion.AS);
        Assert.Contains(originOptions, o => o.Id == (int)GameVersion.CXD);
        Assert.DoesNotContain(originOptions, o => o.Id == (int)GameVersion.SN);
        Assert.DoesNotContain(originOptions, o => o.Id == (int)GameVersion.RD);

        var versionBefore = editor.Pokemon.Version;
        editor.SetOriginVersion(GameVersion.US); // Disallowed on PK6 -> ignored
        Assert.Equal(versionBefore, editor.Pokemon.Version);

        // Gen 6 supports 7 languages; CHS/CHT are rejected.
        Assert.Equal(7, editor.GetLanguageOptions().Count);
        editor.SetLanguage((int)LanguageID.ChineseS);
        Assert.NotEqual((int)LanguageID.ChineseS, editor.Pokemon.Language);

        // Out-of-range dates are rejected safely.
        Assert.False(PokemonEditorModel.IsValidMetDate(new DateOnly(1999, 12, 31)));
        Assert.False(PokemonEditorModel.IsValidMetDate(new DateOnly(2100, 1, 1)));
        Assert.True(PokemonEditorModel.IsValidMetDate(new DateOnly(2026, 12, 27)));
        var dateBefore = editor.Pokemon.MetDate;
        editor.SetMetDate(new DateOnly(1999, 1, 1));
        Assert.Equal(dateBefore, editor.Pokemon.MetDate);

        // Edit Met/OT + Handling Trainer fields.
        editor.SetOriginVersion(GameVersion.Y);
        var metLocations = editor.GetMetLocationOptions(isEgg: false);
        Assert.NotEmpty(metLocations);
        var eggLocations = editor.GetMetLocationOptions(isEgg: true);
        Assert.NotEmpty(eggLocations);

        var targetMetLoc = (ushort)metLocations.First(l => l.Id > 0).Id;
        var targetEggLoc = (ushort)eggLocations.First(l => l.Id > 0).Id;
        editor.SetMetLocation(targetMetLoc);
        editor.SetMetLevel(25);
        editor.SetMetDate(new DateOnly(2026, 5, 14));
        editor.SetEggLocation(targetEggLoc);
        editor.SetEggMetDate(new DateOnly(2026, 5, 12));
        editor.SetFatefulEncounter(true);
        editor.SetOtName("KALOSCHAMPION99"); // Truncates to 12 chars
        editor.SetOtGender(1);
        editor.SetDisplayTid(43210);
        editor.SetDisplaySid(10987);
        editor.SetLanguage((int)LanguageID.French);
        editor.SetHandlingTrainerName("SERENA");
        editor.SetHandlingTrainerGender(1);
        editor.SetCurrentHandler(1);

        Assert.Equal("Pokémon Y", editor.GetOriginVersionDisplayName());
        Assert.Equal("FRA", editor.GetLanguageDisplayName());
        Assert.False(string.IsNullOrWhiteSpace(editor.GetMetLocationDisplayName(false)));
        Assert.False(string.IsNullOrWhiteSpace(editor.GetMetLocationDisplayName(true)));

        session.SetSlot(slot, editor.Pokemon, EntityImportSettings.None);
        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        Assert.True(reloaded.SaveFile.ChecksumsValid);

        var saved = reloaded.GetSlot(slot);
        Assert.True(saved.ChecksumValid);
        Assert.Equal(originalEc, saved.EncryptionConstant);
        Assert.Equal(originalPid, saved.PID);
        Assert.Equal(GameVersion.Y, saved.Version);
        Assert.Equal(targetMetLoc, saved.MetLocation);
        Assert.Equal((byte)25, saved.MetLevel);
        Assert.Equal(new DateOnly(2026, 5, 14), saved.MetDate);
        Assert.Equal(targetEggLoc, saved.EggLocation);
        Assert.Equal(new DateOnly(2026, 5, 12), saved.EggMetDate);
        Assert.True(saved.FatefulEncounter);
        Assert.Equal("KALOSCHAMPIO", saved.OriginalTrainerName);
        Assert.Equal((byte)1, saved.OriginalTrainerGender);
        Assert.Equal((ushort)43210, saved.TID16);
        Assert.Equal((ushort)10987, saved.SID16);
        Assert.Equal((int)LanguageID.French, saved.Language);
        Assert.Equal("SERENA", saved.HandlingTrainerName);
        Assert.Equal((byte)1, saved.HandlingTrainerGender);
        Assert.Equal((byte)1, saved.CurrentHandler);
    }

    [Fact]
    public void MetOt_ORAS_HandlerToggleAndClearHtRoundTrip()
    {
        var session = CreateOrasSession();
        var slot = PokemonSlotRef.Party(0);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(slot));

        Assert.True(editor.SupportsMetOtTab);
        Assert.True(editor.SupportsHandlingTrainer);
        Assert.False(editor.UsesSevenDigitId);
        Assert.Equal((byte)0, editor.Pokemon.CurrentHandler);
        Assert.Equal(string.Empty, editor.Pokemon.HandlingTrainerName);

        // Switching handler to HT with empty HT auto-fills from the save's trainer.
        editor.SetCurrentHandler(1);
        Assert.Equal((byte)1, editor.Pokemon.CurrentHandler);
        Assert.Equal("BRENDAN", editor.Pokemon.HandlingTrainerName);
        Assert.Equal((byte)0, editor.Pokemon.HandlingTrainerGender);

        // Clearing HT name must reset CurrentHandler back to 0 (OT).
        editor.SetHandlingTrainerName("   ");
        Assert.Equal(string.Empty, editor.Pokemon.HandlingTrainerName);
        Assert.Equal((byte)0, editor.Pokemon.CurrentHandler);

        // Clearing EggMetDate & MetDate persists cleanly.
        editor.SetMetDate(null);
        editor.SetEggLocation(0);
        editor.SetEggMetDate(null);
        Assert.Equal("(None)", editor.GetMetLocationDisplayName(isEgg: true));

        session.SetSlot(slot, editor.Pokemon, EntityImportSettings.None);
        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        var saved = reloaded.GetSlot(slot);
        Assert.True(saved.ChecksumValid);
        Assert.Null(saved.MetDate);
        Assert.Equal((ushort)0, saved.EggLocation);
        Assert.Null(saved.EggMetDate);
        Assert.Equal((byte)0, saved.CurrentHandler);
        Assert.Equal(string.Empty, saved.HandlingTrainerName);
        Assert.Equal(0x11223344u, saved.EncryptionConstant);
        Assert.Equal(0x55667788u, saved.PID);
    }

    [Fact]
    public void MetOt_MoonFixture_UsesSixDigitTidNineLanguagesAndRoundTrips()
    {
        var session = OpenFixture("moon.sav");
        var slot = PokemonSlotRef.Party(0);
        var original = session.GetSlot(slot);
        var originalEc = original.EncryptionConstant;
        var originalPid = original.PID;

        var editor = new PokemonEditorModel(session.SaveFile, original);
        Assert.True(editor.IsThreeDs);
        Assert.True(editor.SupportsMetOtTab);
        Assert.True(editor.SupportsHandlingTrainer);
        Assert.True(editor.UsesSevenDigitId);
        Assert.False(editor.SupportsSuggestMetLocation);
        Assert.Equal(999_999u, editor.MaxDisplayTid);
        Assert.Equal(4_294u, editor.MaxDisplaySid);

        // Gen 7 supports all 9 languages including CHS & CHT.
        var languages = editor.GetLanguageOptions();
        Assert.Equal(9, languages.Count);
        Assert.Contains(languages, l => l.Id == (int)LanguageID.ChineseS && l.Name == "CHS");
        Assert.Contains(languages, l => l.Id == (int)LanguageID.ChineseT && l.Name == "CHT");

        // Origin versions for PK7 include Gen 7, Gen 6, Gen 3–5, CXD, and VC Gen 1–2.
        var origins = editor.GetOriginVersionOptions();
        Assert.Contains(origins, o => o.Id == (int)GameVersion.SN);
        Assert.Contains(origins, o => o.Id == (int)GameVersion.UM);
        Assert.Contains(origins, o => o.Id == (int)GameVersion.X);
        Assert.Contains(origins, o => o.Id == (int)GameVersion.RD);
        Assert.Contains(origins, o => o.Id == (int)GameVersion.C);

        editor.SetOriginVersion(GameVersion.US);
        editor.SetDisplaySid(2026u);
        editor.SetDisplayTid(777_888u);
        Assert.Equal(2026u, editor.DisplaySid);
        Assert.Equal(777_888u, editor.DisplayTid);
        Assert.Equal(2026_777888u, editor.Pokemon.ID32);

        editor.SetLanguage((int)LanguageID.ChineseT);
        Assert.Equal("CHT", editor.GetLanguageDisplayName());

        editor.SetOtName("ALOLATRAINER");
        editor.SetOtGender(1);
        editor.SetMetLevel(50);
        editor.SetMetDate(new DateOnly(2026, 12, 27));
        editor.SetFatefulEncounter(true);
        editor.SetHandlingTrainerName("SELENE");
        editor.SetHandlingTrainerGender(1);
        editor.SetCurrentHandler(1);

        session.SetSlot(slot, editor.Pokemon, EntityImportSettings.None);
        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        Assert.True(reloaded.SaveFile.ChecksumsValid);

        var saved = reloaded.GetSlot(slot);
        Assert.True(saved.ChecksumValid);
        Assert.Equal(originalEc, saved.EncryptionConstant);
        Assert.Equal(originalPid, saved.PID);
        Assert.Equal(GameVersion.US, saved.Version);
        Assert.Equal(2026_777888u, saved.ID32);
        Assert.Equal((int)LanguageID.ChineseT, saved.Language);
        Assert.Equal("ALOLATRAINER", saved.OriginalTrainerName);
        Assert.Equal((byte)1, saved.OriginalTrainerGender);
        Assert.Equal((byte)50, saved.MetLevel);
        Assert.Equal(new DateOnly(2026, 12, 27), saved.MetDate);
        Assert.True(saved.FatefulEncounter);
        Assert.Equal("SELENE", saved.HandlingTrainerName);
        Assert.Equal((byte)1, saved.HandlingTrainerGender);
        Assert.Equal((byte)1, saved.CurrentHandler);
    }

    [Fact]
    public void MetOt_USUM_SixDigitIdOverflowBoundaryAndVcOriginLocationList()
    {
        var session = CreateUsumSession();
        var slot = PokemonSlotRef.Party(0);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(slot));

        // Boundary: SID 4294 + TID 999999 would exceed uint.MaxValue (4_294_967_295).
        editor.SetDisplaySid(4_294u);
        editor.SetDisplayTid(999_999u);
        Assert.Equal(4_294u, editor.DisplaySid);
        Assert.Equal(967_295u, editor.DisplayTid);
        Assert.Equal(uint.MaxValue, editor.Pokemon.ID32);

        // Reverse order: TID 999999 first, then SID 4294 clamps TID to 967295.
        editor.SetDisplaySid(100u);
        editor.SetDisplayTid(999_999u);
        editor.SetDisplaySid(4_294u);
        Assert.Equal(4_294u, editor.DisplaySid);
        Assert.Equal(967_295u, editor.DisplayTid);
        Assert.Equal(uint.MaxValue, editor.Pokemon.ID32);

        // Transferred VC origin in PK7 resolves non-empty location list & display name.
        editor.SetOriginVersion(GameVersion.RD);
        var vcLocations = editor.GetMetLocationOptions(isEgg: false);
        Assert.NotEmpty(vcLocations);
        editor.SetMetLocation((ushort)vcLocations[0].Id);
        Assert.False(string.IsNullOrWhiteSpace(editor.GetMetLocationDisplayName(isEgg: false)));
        Assert.True(editor.UsesSevenDigitId);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav", false, false, false, false, false)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", false, true, true, false, false)]
    [InlineData("POKEMON EMER_BPEE-0.sav", false, true, true, true, false)]
    [InlineData("Pokemon Platinum.sav", false, true, true, true, true)]
    [InlineData("Black - Full Completion.sav", false, true, true, true, true)]
    public void MetOt_Gen1To5Regression_PreservesCapabilitiesAndClassicIdBehavior(
        string fixtureName,
        bool expectedThreeDs,
        bool expectedMetLocation,
        bool expectedSuggestMet,
        bool expectedSid,
        bool expectedMetDate)
    {
        var session = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fixtureName), fixtureName);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(PokemonSlotRef.Party(0)));

        Assert.Equal(expectedThreeDs, editor.IsThreeDs);
        Assert.True(editor.SupportsMetOtTab);
        Assert.Equal(expectedMetLocation, editor.SupportsMetLocation);
        Assert.Equal(expectedSuggestMet, editor.SupportsSuggestMetLocation);
        Assert.Equal(expectedSid, editor.SupportsSid);
        Assert.Equal(expectedMetDate, editor.SupportsMetDate);
        Assert.False(editor.SupportsHandlingTrainer);
        Assert.False(editor.UsesSevenDigitId);
        Assert.Equal(ushort.MaxValue, (int)editor.MaxDisplayTid);

        editor.SetDisplayTid(54321u);
        Assert.Equal((ushort)54321, editor.Pokemon.TID16);
        if (expectedSid)
        {
            editor.SetDisplaySid(12345u);
            Assert.Equal((ushort)12345, editor.Pokemon.SID16);
        }

        // Handling trainer mutations are no-ops on Gen 1–5.
        editor.SetHandlingTrainerName("IGNORED");
        editor.SetCurrentHandler(1);
        Assert.Equal((byte)0, editor.Pokemon.CurrentHandler);
    }
}
