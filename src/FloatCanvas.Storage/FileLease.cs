namespace FloatCanvas.Storage;

public sealed class FileLeaseTimeoutException : IOException
{
    public static TimeSpan WaitLimit { get; } = TimeSpan.FromSeconds(5);

    internal FileLeaseTimeoutException(IOException cause)
        : base(FloatCanvas.Localization.AppText.Get("Storage.BusyFile"), cause) { }
}

internal static class FileLease
{
    internal static async Task<FileStream> AcquireAsync(string path, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var wait = System.Diagnostics.Stopwatch.StartNew();
        int delay = 25;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                    1, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            }
            catch (IOException error) when ((error.HResult & 0xFFFF) is 32 or 33)
            {
                if (wait.Elapsed >= FileLeaseTimeoutException.WaitLimit)
                    throw new FileLeaseTimeoutException(error);
                await Task.Delay(delay, ct).ConfigureAwait(false);
                delay = Math.Min(250, delay * 2);
            }
        }
    }
}
