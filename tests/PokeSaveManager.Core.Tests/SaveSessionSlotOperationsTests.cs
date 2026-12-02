using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Tests;

public class SaveSessionSlotOperationsTests : IDisposable
{
    private readonly string _tempRoot;

    public SaveSessionSlotOperationsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PokeSaveManager_SlotOps_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors on Windows.
        }
    }

    [Fact]
    public void SpritePaths_ResolvesBaseFormsEggsItemsAndBalls()
    {
        Assert.Equal("a/a_25.png", SpritePaths.GetPokemonSprite(25, EntityContext.Gen3, isEgg: false, form: 0, gender: 0));
        Assert.Equal("a/a_386-1.png", SpritePaths.GetPokemonSprite(386, EntityContext.Gen3, isEgg: false, form: 1, gender: 0));
        Assert.Equal("a/a_493-10.png", SpritePaths.GetPokemonSprite(493, EntityContext.Gen4, isEgg: false, form: 10, gender: 2));
        Assert.Equal("a/a_592f.png", SpritePaths.GetPokemonSprite((ushort)Species.Frillish, EntityContext.Gen5, isEgg: false, form: 0, gender: (byte)Gender.Female));
        Assert.Equal(SpritePaths.PokemonEggFile, SpritePaths.GetPokemonSprite(25, EntityContext.Gen4, isEgg: true, form: 0, gender: 0));
        Assert.Equal(SpritePaths.PokemonFallbackFile, SpritePaths.GetPokemonSprite(null));
        Assert.Equal(SpritePaths.ItemFallbackFile, SpritePaths.GetItemSprite(5, EntityContext.Gen2));
        Assert.Equal("b/_ball4.png", SpritePaths.GetBallSprite(4));
    }

    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    public void TrySwapSlots_PartyAndBox_PersistsAfterSaveAndReload(string fixtureName)
    {
        var workingPath = Path.Combine(_tempRoot, fixtureName);
        File.Copy(TestFixtures.GetFixturePath(fixtureName), workingPath);
        var backupService = new SaveBackupService(Path.Combine(_tempRoot, "backups"));

        var session = SaveSession.OpenFromFile(workingPath);
        var partySlot = PokemonSlotRef.Party(0);
        var boxSlot = FindFirstOccupiedBoxSlot(session);

        var partyBefore = session.GetSlot(partySlot).Clone();
        var boxBefore = session.GetSlot(boxSlot).Clone();
        Assert.NotEqual(0, partyBefore.Species);
        Assert.NotEqual(0, boxBefore.Species);

        var swapped = session.TrySwapSlots(partySlot, boxSlot, out var error);
        Assert.True(swapped, error);
        Assert.True(session.IsDirty);

        Assert.Equal(boxBefore.Species, session.GetSlot(partySlot).Species);
        Assert.Equal(partyBefore.Species, session.GetSlot(boxSlot).Species);

        var saveResult = session.Save(backupService);
        Assert.False(session.IsDirty);
        Assert.NotNull(saveResult.BackupFilePath);

        var reloaded = SaveSession.OpenFromFile(workingPath);
        Assert.True(reloaded.SaveFile.ChecksumsValid);
        Assert.Equal(boxBefore.Species, reloaded.GetSlot(partySlot).Species);
        Assert.Equal(partyBefore.Species, reloaded.GetSlot(boxSlot).Species);
        Assert.True(reloaded.GetSlot(partySlot).ChecksumValid);
        Assert.True(reloaded.GetSlot(boxSlot).ChecksumValid);
    }

    [Fact]
    public void TryCloneToEmptyBoxSlot_AndTryDeleteSlot_WorkAndProtectLastPartyMember()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "Pokemon Platinum.sav");

        var source = PokemonSlotRef.Party(0);
        var originalSpecies = session.GetSlot(source).Species;

        var cloned = session.TryCloneToEmptyBoxSlot(source, preferredBox: 0, out var dest, out var cloneErr);
        Assert.True(cloned, cloneErr);
        Assert.True(dest.IsBox);
        Assert.Equal(originalSpecies, session.GetSlot(dest).Species);
        Assert.True(session.IsDirty);

        var deletedBox = session.TryDeleteSlot(dest, out var delErr);
        Assert.True(deletedBox, delErr);
        Assert.Equal(0, session.GetSlot(dest).Species);

        while (session.PartyCount > 1)
        {
            Assert.True(session.TryDeleteSlot(PokemonSlotRef.Party(session.PartyCount - 1), out var partyErr), partyErr);
        }

        var deleteLastParty = session.TryDeleteSlot(PokemonSlotRef.Party(0), out var lastErr);
        Assert.False(deleteLastParty);
        Assert.NotNull(lastErr);

        var emptyBoxSlot = FindFirstEmptyBoxSlot(session);
        var swapLastPartyToEmpty = session.TrySwapSlots(PokemonSlotRef.Party(0), emptyBoxSlot, out var swapErr);
        Assert.False(swapLastPartyToEmpty);
        Assert.NotNull(swapErr);
    }

    [Fact]
    public void GetBoxDisplayName_AndShortBadge_ReturnReadableNames()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "Pokemon Platinum.sav");

        Assert.StartsWith("Box 1", session.GetBoxDisplayName(0), StringComparison.Ordinal);
        Assert.Equal("[G4] Platinum", session.GetShortSaveBadge());
        Assert.True(session.SerializeForExport().Length > 0);
    }

    [Fact]
    public void Revision_IncrementsOnSlotMutations_AndStaysStableOnMarkClean()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "Pokemon Platinum.sav");

        Assert.Equal(0, session.Revision);

        var cloned = session.TryCloneToEmptyBoxSlot(PokemonSlotRef.Party(0), preferredBox: 0, out var dest, out var cloneErr);
        Assert.True(cloned, cloneErr);
        var revAfterClone = session.Revision;
        Assert.True(revAfterClone > 0);

        session.MarkClean();
        Assert.Equal(revAfterClone, session.Revision);

        var deleted = session.TryDeleteSlot(dest, out var delErr);
        Assert.True(deleted, delErr);
        Assert.True(session.Revision > revAfterClone);
    }

    [Fact]
    public void CompactParty_DeletingSlotZero_PreservesUntouchedMemberMetadataAndCountOccupiedInBoxUpdatesAccurately()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "Pokemon Platinum.sav");

        Assert.True(session.PartyCount >= 2);
        var slot1Before = session.GetSlot(PokemonSlotRef.Party(1)).Clone();
        var box0BeforeCount = session.CountOccupiedInBox(0);

        Assert.True(session.TryDeleteSlot(PokemonSlotRef.Party(0), out var delErr), delErr);
        var shifted = session.GetSlot(PokemonSlotRef.Party(0));
        Assert.Equal(slot1Before.Data.ToArray(), shifted.Data.ToArray());

        Assert.True(session.TryCloneToEmptyBoxSlot(PokemonSlotRef.Party(0), preferredBox: 0, out var dest, out var cloneErr), cloneErr);
        if (dest.BoxIndex == 0)
        {
            Assert.Equal(box0BeforeCount + 1, session.CountOccupiedInBox(0));
            Assert.True(session.TryDeleteSlot(dest, out var boxDelErr), boxDelErr);
            Assert.Equal(box0BeforeCount, session.CountOccupiedInBox(0));
        }
    }

    private static PokemonSlotRef FindFirstOccupiedBoxSlot(SaveSession session)
    {
        for (var b = 0; b < session.BoxCount; b++)
        {
            for (var s = 0; s < session.BoxSlotCount; s++)
            {
                if (session.GetBoxSlot(b, s).Species > 0)
                {
                    return PokemonSlotRef.Box(b, s);
                }
            }
        }

        throw new InvalidOperationException("Nenhum Pokémon encontrado nas Boxes da fixture.");
    }

    private static PokemonSlotRef FindFirstEmptyBoxSlot(SaveSession session)
    {
        for (var b = 0; b < session.BoxCount; b++)
        {
            for (var s = 0; s < session.BoxSlotCount; s++)
            {
                if (session.GetBoxSlot(b, s).Species == 0)
                {
                    return PokemonSlotRef.Box(b, s);
                }
            }
        }

        throw new InvalidOperationException("Nenhum slot vazio encontrado nas Boxes da fixture.");
    }
}
