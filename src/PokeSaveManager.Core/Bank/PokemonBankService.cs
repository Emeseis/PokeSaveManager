using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Bank;

public sealed partial class PokemonBankService
{
    public const string DefaultRgdsDatabasePath = "/storage/emulated/0/PokeSaveManager/bank.db";
    public const string DefaultTag = "General";

    private readonly string _databasePath;
    private readonly string _connectionString;
    private bool _initialized;
    private readonly object _initLock = new();

    private static readonly Lazy<bool> NativeProvider = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
        return true;
    });

    public string DatabasePath => _databasePath;

    public static string GetNativeSqliteVersion()
    {
        _ = NativeProvider.Value;
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sqlite_version();";
        return (string?)command.ExecuteScalar() ?? "unknown";
    }

    public PokemonBankService(string? databasePath = null)
    {
        _databasePath = string.IsNullOrWhiteSpace(databasePath)
            ? DefaultRgdsDatabasePath
            : Path.GetFullPath(databasePath);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        };
        _connectionString = builder.ToString();
    }

    public void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        lock (_initLock)
        {
            if (_initialized)
            {
                return;
            }

            var parentDir = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrWhiteSpace(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA user_version = 1;
                CREATE TABLE IF NOT EXISTS bank_entries (
                    id          INTEGER PRIMARY KEY AUTOINCREMENT,
                    species     INTEGER NOT NULL,
                    form        INTEGER NOT NULL,
                    gender      INTEGER NOT NULL,
                    level       INTEGER NOT NULL,
                    is_shiny    INTEGER NOT NULL,
                    is_egg      INTEGER NOT NULL,
                    generation  INTEGER NOT NULL,
                    pkm_ext     TEXT    NOT NULL,
                    nickname    TEXT    NOT NULL,
                    ot_name     TEXT    NOT NULL,
                    source_save TEXT    NULL,
                    box_tag     TEXT    NOT NULL DEFAULT 'General',
                    notes       TEXT    NULL,
                    data_sha256 TEXT    NOT NULL,
                    pkm_blob    BLOB    NOT NULL,
                    added_utc   TEXT    NOT NULL
                );
                CREATE TABLE IF NOT EXISTS pending_withdrawals (
                    entry_id   INTEGER PRIMARY KEY,
                    entry_hash TEXT NOT NULL,
                    target     TEXT NOT NULL,
                    before_hash TEXT NOT NULL,
                    after_hash  TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_bank_species ON bank_entries(species);
                CREATE INDEX IF NOT EXISTS idx_bank_tag     ON bank_entries(box_tag);
                CREATE INDEX IF NOT EXISTS idx_bank_sha256  ON bank_entries(data_sha256);
                CREATE INDEX IF NOT EXISTS idx_bank_gen     ON bank_entries(generation);
                """;
            cmd.ExecuteNonQuery();
            _initialized = true;
        }
    }

    public bool TryAddPokemon(
        PKM pokemon,
        string? boxTag,
        string? sourceSave,
        bool skipIfDuplicate,
        out long insertedId)
    {
        ArgumentNullException.ThrowIfNull(pokemon);
        insertedId = 0;
        if (pokemon.Species == 0)
        {
            return false;
        }

        EnsureInitialized();
        var blob = SerializeStored(pokemon);
        var hash = ComputeSha256Hex(blob);
        var tag = NormalizeTag(boxTag);

        using var conn = OpenConnection();
        if (skipIfDuplicate && HashExists(conn, hash))
        {
            return false;
        }

        insertedId = InsertRow(conn, null, pokemon, blob, hash, tag, sourceSave, DateTimeOffset.UtcNow);
        return true;
    }

    public BankImportResult AddRange(
        IEnumerable<PKM> pokemonList,
        string? boxTag = null,
        string? sourceSave = null,
        bool skipDuplicates = true)
    {
        ArgumentNullException.ThrowIfNull(pokemonList);
        EnsureInitialized();

        var tag = NormalizeTag(boxTag);
        var added = 0;
        var skipped = 0;
        var failed = 0;
        var now = DateTimeOffset.UtcNow;

        using var conn = OpenConnection();
        HashSet<string>? existingHashes = null;
        if (skipDuplicates)
        {
            existingHashes = LoadAllHashes(conn);
        }

        using var tx = conn.BeginTransaction();
        foreach (var pkm in pokemonList)
        {
            if (pkm is null || pkm.Species == 0)
            {
                failed++;
                continue;
            }

            var blob = SerializeStored(pkm);
            var hash = ComputeSha256Hex(blob);
            if (existingHashes is not null && !existingHashes.Add(hash))
            {
                skipped++;
                continue;
            }

            InsertRow(conn, tx, pkm, blob, hash, tag, sourceSave, now);
            added++;
        }

        tx.Commit();
        return new BankImportResult(added, skipped, failed);
    }

    public int GetTotalCount()
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM bank_entries;";
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<BankTagCount> GetTagCounts()
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT box_tag, COUNT(*) FROM bank_entries GROUP BY box_tag ORDER BY box_tag COLLATE NOCASE ASC;";

        var list = new List<BankTagCount>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new BankTagCount(reader.GetString(0), reader.GetInt32(1)));
        }

        return list;
    }

    public IReadOnlyList<BankEntrySummary> QuerySummaries(BankQuery? query = null)
    {
        EnsureInitialized();
        query ??= new BankQuery();

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var sb = new StringBuilder("""
            SELECT id, species, form, gender, level, is_shiny, is_egg, generation,
                   pkm_ext, nickname, ot_name, source_save, box_tag, added_utc
            FROM bank_entries
            WHERE 1=1
            """);

        if (!string.IsNullOrWhiteSpace(query.BoxTag))
        {
            sb.Append(" AND box_tag = $tag");
            cmd.Parameters.AddWithValue("$tag", query.BoxTag.Trim());
        }

        if (query.Generation is { } gen and >= 1 and <= 5)
        {
            sb.Append(" AND generation = $gen");
            cmd.Parameters.AddWithValue("$gen", gen);
        }

        if (query.ShinyOnly)
        {
            sb.Append(" AND is_shiny = 1");
        }

        sb.Append(query.SortBy switch
        {
            BankSortMode.SpeciesAsc => " ORDER BY species ASC, id DESC;",
            BankSortMode.LevelDesc => " ORDER BY level DESC, id DESC;",
            BankSortMode.NameAsc => " ORDER BY nickname COLLATE NOCASE ASC, id DESC;",
            _ => " ORDER BY id DESC;",
        });

        cmd.CommandText = sb.ToString();

        var speciesNames = GameInfo.Strings.specieslist;
        var search = query.SearchText?.Trim();
        var hasSearch = !string.IsNullOrEmpty(search);
        var results = new List<BankEntrySummary>();

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var species = (ushort)reader.GetInt32(1);
            var form = (byte)reader.GetInt32(2);
            var gender = (byte)reader.GetInt32(3);
            var level = (byte)reader.GetInt32(4);
            var isShiny = reader.GetInt32(5) != 0;
            var isEgg = reader.GetInt32(6) != 0;
            var generation = reader.GetInt32(7);
            var ext = reader.GetString(8);
            var nickname = reader.GetString(9);
            var otName = reader.GetString(10);
            var sourceSave = reader.IsDBNull(11) ? null : reader.GetString(11);
            var boxTag = reader.GetString(12);
            var addedStr = reader.GetString(13);

            var speciesName = species < speciesNames.Length ? speciesNames[species] : $"#{species}";
            if (hasSearch &&
                !speciesName.Contains(search!, StringComparison.OrdinalIgnoreCase) &&
                !nickname.Contains(search!, StringComparison.OrdinalIgnoreCase) &&
                !otName.Contains(search!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!DateTimeOffset.TryParse(addedStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var addedUtc))
            {
                addedUtc = DateTimeOffset.UtcNow;
            }

            var ctx = GenerationToContext(generation);
            var spritePath = SpritePaths.GetPokemonSprite(species, ctx, isEgg, form, gender);

            results.Add(new BankEntrySummary(
                Id: reader.GetInt64(0),
                Species: species,
                SpeciesName: speciesName,
                Form: form,
                Gender: gender,
                Level: level,
                IsShiny: isShiny,
                IsEgg: isEgg,
                Generation: generation,
                PkmExtension: ext,
                Nickname: nickname,
                OtName: otName,
                SourceSave: sourceSave,
                BoxTag: boxTag,
                SpritePath: spritePath,
                AddedUtc: addedUtc));
        }

        return results;
    }

    public BankEntryDetail? GetEntry(long id)
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, species, form, gender, level, is_shiny, is_egg, generation,
                   pkm_ext, nickname, ot_name, source_save, box_tag, added_utc, pkm_blob, data_sha256
            FROM bank_entries
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var ext = reader.GetString(8);
        var blob = (byte[])reader.GetValue(14);
        if (!FileUtil.TryGetPKM(blob, out var pkm, ext) || pkm is null)
        {
            return null;
        }

        var species = (ushort)reader.GetInt32(1);
        var form = (byte)reader.GetInt32(2);
        var gender = (byte)reader.GetInt32(3);
        var level = (byte)reader.GetInt32(4);
        var isShiny = reader.GetInt32(5) != 0;
        var isEgg = reader.GetInt32(6) != 0;
        var generation = reader.GetInt32(7);
        var nickname = reader.GetString(9);
        var otName = reader.GetString(10);
        var sourceSave = reader.IsDBNull(11) ? null : reader.GetString(11);
        var boxTag = reader.GetString(12);
        var addedStr = reader.GetString(13);
        var speciesNames = GameInfo.Strings.specieslist;
        var speciesName = species < speciesNames.Length ? speciesNames[species] : $"#{species}";

        if (!DateTimeOffset.TryParse(addedStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var addedUtc))
        {
            addedUtc = DateTimeOffset.UtcNow;
        }

        var summary = new BankEntrySummary(
            Id: reader.GetInt64(0),
            Species: species,
            SpeciesName: speciesName,
            Form: form,
            Gender: gender,
            Level: level,
            IsShiny: isShiny,
            IsEgg: isEgg,
            Generation: generation,
            PkmExtension: ext,
            Nickname: nickname,
            OtName: otName,
            SourceSave: sourceSave,
            BoxTag: boxTag,
            SpritePath: SpritePaths.GetPokemonSprite(pkm),
            AddedUtc: addedUtc);

        return new BankEntryDetail(summary, pkm) { DataHash = reader.GetString(15) };
    }

    public IReadOnlyList<BankEntryDetail> QueryDetails(
        ushort? species = null,
        int? generation = null,
        bool? isShiny = null,
        bool? isEgg = null)
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var sb = new StringBuilder("""
            SELECT id, species, form, gender, level, is_shiny, is_egg, generation,
                   pkm_ext, nickname, ot_name, source_save, box_tag, added_utc, pkm_blob
            FROM bank_entries
            WHERE 1=1
            """);

        if (species is { } sp and > 0)
        {
            sb.Append(" AND species = $species");
            cmd.Parameters.AddWithValue("$species", (int)sp);
        }

        if (generation is { } gen and >= 1 and <= 5)
        {
            sb.Append(" AND generation = $gen");
            cmd.Parameters.AddWithValue("$gen", gen);
        }

        if (isShiny is { } shiny)
        {
            sb.Append(" AND is_shiny = $shiny");
            cmd.Parameters.AddWithValue("$shiny", shiny ? 1 : 0);
        }

        if (isEgg is { } egg)
        {
            sb.Append(" AND is_egg = $egg");
            cmd.Parameters.AddWithValue("$egg", egg ? 1 : 0);
        }

        sb.Append(" ORDER BY id DESC;");
        cmd.CommandText = sb.ToString();

        var speciesNames = GameInfo.Strings.specieslist;
        var results = new List<BankEntryDetail>();

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var ext = reader.GetString(8);
            var blob = (byte[])reader.GetValue(14);
            if (!FileUtil.TryGetPKM(blob, out var pkm, ext) || pkm is null || pkm.Species == 0)
            {
                continue;
            }

            var rowSpecies = (ushort)reader.GetInt32(1);
            var form = (byte)reader.GetInt32(2);
            var gender = (byte)reader.GetInt32(3);
            var level = (byte)reader.GetInt32(4);
            var rowShiny = reader.GetInt32(5) != 0;
            var rowEgg = reader.GetInt32(6) != 0;
            var rowGen = reader.GetInt32(7);
            var nickname = reader.GetString(9);
            var otName = reader.GetString(10);
            var sourceSave = reader.IsDBNull(11) ? null : reader.GetString(11);
            var boxTag = reader.GetString(12);
            var addedStr = reader.GetString(13);
            var speciesName = rowSpecies < speciesNames.Length ? speciesNames[rowSpecies] : $"#{rowSpecies}";

            if (!DateTimeOffset.TryParse(addedStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var addedUtc))
            {
                addedUtc = DateTimeOffset.UtcNow;
            }

            var summary = new BankEntrySummary(
                Id: reader.GetInt64(0),
                Species: rowSpecies,
                SpeciesName: speciesName,
                Form: form,
                Gender: gender,
                Level: level,
                IsShiny: rowShiny,
                IsEgg: rowEgg,
                Generation: rowGen,
                PkmExtension: ext,
                Nickname: nickname,
                OtName: otName,
                SourceSave: sourceSave,
                BoxTag: boxTag,
                SpritePath: SpritePaths.GetPokemonSprite(pkm),
                AddedUtc: addedUtc);

            results.Add(new BankEntryDetail(summary, pkm));
        }

        return results;
    }

    public void UpdateTag(long id, string newTag)
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE bank_entries SET box_tag = $tag WHERE id = $id;";
        cmd.Parameters.AddWithValue("$tag", NormalizeTag(newTag));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        EnsureInitialized();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM bank_entries WHERE id = $id
                AND NOT EXISTS (SELECT 1 FROM pending_withdrawals WHERE entry_id = $id);
            """;
        cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0 && ReadEntryHash(conn, id) is not null)
            throw new InvalidOperationException("This Bank entry has a pending withdrawal.");
    }

    public BankWithdrawPreview PreviewWithdraw(long id, SaveSession targetSession)
    {
        ArgumentNullException.ThrowIfNull(targetSession);
        var detail = GetEntry(id);
        if (detail is null)
        {
            return new BankWithdrawPreview(id, null, false, null, LegalityStatus.Illegal, [], false, "Bank entry not found.");
        }

        var destSave = targetSession.SaveFile;
        var clone = detail.Pokemon.Clone();
        var wasConverted = false;
        string? strippedItem = null;

        if (clone.GetType() != destSave.PKMType)
        {
            if (!EntityConverter.IsConvertibleToFormat(clone, destSave.Generation))
            {
                return new BankWithdrawPreview(
                    id,
                    null,
                    false,
                    null,
                    LegalityStatus.Illegal,
                    [],
                    false,
                    $"Cannot convert Gen {clone.Format} Pokémon to Gen {destSave.Generation}.");
            }

            if (clone.HeldItem > 0)
            {
                var srcItems = GameInfo.Strings.GetItemStrings(clone.Context, clone.Version);
                strippedItem = (uint)clone.HeldItem < (uint)srcItems.Length
                    ? srcItems[clone.HeldItem]
                    : $"Item #{clone.HeldItem}";
                clone.HeldItem = 0;
            }

            var converted = EntityConverter.ConvertToType(clone, destSave.PKMType, out var convResult);
            if (converted is null || !convResult.IsSuccess)
            {
                return new BankWithdrawPreview(
                    id,
                    null,
                    false,
                    strippedItem,
                    LegalityStatus.Illegal,
                    [],
                    false,
                    convResult.GetDisplayString(clone, destSave.PKMType));
            }

            clone = converted;
            wasConverted = true;
        }

        if (!destSave.Personal.IsPresentInGame(clone.Species, clone.Form))
        {
            return new BankWithdrawPreview(
                id,
                null,
                wasConverted,
                strippedItem,
                LegalityStatus.Illegal,
                [],
                false,
                $"{detail.Summary.SpeciesName} is not present in {destSave.Version}.");
        }

        destSave.AdaptToSaveFile(clone, isParty: false);
        clone.RefreshChecksum();

        ParseSettings.InitFromSaveFileData(destSave);
        var la = new LegalityAnalysis(clone);
        var status = LegalityUiHelper.GetStatus(la);
        var issues = ExtractIssues(la);

        return new BankWithdrawPreview(
            EntryId: id,
            ConvertedPokemon: clone,
            WasConverted: wasConverted,
            StrippedHeldItemName: strippedItem,
            LegalityStatus: status,
            LegalityIssues: issues,
            CanWithdraw: true,
            ErrorMessage: null)
        {
            Origin = new BankWithdrawOrigin(targetSession, targetSession.Revision, detail.DataHash!, SerializeStored(clone)),
        };
    }



    public int ExportBackupJson(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        EnsureInitialized();

        var records = new List<BankBackupRecord>();
        using (var conn = OpenConnection())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT pkm_ext, box_tag, source_save, added_utc, pkm_blob
                FROM bank_entries
                ORDER BY id ASC;
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                records.Add(new BankBackupRecord(
                    Ext: reader.GetString(0),
                    BoxTag: reader.GetString(1),
                    SourceSave: reader.IsDBNull(2) ? null : reader.GetString(2),
                    AddedUtc: reader.GetString(3),
                    BytesBase64: Convert.ToBase64String((byte[])reader.GetValue(4))));
            }
        }

        var parentDir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        var json = JsonSerializer.Serialize(records, BankBackupJsonContext.Default.ListBankBackupRecord);
        File.WriteAllText(filePath, json, Encoding.UTF8);
        return records.Count;
    }

    public BankImportResult ImportBackupJson(string filePath, bool skipDuplicates = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        EnsureInitialized();

        var json = File.ReadAllText(filePath, Encoding.UTF8);
        var records = JsonSerializer.Deserialize(json, BankBackupJsonContext.Default.ListBankBackupRecord) ?? [];

        var added = 0;
        var skipped = 0;
        var failed = 0;

        using var conn = OpenConnection();
        var existingHashes = skipDuplicates ? LoadAllHashes(conn) : null;
        using var tx = conn.BeginTransaction();

        foreach (var rec in records)
        {
            try
            {
                var blob = Convert.FromBase64String(rec.BytesBase64);
                if (!FileUtil.TryGetPKM(blob, out var pkm, rec.Ext) || pkm is null || pkm.Species == 0)
                {
                    failed++;
                    continue;
                }

                var hash = ComputeSha256Hex(blob);
                if (existingHashes is not null && !existingHashes.Add(hash))
                {
                    skipped++;
                    continue;
                }

                if (!DateTimeOffset.TryParse(rec.AddedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var addedUtc))
                {
                    addedUtc = DateTimeOffset.UtcNow;
                }

                InsertRow(conn, tx, pkm, blob, hash, NormalizeTag(rec.BoxTag), rec.SourceSave, addedUtc);
                added++;
            }
            catch
            {
                failed++;
            }
        }

        tx.Commit();
        return new BankImportResult(added, skipped, failed);
    }

    private SqliteConnection OpenConnection()
    {
        _ = NativeProvider.Value;
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static bool HashExists(SqliteConnection conn, string hash)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM bank_entries WHERE data_sha256 = $hash LIMIT 1;";
        cmd.Parameters.AddWithValue("$hash", hash);
        return cmd.ExecuteScalar() is not null;
    }

    private static HashSet<string> LoadAllHashes(SqliteConnection conn)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT data_sha256 FROM bank_entries;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            set.Add(reader.GetString(0));
        }

        return set;
    }

    private static long InsertRow(
        SqliteConnection conn,
        SqliteTransaction? tx,
        PKM pkm,
        byte[] blob,
        string hash,
        string boxTag,
        string? sourceSave,
        DateTimeOffset addedUtc)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO bank_entries
                (species, form, gender, level, is_shiny, is_egg, generation, pkm_ext,
                 nickname, ot_name, source_save, box_tag, notes, data_sha256, pkm_blob, added_utc)
            VALUES
                ($species, $form, $gender, $level, $shiny, $egg, $gen, $ext,
                 $nick, $ot, $src, $tag, NULL, $hash, $blob, $added);
            SELECT last_insert_rowid();
            """;

        cmd.Parameters.AddWithValue("$species", (int)pkm.Species);
        cmd.Parameters.AddWithValue("$form", (int)pkm.Form);
        cmd.Parameters.AddWithValue("$gender", (int)pkm.Gender);
        cmd.Parameters.AddWithValue("$level", (int)pkm.CurrentLevel);
        cmd.Parameters.AddWithValue("$shiny", pkm.IsShiny ? 1 : 0);
        cmd.Parameters.AddWithValue("$egg", pkm.IsEgg ? 1 : 0);
        cmd.Parameters.AddWithValue("$gen", pkm.Format);
        cmd.Parameters.AddWithValue("$ext", pkm.Extension);
        cmd.Parameters.AddWithValue("$nick", pkm.Nickname ?? string.Empty);
        cmd.Parameters.AddWithValue("$ot", pkm.OriginalTrainerName ?? string.Empty);
        cmd.Parameters.AddWithValue("$src", (object?)sourceSave ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tag", boxTag);
        cmd.Parameters.AddWithValue("$hash", hash);
        cmd.Parameters.AddWithValue("$blob", blob);
        cmd.Parameters.AddWithValue("$added", addedUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static byte[] SerializeStored(PKM pkm)
    {
        var buf = new byte[pkm.SIZE_STORED];
        pkm.WriteDecryptedDataStored(buf);
        return buf;
    }

    private static string ComputeSha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data));

    private static string NormalizeTag(string? tag)
    {
        var trimmed = tag?.Trim();
        return string.IsNullOrEmpty(trimmed) ? DefaultTag : trimmed;
    }

    private static EntityContext GenerationToContext(int generation) => generation switch
    {
        1 => EntityContext.Gen1,
        2 => EntityContext.Gen2,
        3 => EntityContext.Gen3,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        _ => EntityContext.Gen5,
    };

    private static IReadOnlyList<string> ExtractIssues(LegalityAnalysis la)
    {
        var list = new List<string>(3);
        var ctx = LegalityLocalizationContext.Create(la);
        foreach (var r in la.Results)
        {
            if (r.Judgement is Severity.Invalid or Severity.Fishy)
            {
                var msg = LegalityUiHelper.GetDisplayMessage(ctx, in r);
                if (!string.IsNullOrWhiteSpace(msg))
                {
                    list.Add(msg);
                    if (list.Count >= 3)
                    {
                        break;
                    }
                }
            }
        }

        return list;
    }
}

internal sealed record BankBackupRecord(
    string Ext,
    string BoxTag,
    string? SourceSave,
    string AddedUtc,
    string BytesBase64);

[JsonSerializable(typeof(List<BankBackupRecord>))]
internal sealed partial class BankBackupJsonContext : JsonSerializerContext;
