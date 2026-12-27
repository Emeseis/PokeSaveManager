using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using PKHeX.Core;

namespace PokeSaveManager.Core.Saves;

public enum SaveLoadFailureReason
{
    None = 0,
    EmptyData = 1,
    UnrecognizedFormat = 2,
    UnsupportedGeneration = 3,
    UnexportableOrCorrupt = 4,
}

public sealed record SaveLoadResult(
    bool Success,
    SaveFile? SaveFile,
    SaveLoadFailureReason FailureReason,
    string? ErrorMessage,
    byte? DetectedGeneration)
{
    public static SaveLoadResult Ok(SaveFile saveFile) =>
        new(true, saveFile, SaveLoadFailureReason.None, null, saveFile.Generation);

    public static SaveLoadResult Fail(
        SaveLoadFailureReason reason,
        string errorMessage,
        byte? detectedGeneration = null) =>
        new(false, null, reason, errorMessage, detectedGeneration);
}

public static class SaveFileLoader
{
    public const byte MinSupportedGeneration = 1;
    public const byte MaxSupportedGeneration = 7;
    private const int MaxPartySize = 6;

    public static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".srm", ".sav", ".dsv" };

    public static SaveLoadResult LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var data = SaveSource.ReadAllBytes(filePath);
        return Load(data, filePath);
    }

    public static bool TryLoadFromFile(string filePath, [NotNullWhen(true)] out SaveFile? saveFile)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            saveFile = null;
            return false;
        }

        var result = LoadFromFile(filePath);
        saveFile = result.SaveFile;
        return result.Success;
    }

    public static bool TryLoad(
        byte[] data,
        string? filePathOrName,
        [NotNullWhen(true)] out SaveFile? saveFile)
    {
        var result = Load(data, filePathOrName);
        saveFile = result.SaveFile;
        return result.Success;
    }

    public static SaveLoadResult Load(byte[] data, string? filePathOrName = null)
    {
        if (data is null || data.Length == 0)
        {
            return SaveLoadResult.Fail(
                SaveLoadFailureReason.EmptyData,
                "The save file is empty.");
        }

        if (ThreeDsSave.IsCandidateSize(data.Length))
        {
            try
            {
                var threeDs = ThreeDsSave.Parse(data);
                ThreeDsSave.ValidateSlots(threeDs);
                if (!string.IsNullOrWhiteSpace(filePathOrName))
                    threeDs.Metadata.SetExtraInfo(filePathOrName);
                return SaveLoadResult.Ok(threeDs);
            }
            catch (InvalidDataException ex)
            {
                return SaveLoadResult.Fail(SaveLoadFailureReason.UnexportableOrCorrupt, ex.Message);
            }
        }

        SaveUtil.TryGetSaveFile(data, out var saveFile, filePathOrName);

        // Gen 4 and Gen 5 raw saves share the exact 512 KiB size (and .dsv adds a trailing footer).
        // Keep a checksum-valid Gen 4 or Gen 5 save from PKHeX; otherwise prefer a checksum-valid Gen 5 footer.
        if (saveFile is not (SAV4 { ChecksumsValid: true } or SAV5 { ChecksumsValid: true }))
        {
            ReadOnlySpan<byte> rawSpan = saveFile is { Metadata.HasFooter: true }
                ? saveFile.Data
                : data;

            if (rawSpan.Length == SaveUtil.SIZE_G5RAW &&
                TryLoadGen5ByFooter(rawSpan, out var gen5Save))
            {
                if (saveFile is not null)
                {
                    gen5Save.Metadata.ShareExtraInfo(saveFile.Metadata);
                }

                saveFile = gen5Save;
            }
        }

        if (saveFile is null)
        {
            return SaveLoadResult.Fail(
                SaveLoadFailureReason.UnrecognizedFormat,
                "Save format not recognized by PKHeX.Core.");
        }

        if (!string.IsNullOrWhiteSpace(filePathOrName))
        {
            saveFile.Metadata.SetExtraInfo(filePathOrName);
            InferFireRedLeafGreenVersion(saveFile, filePathOrName);
        }

        if (saveFile.Generation <= 3)
        {
            SaveLanguage.TryRevise(saveFile);
        }

        // Raw mainline 3DS formats are accepted only by the strict reader above.
        if (saveFile.Generation is < MinSupportedGeneration or > 5)
        {
            return SaveLoadResult.Fail(
                SaveLoadFailureReason.UnsupportedGeneration,
                "Unsupported game or save container.",
                saveFile.Generation);
        }

        if (!saveFile.State.Exportable || saveFile.PartyCount > MaxPartySize)
        {
            return SaveLoadResult.Fail(
                SaveLoadFailureReason.UnexportableOrCorrupt,
                "Incompatible save or invalid structure (possibly an unsupported ROM hack or corrupt file).",
                saveFile.Generation);
        }

        return SaveLoadResult.Ok(saveFile);
    }

    private static void InferFireRedLeafGreenVersion(SaveFile saveFile, string filePathOrName)
    {
        if (saveFile is not SAV3FRLG frlg)
        {
            return;
        }

        var fileName = Path.GetFileName(filePathOrName);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        if (fileName.Contains("leafgreen", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("leaf green", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("leaf_", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("bpg", StringComparison.OrdinalIgnoreCase))
        {
            if (frlg.Version != GameVersion.LG)
            {
                frlg.ResetPersonal(GameVersion.LG);
            }
        }
        else if (fileName.Contains("firered", StringComparison.OrdinalIgnoreCase) ||
                 fileName.Contains("fire red", StringComparison.OrdinalIgnoreCase) ||
                 fileName.Contains("fire_", StringComparison.OrdinalIgnoreCase) ||
                 fileName.Contains("bpr", StringComparison.OrdinalIgnoreCase))
        {
            if (frlg.Version != GameVersion.FR)
            {
                frlg.ResetPersonal(GameVersion.FR);
            }
        }
    }

    private static bool TryLoadGen5ByFooter(
        ReadOnlySpan<byte> data,
        [NotNullWhen(true)] out SaveFile? saveFile)
    {
        saveFile = null;
        if (data.Length != SaveUtil.SIZE_G5RAW)
        {
            return false;
        }

        var rawCopy = data.ToArray();
        if (HasValidGen5Footer(data, SaveUtil.SIZE_G5BW, 0x8C))
        {
            saveFile = new SAV5BW(rawCopy);
            return true;
        }

        if (HasValidGen5Footer(data, SaveUtil.SIZE_G5B2W2, 0x94))
        {
            saveFile = new SAV5B2W2(rawCopy);
            return true;
        }

        return false;
    }

    private static bool HasValidGen5Footer(ReadOnlySpan<byte> data, int mainSize, int infoLength)
    {
        var footer = data.Slice(mainSize - 0x100, infoLength + 0x10);
        var stored = BinaryPrimitives.ReadUInt16LittleEndian(footer[^2..]);
        var actual = Checksums.CRC16_CCITT(footer[..infoLength]);
        return stored == actual;
    }
}
