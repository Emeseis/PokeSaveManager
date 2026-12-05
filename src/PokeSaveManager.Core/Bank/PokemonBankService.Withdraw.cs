using System.Diagnostics;
using Microsoft.Data.Sqlite;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Bank;

public sealed partial class PokemonBankService
{
    private sealed record PendingWithdrawal(long Id, string EntryHash, string Target, string Before, string After);

    public PokemonSlotRef CopyToBox(BankWithdrawPreview preview, SaveSession session, int preferredBox)
    {
        using var connection = OpenConnection();
        var destination = VerifyWithdrawal(connection, preview, session, preferredBox);
        session.SetSlot(destination, preview.ConvertedPokemon!.Clone(), EntityImportSettings.None);
        return destination;
    }

    public BankMoveResult MoveAndSave(
        BankWithdrawPreview preview, SaveSession session, int preferredBox, SaveBackupService backups) =>
        MoveAndSave(preview, session, preferredBox, backups, afterSave: null);

    internal BankMoveResult MoveAndSave(
        BankWithdrawPreview preview, SaveSession session, int preferredBox, SaveBackupService backups, Action? afterSave)
    {
        var path = session.FilePath ?? throw new InvalidOperationException("Moving from Bank requires a local save.");
        var before = session.SourceHash ?? throw new InvalidOperationException("Reopen the local save before moving from Bank.");
        RecoverPendingWithdrawals();

        lock (SaveBackupService.GetDestinationLock(path))
        {
            SaveBackupService.CheckHash(SaveBackupService.GetFileHash(path), before);
            using var connection = OpenConnection();
            var destination = VerifyWithdrawal(connection, preview, session, preferredBox);
            var working = session.CreateWorkingCopy();
            working.SetSlot(destination, preview.ConvertedPokemon!.Clone(), EntityImportSettings.None);
            var after = SaveBackupService.HashBytes(working.SerializeForExport());
            var pending = new PendingWithdrawal(preview.EntryId, preview.Origin!.EntryHash, path, before, after);
            RegisterWithdrawal(connection, pending);

            working.Save(backups);
            afterSave?.Invoke();
            SaveBackupService.CheckHash(SaveBackupService.GetFileHash(path), after);

            session.PublishWorkingCopy(working);
            session.MarkPersisted(after);
            try
            {
                return new BankMoveResult(destination, FinishWithdrawal(connection, pending, wasWritten: true));
            }
            catch (Exception ex) when (ex is SqliteException or IOException)
            {
                Trace.TraceError("Could not finalize saved Bank withdrawal: {0}", ex);
                return new BankMoveResult(destination, EntryRemoved: false);
            }
        }
    }

    public int RecoverPendingWithdrawals()
    {
        if (!File.Exists(_databasePath))
            return 0;
        EnsureInitialized();
        using var connection = OpenConnection();
        var pending = new List<PendingWithdrawal>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT entry_id, entry_hash, target, before_hash, after_hash FROM pending_withdrawals;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                pending.Add(new PendingWithdrawal(reader.GetInt64(0), reader.GetString(1),
                    reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        }

        var unresolved = 0;
        foreach (var item in pending)
        {
            lock (SaveBackupService.GetDestinationLock(item.Target))
            {
                try
                {
                    var actual = SaveBackupService.GetFileHash(item.Target);
                    if (actual == item.After && FinishWithdrawal(connection, item, wasWritten: true) ||
                        actual == item.Before && FinishWithdrawal(connection, item, wasWritten: false))
                        continue;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
                {
                    Trace.TraceError("Could not recover Bank withdrawal: {0}", ex);
                }
                unresolved++;
            }
        }
        return unresolved;
    }

    private static PokemonSlotRef VerifyWithdrawal(
        SqliteConnection connection, BankWithdrawPreview preview, SaveSession session, int preferredBox)
    {
        if (!preview.CanWithdraw || preview.ConvertedPokemon is not { } pokemon)
            throw new InvalidOperationException(preview.ErrorMessage ?? "Cannot withdraw this Pokémon.");
        if (preview.Origin is not { } origin || !ReferenceEquals(origin.Session, session) ||
            origin.Revision != session.Revision ||
            origin.EntryHash != ReadEntryHash(connection, preview.EntryId) ||
            !SerializeStored(pokemon).AsSpan().SequenceEqual(origin.PreparedPokemon))
        {
            throw new InvalidOperationException("The save or Bank entry changed. Preview the withdrawal again.");
        }
        if (pokemon.GetType() != session.SaveFile.PKMType ||
            !session.SaveFile.Personal.IsPresentInGame(pokemon.Species, pokemon.Form))
            throw new InvalidOperationException("This Pokémon is not compatible with the selected save.");
        if (!session.TryFindFirstEmptyBoxSlot(preferredBox, out var destination))
            throw new InvalidOperationException("All Boxes in the open save are full.");
        return destination;
    }

    private static string? ReadEntryHash(SqliteConnection connection, long id, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT data_sha256 FROM bank_entries WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() as string;
    }

    private static void RegisterWithdrawal(SqliteConnection connection, PendingWithdrawal item)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO pending_withdrawals (entry_id, entry_hash, target, before_hash, after_hash)
            SELECT $id, $hash, $target, $before, $after FROM bank_entries
                WHERE id = $id AND data_sha256 = $hash
            ON CONFLICT(entry_id) DO NOTHING;
            """;
        AddWithdrawalParameters(command, item);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("This Bank entry changed or already has a pending withdrawal.");
    }

    private static bool FinishWithdrawal(SqliteConnection connection, PendingWithdrawal item, bool wasWritten)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        AddWithdrawalParameters(command, item);
        command.CommandText = """
            DELETE FROM pending_withdrawals
            WHERE entry_id = $id AND entry_hash = $hash AND target = $target
                AND before_hash = $before AND after_hash = $after;
            """;
        if (command.ExecuteNonQuery() != 1)
            return false;

        if (wasWritten)
        {
            var current = ReadEntryHash(connection, item.Id, transaction);
            if (current is not null && current != item.EntryHash)
                return false;
            command.CommandText = "DELETE FROM bank_entries WHERE id = $id AND data_sha256 = $hash;";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
        return true;
    }

    private static void AddWithdrawalParameters(SqliteCommand command, PendingWithdrawal item)
    {
        command.Parameters.AddWithValue("$id", item.Id);
        command.Parameters.AddWithValue("$hash", item.EntryHash);
        command.Parameters.AddWithValue("$target", item.Target);
        command.Parameters.AddWithValue("$before", item.Before);
        command.Parameters.AddWithValue("$after", item.After);
    }
}
