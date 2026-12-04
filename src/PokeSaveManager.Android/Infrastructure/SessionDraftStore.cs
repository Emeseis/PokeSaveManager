using System.Security.Cryptography;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Android.Infrastructure;

internal static class SessionDraftStore
{
    private const int MaxSnapshotBytes = 2 * 1024 * 1024;
    private static bool _preserveFailedDraft;

    internal static void Capture(string directory)
    {
        if (_preserveFailedDraft) return;

        var primary = AppSessionHolder.CurrentSession;
        var secondary = AppSessionHolder.SecondarySession;
        var editor = AppSessionHolder.ActiveEditor;
        var slot = AppSessionHolder.ActiveEditorSlot;
        var captureEditor = primary is not null && editor?.HasUnsavedChanges == true && slot.HasValue &&
            ReferenceEquals(primary.SaveFile, editor.SaveFile);
        var destination = DraftPath(directory);
        if (primary?.IsDirty != true && secondary?.IsDirty != true && !captureEditor)
        {
            File.Delete(destination);
            return;
        }

        var stage = destination + ".tmp";
        using (var stream = new FileStream(stage, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(1);
            writer.Write(AppSessionHolder.HasPendingTrade);
            WriteSession(writer, primary, AppSessionHolder.CurrentSafUri);
            WriteSession(writer, secondary, AppSessionHolder.SecondarySafUri);
            writer.Write(captureEditor);
            if (captureEditor && primary is not null && slot is { } editorSlot && editor is not null)
            {
                writer.Write(editorSlot.IsParty);
                writer.Write(editorSlot.BoxIndex);
                writer.Write(editorSlot.SlotIndex);
                var working = SaveSession.OpenFromBytes(primary.SerializeForExport(), primary.FileName);
                working.SetSlot(editorSlot, editor.Pokemon.Clone(), PKHeX.Core.EntityImportSettings.None);
                WriteBytes(writer, working.SerializeForExport());
            }
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        File.Move(stage, destination, overwrite: true);
    }

    internal static bool Restore(string directory)
    {
        if (AppSessionHolder.CurrentSession is not null || !File.Exists(DraftPath(directory))) return false;
        using var reader = new BinaryReader(File.OpenRead(DraftPath(directory)));
        if (reader.ReadInt32() != 1) throw new InvalidDataException("Unknown draft version.");
        var pendingTrade = reader.ReadBoolean();
        var (primary, primaryUri) = ReadSession(reader);
        var (secondary, secondaryUri) = ReadSession(reader);
        PokemonSlotRef? slot = null;
        PokemonEditorModel? editor = null;
        if (reader.ReadBoolean())
        {
            if (primary is null) throw new InvalidDataException("The draft is missing its save.");
            var isParty = reader.ReadBoolean();
            var box = reader.ReadInt32();
            var index = reader.ReadInt32();
            slot = isParty ? PokemonSlotRef.Party(index) : PokemonSlotRef.Box(box, index);
            var working = SaveSession.OpenFromBytes(ReadBytes(reader), primary.FileName);
            editor = new PokemonEditorModel(primary.SaveFile, primary.GetSlot(slot.Value));
            editor.ReplacePokemon(working.GetSlot(slot.Value));
        }

        AppSessionHolder.RestoreDraft(primary, primaryUri, secondary, secondaryUri, pendingTrade, editor, slot);
        return true;
    }

    internal static void ArchiveFailedDraft(string directory)
    {
        // Protect the recovery file from subsequent checkpoints even if the move fails.
        _preserveFailedDraft = true;
        var original = DraftPath(directory);
        File.Move(original, Path.Combine(directory, $"save-draft-recovery-{Guid.NewGuid():N}.bin"));
        _preserveFailedDraft = false;
    }

    internal static void Discard(string directory)
    {
        if (!_preserveFailedDraft) File.Delete(DraftPath(directory));
    }

    private static void WriteSession(BinaryWriter writer, SaveSession? session, global::Android.Net.Uri? uri)
    {
        writer.Write(session is not null);
        if (session is null) return;
        writer.Write(session.FileName);
        writer.Write(session.FilePath ?? string.Empty);
        writer.Write(uri?.ToString() ?? string.Empty);
        writer.Write(session.IsDirty);
        writer.Write(session.FilePath is { } path ? Fingerprint(path) : string.Empty);
        WriteBytes(writer, session.SerializeForExport());
    }

    private static (SaveSession?, global::Android.Net.Uri?) ReadSession(BinaryReader reader)
    {
        if (!reader.ReadBoolean()) return (null, null);
        var name = reader.ReadString();
        var path = reader.ReadString();
        var uri = reader.ReadString();
        var dirty = reader.ReadBoolean();
        var fingerprint = reader.ReadString();
        if (path.Length != 0 && Fingerprint(path) != fingerprint)
            throw new IOException("The original save changed since the draft was captured.");

        var session = SaveSession.OpenFromBytes(ReadBytes(reader), name, path.Length == 0 ? null : path);
        if (dirty) session.MarkDirty();
        return (session, uri.Length == 0 ? null : global::Android.Net.Uri.Parse(uri));
    }

    private static string Fingerprint(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static string DraftPath(string directory) => Path.Combine(directory, "save-draft.bin");

    private static void WriteBytes(BinaryWriter writer, byte[] data)
    {
        if (data.Length == 0 || data.Length > MaxSnapshotBytes) throw new InvalidDataException("Unexpected draft size.");
        writer.Write(data.Length);
        writer.Write(data);
    }

    private static byte[] ReadBytes(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        if (length <= 0 || length > MaxSnapshotBytes) throw new InvalidDataException("Unexpected draft size.");
        var data = reader.ReadBytes(length);
        if (data.Length != length) throw new EndOfStreamException("The draft is incomplete.");
        return data;
    }
}
