using PKHeX.Core;

namespace PokeSaveManager.Core.Records;

public sealed class RecordsService
{
    private static readonly HashSet<int> Gen3KeyIds =
    [
        0, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 21, 23, 24, 30, 32, 36, 37, 42, 46,
    ];

    private static readonly HashSet<int> Gen5KeyIds =
    [
        0, 1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 20, 21, 24, 25, 32, 33, 46, 47, 48, 71, 77, 87,
    ];

    public RecordsCapabilities GetCapabilities(SaveFile? save) => save switch
    {
        null => new RecordsCapabilities(
            RecordsSupportMode.Unsupported,
            IsSupported: false,
            TotalCount: 0,
            Record32Count: 0,
            Record16Count: 0,
            ShortBadge: "Needs Save",
            Summary: "Open a save in Saves tab first",
            UnavailableReason: "Open a save in the Saves tab to inspect or edit Records."),

        SAV3 sav3 => CreateGen3Capabilities(sav3),

        SAV4 sav4 => CreateGen4Capabilities(sav4),

        SAV5 => new RecordsCapabilities(
            RecordsSupportMode.Gen5,
            IsSupported: true,
            TotalCount: Record5.Record32 + Record5.Record16,
            Record32Count: Record5.Record32,
            Record16Count: Record5.Record16,
            ShortBadge: "Gen 5",
            Summary: $"{Record5.Record32 + Record5.Record16} records (Record5)"),

        SAV1 or SAV2 => new RecordsCapabilities(
            RecordsSupportMode.Unsupported,
            IsSupported: false,
            TotalCount: 0,
            Record32Count: 0,
            Record16Count: 0,
            ShortBadge: "Gen 3–5",
            Summary: "Not available in Gen 1–2",
            UnavailableReason: "Generations 1 and 2 do not store a save Records block."),

        _ => new RecordsCapabilities(
            RecordsSupportMode.Unsupported,
            IsSupported: false,
            TotalCount: 0,
            Record32Count: 0,
            Record16Count: 0,
            ShortBadge: "Gen 3–5",
            Summary: "Not supported for this save",
            UnavailableReason: "This save file does not expose a supported Records block."),
    };

    public IReadOnlyList<SaveRecordEntry> GetAllRecords(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);

        if (save is SAV3 sav3)
        {
            var items = Record3.GetItems(sav3);
            var list = new List<SaveRecordEntry>(items.Count);
            foreach (var item in items)
            {
                var id = item.Value;
                var val = sav3.GetRecord(id);
                list.Add(new SaveRecordEntry(
                    Id: id,
                    RawIndex: id,
                    Kind: RecordStorageKind.Gen3UInt32,
                    Name: item.Text,
                    Value: val,
                    MaxValue: uint.MaxValue,
                    IsKeyRecord: Gen3KeyIds.Contains(id),
                    Category: "Record3") { Origin = save });
            }

            return list;
        }

        if (save is SAV4 sav4)
        {
            var rec = sav4.Records;
            try
            {
                var r32Count = rec.Record32;
                var r16Count = Record4.Record16;
                var scoreIndex = rec.ScoreIndex;
                var list = new List<SaveRecordEntry>(r32Count + r16Count);

                for (var i = 0; i < r32Count; i++)
                {
                    var val = rec.GetRecord32(i);
                    var max = rec.GetMax32(i);
                    var isScore = i == scoreIndex;
                    var name = isScore ? "Trainer Score" : GetGen4RecordName(sav4, i, $"32-bit Record #{i:D2}");
                    var isKey = isScore || i <= 15 || val > 0;
                    list.Add(new SaveRecordEntry(
                        Id: i,
                        RawIndex: i,
                        Kind: RecordStorageKind.Record32,
                        Name: name,
                        Value: val,
                        MaxValue: max,
                        IsKeyRecord: isKey,
                        Category: "32-bit") { Origin = save });
                }

                for (var i = 0; i < r16Count; i++)
                {
                    var val = rec.GetRecord16(i);
                    var max = rec.GetMax16(i);
                    list.Add(new SaveRecordEntry(
                        Id: r32Count + i,
                        RawIndex: i,
                        Kind: RecordStorageKind.Record16,
                        Name: GetGen4RecordName(sav4, r32Count + i, $"16-bit Record #{i:D2}"),
                        Value: val,
                        MaxValue: max,
                        IsKeyRecord: false,
                        Category: "16-bit") { Origin = save });
                }

                return list;
            }
            finally
            {
                rec.EndAccess();
            }
        }

        if (save is SAV5 sav5)
        {
            var rec = sav5.Records;
            try
            {
                int r32Count = Record5.Record32;
                int r16Count = Record5.Record16;
                var list = new List<SaveRecordEntry>(r32Count + r16Count);

                for (var i = 0; i < r32Count; i++)
                {
                    var val = rec.GetRecord32(i);
                    var max = Record5.GetMax32(i);
                    var name = ResolveGen5Name(i);
                    list.Add(new SaveRecordEntry(
                        Id: i,
                        RawIndex: i,
                        Kind: RecordStorageKind.Record32,
                        Name: name,
                        Value: val,
                        MaxValue: max,
                        IsKeyRecord: Gen5KeyIds.Contains(i),
                        Category: "32-bit") { Origin = save });
                }

                for (var i = 0; i < r16Count; i++)
                {
                    var id = r32Count + i;
                    var val = rec.GetRecord16(i);
                    var max = Record5.GetMax16(i);
                    var name = ResolveGen5Name(id);
                    list.Add(new SaveRecordEntry(
                        Id: id,
                        RawIndex: i,
                        Kind: RecordStorageKind.Record16,
                        Name: name,
                        Value: val,
                        MaxValue: max,
                        IsKeyRecord: Gen5KeyIds.Contains(id),
                        Category: "16-bit") { Origin = save });
                }

                return list;
            }
            finally
            {
                rec.EndAccess();
            }
        }

        return [];
    }

    public IReadOnlyList<SaveRecordEntry> FilterRecords(
        IReadOnlyList<SaveRecordEntry> all,
        RecordFilterMode filter,
        string? query)
    {
        ArgumentNullException.ThrowIfNull(all);
        var trimmed = query?.Trim() ?? string.Empty;
        var hasQuery = trimmed.Length > 0;

        var result = new List<SaveRecordEntry>(all.Count);
        foreach (var entry in all)
        {
            var matchesFilter = filter switch
            {
                RecordFilterMode.KeyOnly => entry.IsKeyRecord,
                RecordFilterMode.NonZero => entry.Value > 0,
                RecordFilterMode.Only32Bit => entry.Kind is RecordStorageKind.Record32 or RecordStorageKind.Gen3UInt32,
                RecordFilterMode.Only16Bit => entry.Kind == RecordStorageKind.Record16,
                _ => true,
            };

            if (!matchesFilter)
            {
                continue;
            }

            if (hasQuery &&
                !entry.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase) &&
                !entry.Id.ToString().Contains(trimmed, StringComparison.OrdinalIgnoreCase) &&
                !entry.RawIndex.ToString().Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(entry);
        }

        return result;
    }

    public uint SetRecordValue(SaveFile save, SaveRecordEntry entry, uint newValue)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(entry);

        if (!ReferenceEquals(save, entry.Origin))
            throw new InvalidOperationException("This record belongs to another save. Reload the records list.");

        var index = entry.RawIndex;
        if (save is SAV3 sav3 && entry.Kind == RecordStorageKind.Gen3UInt32 &&
            entry.Id == index && Record3.GetItems(sav3).Any(item => item.Value == index))
        {
            sav3.SetRecord(index, newValue);
            return sav3.GetRecord(index);
        }

        if (save is SAV4 sav4)
        {
            var rec = sav4.Records;
            try
            {
                if (entry.Kind == RecordStorageKind.Record32 && entry.Id == index && (uint)index < rec.Record32)
                {
                    rec.SetRecord32(index, Math.Min(newValue, rec.GetMax32(index)));
                    return rec.GetRecord32(index);
                }
                if (entry.Kind == RecordStorageKind.Record16 && entry.Id == rec.Record32 + index &&
                    (uint)index < Record4.Record16)
                {
                    rec.SetRecord16(index, (ushort)Math.Min(newValue, rec.GetMax16(index)));
                    return rec.GetRecord16(index);
                }
            }
            finally
            {
                rec.EndAccess();
            }
        }

        if (save is SAV5 sav5)
        {
            var rec = sav5.Records;
            try
            {
                if (entry.Kind == RecordStorageKind.Record32 && entry.Id == index && (uint)index < Record5.Record32)
                {
                    rec.SetRecord32(index, Math.Min(newValue, Record5.GetMax32(index)));
                    return rec.GetRecord32(index);
                }
                if (entry.Kind == RecordStorageKind.Record16 && entry.Id == Record5.Record32 + index &&
                    (uint)index < Record5.Record16)
                {
                    rec.SetRecord16(index, (ushort)Math.Min(newValue, Record5.GetMax16(index)));
                    return rec.GetRecord16(index);
                }
            }
            finally
            {
                rec.EndAccess();
            }
        }

        throw new InvalidOperationException("This record is unavailable in the current save. Reload the records list.");
    }

    private static RecordsCapabilities CreateGen3Capabilities(SAV3 sav3)
    {
        var count = Record3.GetItems(sav3).Count;
        return new RecordsCapabilities(
            RecordsSupportMode.Gen3,
            IsSupported: true,
            TotalCount: count,
            Record32Count: count,
            Record16Count: 0,
            ShortBadge: "Gen 3",
            Summary: $"{count} records (Record3)");
    }

    private static RecordsCapabilities CreateGen4Capabilities(SAV4 sav4)
    {
        var r32 = sav4.Records.Record32;
        var r16 = Record4.Record16;
        return new RecordsCapabilities(
            RecordsSupportMode.Gen4,
            IsSupported: true,
            TotalCount: r32 + r16,
            Record32Count: r32,
            Record16Count: r16,
            ShortBadge: "Gen 4",
            Summary: $"{r32 + r16} records (Record4)");
    }

    private static string GetGen4RecordName(SAV4 save, int id, string fallback)
    {
        // IDs verified against the Platinum game's generated/game_records.txt.
        if (save is not SAV4Pt)
            return fallback;
        return id switch
        {
            0 => "Steps",
            4 => "Berries Planted",
            7 => "Wild Battles Fought",
            8 => "Trainer Battles Fought",
            9 => "Pokémon Caught",
            10 => "Fish Caught",
            11 => "Eggs Hatched",
            12 => "Pokémon Evolved",
            19 => "Local Link Trades",
            24 => "Wi-Fi Trades",
            35 => "Money Spent",
            40 => "Pokémon Deposited in Day Care",
            73 => "Times Entered Hall of Fame",
            _ => fallback,
        };
    }

    private static string ResolveGen5Name(int id)
    {
        if (RecordLists.RecordList_5.TryGetValue(id, out var raw) &&
            !string.IsNullOrWhiteSpace(raw) &&
            !string.Equals(raw.Trim(), "???", StringComparison.Ordinal))
        {
            return raw.Replace("Tottal", "Total", StringComparison.Ordinal);
        }

        return $"Record #{id:D3}";
    }
}
