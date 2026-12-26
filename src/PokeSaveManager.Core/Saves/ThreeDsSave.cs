using PKHeX.Core;

namespace PokeSaveManager.Core.Saves;

internal static class ThreeDsSave
{
    public static bool IsCandidateSize(long size) =>
        size is SaveUtil.SIZE_G6XY or SaveUtil.SIZE_G6ORAS or SaveUtil.SIZE_G7SM or SaveUtil.SIZE_G7USUM;

    internal static SaveFile ReadFile(string path)
    {
        using var stream = File.OpenRead(path);
        var length = stream.Length;
        if (!IsCandidateSize(length))
            throw new InvalidDataException("Unexpected 3DS save size.");
        var data = new byte[(int)length];
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("The save changed while reading.");
        return Parse(data);
    }

    internal static SaveFile Parse(byte[] data)
    {
        if (!IsCandidateSize(data.Length) || !SaveUtil.TryGetSaveFile(data, out var save, "main") ||
            !Supports(save) || !save.State.Exportable || save.PartyCount is < 0 or > 6 || !save.ChecksumsValid)
            throw new InvalidDataException("Unsupported or damaged 3DS save.");
        return save;
    }

    internal static bool Supports(SaveFile save) => save is
        SAV6XY { Version: GameVersion.X or GameVersion.Y } or
        SAV6AO { Version: GameVersion.OR or GameVersion.AS } or
        SAV7SM { Version: GameVersion.SN or GameVersion.MN } or
        SAV7USUM { Version: GameVersion.US or GameVersion.UM };

    internal static void ValidateSlots(SaveFile save)
    {
        void Check(PKM pk, bool party)
        {
            if (pk.Species == 0 && !party) return;
            if (pk.Species == 0 || pk.Species > save.MaxSpeciesID || !pk.ChecksumValid)
                throw new InvalidDataException("Invalid 3DS Pokémon data.");
        }

        for (var i = 0; i < save.PartyCount; i++)
            Check(save.GetPartySlotAtIndex(i), true);
        for (var box = 0; box < save.BoxCount; box++)
            for (var slot = 0; slot < save.BoxSlotCount; slot++)
                Check(save.GetBoxSlotAtIndex(box, slot), false);
    }
}
