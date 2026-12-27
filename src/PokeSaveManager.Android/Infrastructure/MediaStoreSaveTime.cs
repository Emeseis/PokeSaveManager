using Android.Content;
using Android.Media;
using Android.Provider;
using Android.Systems;
using PokeSaveManager.Core.Saves;
using Uri = Android.Net.Uri;

namespace PokeSaveManager.Android.Infrastructure;

internal static class MediaStoreSaveTime
{
    // Called on the discovery worker. DATE_MODIFIED and the FUSE path can both be stale.
    internal static SaveTimestampSample? Read(string path, int size, CancellationToken token)
    {
        var context = global::Android.App.Application.Context;
        var resolver = context.ContentResolver;
        if (resolver is null) return null;
        using var table = MediaStore.Files.GetContentUri(MediaStore.VolumeExternalPrimary);
        if (table is null) return null;

        var id = Find(resolver, table, path);
        if (id is null)
        {
            // A FUSE write can leave a regular save pending even after the emulator exits.
            // Let Android finish indexing it once, then require a unique, published row.
            token.ThrowIfCancellationRequested();
            var scan = new ScanListener();
            MediaScannerConnection.ScanFile(context, [path], null, scan);
            if (!scan.Completed.Task.Wait(TimeSpan.FromSeconds(2), token))
            {
                global::Android.Util.Log.Warn("PokeSaveManager", "Save indexing timed out.");
                return null;
            }
            id = Find(resolver, table, path);
            if (id is null)
                global::Android.Util.Log.Warn("PokeSaveManager", "Save index entry is still missing or pending.");
        }
        if (id is null || id < 0) return null;

        using var uri = ContentUris.WithAppendedId(table, id.Value);
        using var descriptor = resolver.OpenFileDescriptor(uri, "r");
        if (descriptor is null) return null;
        try
        {
            using var fd = descriptor.FileDescriptor;
            if (fd is null) return null;
            using var before = Os.Fstat(fd);
            using var visible = Os.Stat(path);
            // MediaProvider may return a FUSE descriptor. Its timestamp is not authoritative.
            if (before is null || visible is null || before.StDev == visible.StDev || before.StSize != size)
                return null;

            var bytes = new byte[size];
            var buffer = new byte[Math.Min(size, 64 * 1024)];
            for (var offset = 0; offset < size;)
            {
                token.ThrowIfCancellationRequested();
                var count = Os.Read(fd, buffer, 0, Math.Min(buffer.Length, size - offset));
                if (count <= 0) return null;
                Buffer.BlockCopy(buffer, 0, bytes, offset, count);
                offset += count;
            }
            if (Os.Read(fd, buffer, 0, 1) != 0) return null;
            using var after = Os.Fstat(fd);
            using var start = before.StMtim;
            using var end = after?.StMtim;
            if (after?.StSize != size || start is null || end is null ||
                start.TvSec != end.TvSec || start.TvNsec != end.TvNsec)
                return null;

            var time = DateTimeOffset.FromUnixTimeSeconds(start.TvSec).AddTicks(start.TvNsec / 100);
            return new SaveTimestampSample(bytes, time);
        }
        finally { descriptor.Close(); }
    }

    // null requests a single scan. Negative IDs reject ambiguous or unavailable rows.
    private static long? Find(ContentResolver resolver, Uri table, string path)
    {
        using var cursor = resolver.Query(table, ["_id", "_data", "is_pending"], "_data=?", [path], null);
        if (cursor is null) return -1;
        if (cursor.Count == 0) return null;
        if (cursor.Count != 1 || !cursor.MoveToFirst() || cursor.GetString(1) != path || cursor.IsNull(2))
            return -1;
        return cursor.GetInt(2) switch
        {
            0 => cursor.GetLong(0),
            1 => null,
            _ => -1,
        };
    }

    private sealed class ScanListener : Java.Lang.Object, MediaScannerConnection.IOnScanCompletedListener
    {
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnScanCompleted(string? path, Uri? uri) => Completed.TrySetResult();
    }
}
