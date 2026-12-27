using System.Diagnostics.CodeAnalysis;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Saves;

public sealed class SaveSession
{
    private const int MaxPartySize = 6;

    private readonly int[] _boxOccupiedCounts;

    public bool IsThreeDs => SaveFile.Generation is 6 or 7;
    public SaveFile SaveFile { get; private set; }
    public string? FilePath { get; }
    public string FileName { get; }
    internal string? SourceHash { get; private set; }
    public bool HasDirectFilePath => !string.IsNullOrWhiteSpace(FilePath);
    public bool IsDirty { get; private set; }
    public int Revision { get; private set; }
    public int PartyCount => Math.Min(SaveFile.PartyCount, MaxPartySize);
    public int BoxCount => SaveFile.BoxCount;
    public int BoxSlotCount => SaveFile.BoxSlotCount;

    public SaveSession(SaveFile saveFile, string filePath)
    {
        ArgumentNullException.ThrowIfNull(saveFile);
        if (saveFile.Generation >= 6)
            throw new InvalidOperationException("Open 3DS saves through the validated file or byte loader.");
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        SaveFile = saveFile;
        FilePath = Path.GetFullPath(filePath);
        FileName = Path.GetFileName(FilePath);
        SourceHash = SaveBackupService.GetFileHash(FilePath);
        _boxOccupiedCounts = CreateBoxOccupancyCache(saveFile.BoxCount);
    }

    private SaveSession(SaveFile saveFile, string fileName, string? filePath)
    {
        SaveFile = saveFile;
        FilePath = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFullPath(filePath);
        FileName = string.IsNullOrWhiteSpace(fileName) ? "save.sav" : Path.GetFileName(fileName);
        _boxOccupiedCounts = CreateBoxOccupancyCache(saveFile.BoxCount);
    }

    private static int[] CreateBoxOccupancyCache(int boxCount)
    {
        var counts = new int[Math.Max(0, boxCount)];
        Array.Fill(counts, -1);
        return counts;
    }

    public void ApplyParseSettings() => PkhexLegalityContext.SetActiveSave(SaveFile);

    public static SaveSession OpenFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = Path.GetFullPath(filePath);
        return OpenFromBytes(SaveSource.ReadAllBytes(fullPath), Path.GetFileName(fullPath), fullPath);
    }

    public static SaveSession OpenFromBytes(
        byte[] data, string fileName, string? filePath = null, string? sourceHash = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var hash = filePath is null ? null : sourceHash ?? SaveBackupService.HashBytes(data);
        var result = SaveFileLoader.Load(data, filePath ?? fileName);
        if (!result.Success || result.SaveFile is null)
        {
            throw new InvalidOperationException(
                result.ErrorMessage ?? $"Could not open save '{fileName}'.");
        }

        return new SaveSession(result.SaveFile, fileName, filePath) { SourceHash = hash };
    }

    public SaveSession CreateWorkingCopy()
    {
        // PKHeX export can update checksums and mirror blocks in the source buffer.
        var sourceBuffer = SaveFile.Data.ToArray();
        try
        {
            return OpenFromBytes(SerializeForExport(), FileName, FilePath, SourceHash);
        }
        finally
        {
            sourceBuffer.AsSpan().CopyTo(SaveFile.Data);
        }
    }

    public PKM GetSlot(PokemonSlotRef slot) => slot.IsParty
        ? GetPartySlot(slot.SlotIndex)
        : GetBoxSlot(slot.BoxIndex, slot.SlotIndex);

    public bool IsProtected(PokemonSlotRef slot) =>
        IsThreeDs && slot.IsBox && SaveFile.IsBoxSlotOverwriteProtected(slot.BoxIndex, slot.SlotIndex);

    public void SetSlot(PokemonSlotRef slot, PKM pokemon, EntityImportSettings settings = default)
    {
        if (slot.IsParty)
        {
            SetPartySlot(slot.SlotIndex, pokemon, settings);
        }
        else
        {
            SetBoxSlot(slot.BoxIndex, slot.SlotIndex, pokemon, settings);
        }
    }

    public void ClearSlot(PokemonSlotRef slot)
    {
        if (slot.IsParty)
        {
            ClearPartySlot(slot.SlotIndex);
        }
        else
        {
            ClearBoxSlot(slot.BoxIndex, slot.SlotIndex);
        }
    }

    public PKM GetPartySlot(int slotIndex)
    {
        if ((uint)slotIndex >= MaxPartySize)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), "Party index must be between 0 and 5.");
        }

        return SaveFile.GetPartySlotAtIndex(slotIndex);
    }

    public PKM GetBoxSlot(int box, int slot)
    {
        ValidateBoxSlot(box, slot);
        return SaveFile.GetBoxSlotAtIndex(box, slot);
    }

    public void SetPartySlot(
        int slotIndex,
        PKM pokemon,
        EntityImportSettings settings = default)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        if ((uint)slotIndex >= MaxPartySize)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), "Party index must be between 0 and 5.");
        }

        if (GetPartyReplacementError(slotIndex, pokemon) is { } error)
            throw new InvalidOperationException(error);

        if (pokemon.Species != 0)
            pokemon.RefreshChecksum();

        SaveFile.SetPartySlotAtIndex(pokemon, slotIndex, settings);
        CompactParty();
        IsDirty = true;
        Revision++;
    }

    public void ClearPartySlot(int slotIndex) =>
        SetPartySlot(slotIndex, SaveFile.BlankPKM, EntityImportSettings.None);

    internal string? GetPartyReplacementError(int index, PKM? replacement)
    {
        var current = GetPartySlot(index);
        if (current.Species == 0)
            return null;
        if (replacement is not { Species: > 0 } && PartyCount <= 1)
            return "Party cannot be empty.";
        if (current.IsEgg || replacement is { Species: > 0, IsEgg: false })
            return null;

        for (var i = 0; i < PartyCount; i++)
        {
            if (i != index && GetPartySlot(i) is { Species: > 0, IsEgg: false })
                return null;
        }
        return "Party must keep at least one Pokémon that is not an Egg.";
    }

    public void SetBoxSlot(
        int box,
        int slot,
        PKM pokemon,
        EntityImportSettings settings = default)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        ValidateBoxSlot(box, slot);
        if (IsProtected(PokemonSlotRef.Box(box, slot)))
            throw new InvalidOperationException("This Box slot is protected.");

        if (pokemon.Species != 0)
        {
            pokemon.RefreshChecksum();
        }

        SaveFile.SetBoxSlotAtIndex(pokemon, box, slot, settings);
        CompactBoxIfGen12(box);
        InvalidateBoxCountCache(box);
        IsDirty = true;
        Revision++;
    }

    public void ClearBoxSlot(int box, int slot)
    {
        ValidateBoxSlot(box, slot);
        if (IsProtected(PokemonSlotRef.Box(box, slot)))
            throw new InvalidOperationException("This Box slot is protected.");
        SaveFile.SetBoxSlotAtIndex(SaveFile.BlankPKM, box, slot);
        CompactBoxIfGen12(box);
        InvalidateBoxCountCache(box);
        IsDirty = true;
        Revision++;
    }

    public bool TrySwapSlots(
        PokemonSlotRef source,
        PokemonSlotRef target,
        [NotNullWhen(false)] out string? error)
    {
        if (source == target)
        {
            error = "Source and destination are the same slot.";
            return false;
        }

        if (IsProtected(source) || IsProtected(target))
        {
            error = "A selected Box slot is protected.";
            return false;
        }
        var sourcePkm = GetSlot(source);
        var targetPkm = GetSlot(target);

        if (sourcePkm.Species == 0 && targetPkm.Species == 0)
        {
            error = "Both selected slots are empty.";
            return false;
        }

        var sourceClone = sourcePkm.Clone();
        var targetClone = targetPkm.Clone();
        if (source.IsParty && target.IsParty)
        {
            SaveFile.SetPartySlotAtIndex(targetClone, source.SlotIndex, EntityImportSettings.None);
            SaveFile.SetPartySlotAtIndex(sourceClone, target.SlotIndex, EntityImportSettings.None);
            CompactParty();
            MarkDirty();
        }
        else
        {
            if (source.IsParty && GetPartyReplacementError(source.SlotIndex, targetClone) is { } sourceError)
            {
                error = sourceError;
                return false;
            }
            if (target.IsParty && GetPartyReplacementError(target.SlotIndex, sourceClone) is { } targetError)
            {
                error = targetError;
                return false;
            }
            SetSlot(source, targetClone, EntityImportSettings.None);
            SetSlot(target, sourceClone, EntityImportSettings.None);
        }

        error = null;
        return true;
    }

    public bool TryFindFirstEmptyPartySlot(out PokemonSlotRef destination)
    {
        destination = default;
        if (!SaveFile.HasParty || PartyCount >= MaxPartySize)
        {
            return false;
        }

        for (var i = 0; i < MaxPartySize; i++)
        {
            if (GetPartySlot(i).Species == 0)
            {
                destination = PokemonSlotRef.Party(i);
                return true;
            }
        }

        return false;
    }

    public bool TryFindFirstEmptyBoxSlot(int preferredBox, out PokemonSlotRef destination)
    {
        destination = default;
        if (BoxCount <= 0)
        {
            return false;
        }

        var startBox = Math.Clamp(preferredBox, 0, BoxCount - 1);
        for (var offset = 0; offset < BoxCount; offset++)
        {
            var box = (startBox + offset) % BoxCount;
            for (var s = 0; s < BoxSlotCount; s++)
            {
                if (!IsProtected(PokemonSlotRef.Box(box, s)) && GetBoxSlot(box, s).Species == 0)
                {
                    destination = PokemonSlotRef.Box(box, s);
                    return true;
                }
            }
        }

        return false;
    }

    public bool TryCloneToEmptyBoxSlot(
        PokemonSlotRef source,
        int preferredBox,
        out PokemonSlotRef destination,
        [NotNullWhen(false)] out string? error)
    {
        destination = default;

        var sourcePkm = GetSlot(source);
        if (sourcePkm.Species == 0)
        {
            error = "The selected slot is empty.";
            return false;
        }

        if (BoxCount <= 0)
        {
            error = "This save has no available Boxes.";
            return false;
        }

        if (!TryFindFirstEmptyBoxSlot(preferredBox, out destination))
        {
            error = "All Boxes are full.";
            return false;
        }

        var clone = sourcePkm.Clone();
        SetBoxSlot(destination.BoxIndex, destination.SlotIndex, clone, EntityImportSettings.None);
        error = null;
        return true;
    }

    public bool TryDeleteSlot(
        PokemonSlotRef slot,
        [NotNullWhen(false)] out string? error)
    {
        if (IsProtected(slot))
        {
            error = "This Box slot is protected.";
            return false;
        }
        var existing = GetSlot(slot);
        if (existing.Species == 0)
        {
            error = "The slot is already empty.";
            return false;
        }

        if (slot.IsParty && GetPartyReplacementError(slot.SlotIndex, null) is { } partyError)
        {
            error = partyError;
            return false;
        }

        ClearSlot(slot);
        error = null;
        return true;
    }

    public string GetBoxDisplayName(int box)
    {
        if ((uint)box >= (uint)BoxCount)
        {
            throw new ArgumentOutOfRangeException(nameof(box));
        }

        if (SaveFile is IBoxDetailNameRead boxNames)
        {
            var name = boxNames.GetBoxName(box).Trim();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return $"Box {box + 1} — {name}";
            }
        }

        return $"Box {box + 1}";
    }

    public int CountOccupiedInBox(int box)
    {
        if ((uint)box >= (uint)BoxCount)
        {
            throw new ArgumentOutOfRangeException(nameof(box));
        }

        if ((uint)box < (uint)_boxOccupiedCounts.Length && _boxOccupiedCounts[box] >= 0)
        {
            return _boxOccupiedCounts[box];
        }

        var count = 0;
        for (var s = 0; s < BoxSlotCount; s++)
        {
            if (GetBoxSlot(box, s).Species > 0)
            {
                count++;
            }
        }

        if ((uint)box < (uint)_boxOccupiedCounts.Length)
        {
            _boxOccupiedCounts[box] = count;
        }

        return count;
    }

    private void InvalidateBoxCountCache(int box)
    {
        if ((uint)box < (uint)_boxOccupiedCounts.Length)
        {
            _boxOccupiedCounts[box] = -1;
        }
    }

    public string GetShortSaveBadge()
    {
        var game = SaveDiscoveryService.GetGameDisplayName(SaveFile.Version, SaveFile.Generation)
            .Replace("Pokémon ", string.Empty, StringComparison.Ordinal);
        return $"[G{SaveFile.Generation}] {game}";
    }

    public byte[] SerializeForExport()
    {
        var bytes = SaveFile.Write().ToArray();
        if (bytes.Length == 0)
        {
            throw new InvalidOperationException("PKHeX.Core produced 0 bytes when serializing the save.");
        }

        if (IsThreeDs)
        {
            var check = ThreeDsSave.Parse((byte[])bytes.Clone());
            if (check.GetType() != SaveFile.GetType() || check.Version != SaveFile.Version)
                throw new InvalidDataException("The exported 3DS save changed format.");
            ThreeDsSave.ValidateSlots(check);
        }
        return bytes;
    }

    public void MarkDirty()
    {
        SaveFile.State.Edited = true;
        IsDirty = true;
        Revision++;
    }

    internal void PublishWorkingCopy(SaveSession working)
    {
        SaveFile = working.SaveFile;
        Array.Fill(_boxOccupiedCounts, -1);
        MarkDirty();
    }

    internal byte[] GetSlotSnapshot(PokemonSlotRef slot) =>
        GetSlotSnapshot(slot, GetSlot(slot));

    internal static byte[] GetSlotSnapshot(PokemonSlotRef slot, PKM pokemon)
    {
        var bytes = new byte[slot.IsParty ? pokemon.SIZE_PARTY : pokemon.SIZE_STORED];
        if (slot.IsParty)
            pokemon.WriteDecryptedDataParty(bytes);
        else
            pokemon.WriteDecryptedDataStored(bytes);
        return bytes;
    }

    public string? GetSourceHash() => SourceHash;

    public void MarkPersisted(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        SourceHash = hash;
        IsDirty = false;
    }

    public void MarkClean() => IsDirty = false;

    public SaveWriteResult Save(SaveBackupService backupService, DateTimeOffset? timestampUtc = null)
    {
        ArgumentNullException.ThrowIfNull(backupService);
        if (!HasDirectFilePath || FilePath is null)
        {
            throw new InvalidOperationException("Session has no direct disk path; export via SAF instead.");
        }

        var result = backupService.SaveWithBackup(SaveFile, FilePath, SourceHash, timestampUtc);
        MarkPersisted(result.ContentHash!);
        return result;
    }

    private void ValidateBoxSlot(int box, int slot)
    {
        if ((uint)box >= (uint)SaveFile.BoxCount)
        {
            throw new ArgumentOutOfRangeException(nameof(box), $"Invalid box: {box} (total: {SaveFile.BoxCount}).");
        }

        if ((uint)slot >= (uint)SaveFile.BoxSlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), $"Invalid slot: {slot} (total: {SaveFile.BoxSlotCount}).");
        }
    }

    private void CompactParty()
    {
        var nonBlank = new List<PKM>(MaxPartySize);
        var sawBlank = false;
        var needsCompaction = false;
        for (var i = 0; i < MaxPartySize; i++)
        {
            var pkm = SaveFile.GetPartySlotAtIndex(i);
            if (pkm.Species != 0)
            {
                if (sawBlank)
                {
                    needsCompaction = true;
                }
                nonBlank.Add(pkm);
            }
            else
            {
                sawBlank = true;
            }
        }

        if (!needsCompaction)
        {
            return;
        }

        for (var i = 0; i < nonBlank.Count; i++)
        {
            SaveFile.SetPartySlotAtIndex(nonBlank[i], i, EntityImportSettings.None);
        }

        for (var i = nonBlank.Count; i < MaxPartySize; i++)
        {
            SaveFile.SetPartySlotAtIndex(SaveFile.BlankPKM, i, EntityImportSettings.None);
        }
    }

    private void CompactBoxIfGen12(int box)
    {
        if (SaveFile.Context is not (EntityContext.Gen1 or EntityContext.Gen2))
        {
            return;
        }

        var slotCount = SaveFile.BoxSlotCount;
        var nonBlank = new List<PKM>(slotCount);
        var sawBlank = false;
        var needsCompaction = false;
        for (var i = 0; i < slotCount; i++)
        {
            var pkm = SaveFile.GetBoxSlotAtIndex(box, i);
            if (pkm.Species != 0)
            {
                if (sawBlank)
                {
                    needsCompaction = true;
                }
                nonBlank.Add(pkm);
            }
            else
            {
                sawBlank = true;
            }
        }

        if (!needsCompaction)
        {
            return;
        }

        for (var i = 0; i < nonBlank.Count; i++)
        {
            SaveFile.SetBoxSlotAtIndex(nonBlank[i], box, i, EntityImportSettings.None);
        }

        for (var i = nonBlank.Count; i < slotCount; i++)
        {
            SaveFile.SetBoxSlotAtIndex(SaveFile.BlankPKM, box, i, EntityImportSettings.None);
        }
    }
}
