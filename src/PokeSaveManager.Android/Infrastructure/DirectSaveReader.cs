using System.Runtime.InteropServices;

namespace PokeSaveManager.Android.Infrastructure;

internal static class DirectSaveReader
{
    // Linux open(2) flags from the arm64 NDK headers. O_RDONLY is zero.
    private const int CloseOnExec = 0x80000;
    private const int NoFollow = 0x8000;
    private const int Direct = 0x10000;
    private const int Alignment = 16384;
    private const int Chunk = 128 * 1024;
    private const int Limit = 2 * 1024 * 1024;

    [DllImport("libc.so", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc.so", EntryPoint = "read", SetLastError = true)]
    private static extern nint Read(int fd, nint buffer, nuint size);

    [DllImport("libc.so", EntryPoint = "close")]
    private static extern int Close(int fd);

    internal static byte[] ReadAllBytes(string path)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            throw new PlatformNotSupportedException("Direct save reads require arm64.");

        var fd = Open(path, CloseOnExec | NoFollow | Direct);
        if (fd < 0) throw Failure("open", Marshal.GetLastPInvokeError());
        try
        {
            var allocation = Marshal.AllocHGlobal(Chunk + Alignment - 1);
            try
            {
                var buffer = (allocation + Alignment - 1) & ~(nint)(Alignment - 1);
                using var result = new MemoryStream(512 * 1024);
                // Read until EOF, even for short reads. FUSE can report stale file sizes.
                while (true)
                {
                    var n = Read(fd, buffer, Chunk);
                    if (n < 0)
                    {
                        var error = Marshal.GetLastPInvokeError();
                        if (error == 4) continue; // EINTR
                        throw Failure("read", error);
                    }
                    if (n == 0) return result.ToArray();
                    if (result.Length + n > Limit)
                        throw new InvalidDataException("The Nano save is too large.");
                    var offset = (int)result.Length;
                    result.SetLength(offset + (int)n);
                    Marshal.Copy(buffer, result.GetBuffer(), offset, (int)n);
                }
            }
            finally { Marshal.FreeHGlobal(allocation); }
        }
        finally { Close(fd); }
    }

    // Never fall back to cached bytes or treat a failed open as an absent destination.
    private static IOException Failure(string operation, int error) =>
        new($"Direct save {operation} failed (errno {error}). Close the emulator and refresh.");
}
