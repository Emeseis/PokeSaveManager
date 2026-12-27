using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsSaveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("psm-azahar-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Put(string title, byte[] bytes, string name = "main")
    {
        var dir = Path.Combine(_root, new string('0', 32), new string('a', 32),
            "title", "00040000", title, "data", "00000001");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Export(SaveFile save)
    {
        var bytes = save.Write().ToArray();
        // Blank PKHeX saves have no retail block-table marker.
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        return bytes;
    }

    private static byte[] OmegaRuby()
    {
        var save = new SAV6AO { Version = GameVersion.OR, OT = "TEST" };
        var starter = new PK6 { Species = (ushort)Species.Mudkip, CurrentLevel = 8 };
        starter.RefreshChecksum();
        save.SetPartySlotAtIndex(starter, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(starter, 30, 29, EntityImportSettings.None);
        return Export(save);
    }

    [Fact]
    public void OmegaRuby_IsDiscoveredAndInspectedWithoutWriting()
    {
        var bytes = OmegaRuby();
        var path = Put("0011C400", bytes);
        var root = new SaveSearchRoot(_root, SavePlatform.ThreeDs, Recursive: true);
        var item = Assert.Single(new SaveDiscoveryService([root, root]).Discover());
        Assert.True(item.IsThreeDs);
        Assert.Equal(GameVersion.OR, item.Version);
        Assert.Equal("Pokémon Omega Ruby", item.GameDisplayName);
        Assert.Equal("TEST", item.TrainerName);
        Assert.True(item.ChecksumsValid);
        var session = SaveSession.OpenFromFile(item.FilePath);
        Assert.Equal(1, session.PartyCount);
        Assert.Equal((ushort)Species.Mudkip, session.GetPartySlot(0).Species);
        Assert.Equal(8, session.GetPartySlot(0).CurrentLevel);
        Assert.Equal(31, session.BoxCount);
        Assert.Equal((ushort)Species.Mudkip, session.GetBoxSlot(30, 29).Species);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Discovery_IgnoresOtherBranchesInvalidChecksumsAndWrongNames()
    {
        var bytes = OmegaRuby();
        Put("12345678", bytes, "main.bak");
        Put("12345678", bytes, "other.sav");
        Put("invalid", bytes);
        File.WriteAllBytes(Path.Combine(_root, "main"), bytes);
        Put("00000001", bytes[..^1]);
        var damaged = (byte[])bytes.Clone();
        damaged[0] ^= 1;
        Put("00000002", damaged);
        Assert.False(SaveFileLoader.Load(damaged).Success);
        Put("00000003", new byte[SaveUtil.SIZE_G6ORASDEMO]);
        Put("00000004", new byte[SaveUtil.SIZE_G7GG]);
        var root = new SaveSearchRoot(_root, SavePlatform.ThreeDs, Recursive: true);
        Assert.Empty(new SaveDiscoveryService([root]).Discover());
        var direct = Put("00000005", bytes);
        var second = Put("00000006", bytes);
        var found = new SaveDiscoveryService([root]).Discover();
        Assert.Equal(2, found.Count);
        Assert.Contains(found, s => s.FilePath == direct);
        Assert.Contains(found, s => s.FilePath == second);
        Assert.Empty(new SaveDiscoveryService([new(_root, SavePlatform.Unknown, true)]).Discover());
    }

    [Theory]
    [InlineData("x.sav", "Pokémon X", 31)]
    [InlineData("moon.sav", "Pokémon Moon", 32)]
    public void ManualOpen_RoundTripsFixtures(string fixture, string game, int boxes)
    {
        var bytes = File.ReadAllBytes(TestFixtures.GetFixturePath(fixture));
        var session = SaveSession.OpenFromBytes(bytes, "main");
        var reopened = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        Assert.Equal(game, SaveDiscoveryService.GetGameDisplayName(reopened.SaveFile.Version, reopened.SaveFile.Generation));
        Assert.Equal(boxes, reopened.BoxCount);
        Assert.True(reopened.SaveFile.ChecksumsValid);
        Assert.False(session.HasDirectFilePath);
    }

    [Theory]
    [InlineData(GameVersion.X, "Pokémon X")]
    [InlineData(GameVersion.OR, "Pokémon Omega Ruby")]
    [InlineData(GameVersion.MN, "Pokémon Moon")]
    [InlineData(GameVersion.UM, "Pokémon Ultra Moon")]
    [InlineData(GameVersion.Y, "Pokémon Y")]
    [InlineData(GameVersion.AS, "Pokémon Alpha Sapphire")]
    [InlineData(GameVersion.SN, "Pokémon Sun")]
    [InlineData(GameVersion.US, "Pokémon Ultra Sun")]
    public void BasicEdit_Backup_SaveAndRestore(GameVersion version, string name)
    {
        SaveFile save = version switch
        {
            GameVersion.X or GameVersion.Y => new SAV6XY(),
            GameVersion.OR or GameVersion.AS => new SAV6AO(),
            GameVersion.MN or GameVersion.SN => new SAV7SM(),
            _ => new SAV7USUM(),
        };
        save.Version = version;
        var starter = save.BlankPKM;
        starter.Species = (ushort)Species.Mudkip;
        starter.CurrentLevel = 8;
        starter.EncryptionConstant = 12345;
        starter.PID = 987654;
        starter.RefreshChecksum();
        save.SetPartySlotAtIndex(starter, 0, EntityImportSettings.None);
        var data = Export(save);
        var path = Put("00000001", data);
        var backups = new SaveBackupService(Path.Combine(_root, "backups"));
        var session = SaveSession.OpenFromFile(path);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetPartySlot(0));
        editor.SetLevel(15);
        editor.SetIvOrDv(0, 31);
        editor.SetEvOrStatExp(1, 100);
        editor.SetMove(0, (ushort)Move.Tackle);
        Assert.Equal(8, session.GetPartySlot(0).CurrentLevel);
        session.SetPartySlot(0, editor.Pokemon, EntityImportSettings.None);
        Assert.True(session.TryCloneToEmptyBoxSlot(PokemonSlotRef.Party(0), 0, out var dest, out _));
        Assert.Equal(data, File.ReadAllBytes(path));
        var result = session.Save(backups);
        Assert.False(session.IsDirty);
        Assert.Equal(data, File.ReadAllBytes(result.BackupFilePath!));
        Assert.Equal(name, Assert.Single(backups.ListBackups()).Game);
        var reopened = SaveSession.OpenFromFile(path);
        Assert.Equal(version, reopened.SaveFile.Version);
        Assert.True(reopened.SaveFile.ChecksumsValid);
        Assert.Equal(15, reopened.GetSlot(dest).CurrentLevel);
        var pk = reopened.GetPartySlot(0);
        Assert.Equal(15, pk.CurrentLevel);
        Assert.Equal(31, pk.IV_HP);
        Assert.Equal(100, pk.EV_ATK);
        Assert.Equal((ushort)Move.Tackle, pk.Move1);
        Assert.Equal(12345u, pk.EncryptionConstant);
        Assert.Equal(987654u, pk.PID);
        backups.RestoreBackup(result.BackupFilePath!, path);
        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.Equal(2, backups.ListBackups().Count);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void OmegaRuby_MoveAndDelete_PreserveLastPartyMemberAndRejectUnsupportedFormats()
    {
        var session = SaveSession.OpenFromBytes(OmegaRuby(), "main");
        var party = PokemonSlotRef.Party(0);
        var box = PokemonSlotRef.Box(30, 29);
        Assert.False(session.TryDeleteSlot(party, out _));
        Assert.False(session.TrySwapSlots(party, PokemonSlotRef.Box(0, 0), out _));
        Assert.True(session.TrySwapSlots(box, PokemonSlotRef.Box(0, 1), out _));
        Assert.True(session.TryDeleteSlot(PokemonSlotRef.Box(0, 1), out _));
        var reopened = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        Assert.Equal(1, reopened.PartyCount);
        Assert.Equal(0, reopened.GetSlot(box).Species);
        Assert.Equal(0, reopened.GetBoxSlot(0, 1).Species);
        var starter = reopened.GetPartySlot(0);
        Assert.False(PidIvLiveGenerator.Roll(starter, new()).Succeeded);
        Assert.True(Trade.TradeService.CheckEligibility(starter, session.SaveFile, reopened.SaveFile).CanTransfer);
        var bank = new Bank.PokemonBankService(Path.Combine(_root, "bank.db"));
        Assert.True(bank.TryAddPokemon(starter, null, null, true, out _));
        Assert.False(bank.TryAddPokemon(new PB7 { Species = (ushort)Species.Pikachu }, null, null, true, out _));
        Assert.False(bank.TryAddPokemon(new PK8 { Species = (ushort)Species.Pikachu }, null, null, true, out _));
    }

    [Fact]
    public void Main_RejectsAmbiguousRestoreAndExternalChanges()
    {
        var bytes = OmegaRuby();
        var first = Put("00000001", bytes);
        var second = Put("00000002", bytes);
        var backups = new SaveBackupService(Path.Combine(_root, "backups"));
        var backup = backups.CreateBackup(first);
        Assert.Throws<InvalidOperationException>(() => backups.RestoreBackup(backup.BackupFilePath, second));
        File.Delete(backup.BackupFilePath + ".meta");
        Assert.Throws<InvalidDataException>(() => backups.RestoreBackup(backup.BackupFilePath, first, confirmUnknownOrigin: true));
        var stale = SaveSession.OpenFromFile(first);
        stale.MarkDirty();
        bytes[0] ^= 1;
        File.WriteAllBytes(first, bytes);
        Assert.Throws<IOException>(() => stale.Save(backups));
        Assert.True(stale.IsDirty);
        Assert.Equal(bytes, File.ReadAllBytes(first));
        Assert.False(SaveFileLoader.Load(Export(new SAV6AO { Version = GameVersion.X })).Success);
    }
}
