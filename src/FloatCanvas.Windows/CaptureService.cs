using L = FloatCanvas.Localization.AppText;
using System.Diagnostics;
using SkiaSharp;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using ResultCode = Vortice.DXGI.ResultCode;
using MapFlags = Vortice.Direct3D11.MapFlags;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace FloatCanvas.Windows;

public sealed record CapturedOutputInfo(string DeviceName, PixelBounds Bounds, long LastPresentTimestamp, int RotationDegrees,
    bool ProtectedContentMaskedOut = false)
{
    public CaptureFrameRequirement FrameRequirement { get; init; }
    public long FrameBoundaryTimestamp { get; init; }
    public long DuplicationStartedTimestamp { get; init; }
    public long AcquiredTimestamp { get; init; }
    public bool AcceptedUnchangedDesktop => FrameRequirement == CaptureFrameRequirement.CurrentDesktopFromNewDuplication &&
        LastPresentTimestamp > 0 && LastPresentTimestamp < FrameBoundaryTimestamp;
}

public sealed class CapturedDesktop : IDisposable
{
    private readonly byte[]? _encoded;
    public sealed record Tile(PixelBounds Bounds, SKImage Image);
    public CapturedDesktop(PixelBounds bounds, byte[] pngBytes) { Bounds = bounds; _encoded = pngBytes; }
    public CapturedDesktop(PixelBounds bounds, IReadOnlyList<Tile> tiles) { Bounds = bounds; Tiles = tiles; }
    public PixelBounds Bounds { get; }
    public IReadOnlyList<Tile> Tiles { get; } = [];
    public bool HasEncodedPixels => _encoded is not null;
    public IReadOnlyList<CapturedOutputInfo> Outputs { get; init; } = [];
    public DateTimeOffset CapturedAtUtc { get; init; }

    public byte[] PngBytes
    {
        get
        {
            if (_encoded is not null) return _encoded;
            using var surface = SKSurface.Create(new SKImageInfo(Bounds.Width, Bounds.Height, SKColorType.Bgra8888, SKAlphaType.Opaque))
                ?? throw new InvalidOperationException(L.Get("Capture.BufferCreationFailed"));
            surface.Canvas.Clear(SKColors.Black);
            foreach (var tile in Tiles)
                surface.Canvas.DrawImage(tile.Image, tile.Bounds.Left - Bounds.Left, tile.Bounds.Top - Bounds.Top,
                    new SKSamplingOptions(SKFilterMode.Nearest));
            using var image = surface.Snapshot();
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException(L.Get("Capture.EncodingFailed"));
            return encoded.ToArray();
        }
    }

    public void Dispose() { foreach (var tile in Tiles) tile.Image.Dispose(); }
}

/// <summary>
/// Captures SDR desktop pixels using a new DXGI duplication session for each request. The caller
/// establishes its capture window policy on the UI thread; GPU acquisition and pixel readback run off-thread.
/// No old screenshot cache is used. Output timestamps are retained because monitors are not synchronized.
/// </summary>
public sealed class CaptureService : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private Task<CapturedDesktop>? _active;

    public Task<CapturedDesktop> CaptureAsync(IReadOnlyList<MonitorInfo> monitors, CancellationToken cancellationToken = default) =>
        CaptureAsync(monitors, 0, cancellationToken);

    /// <param name="notBeforeTimestamp">QPC/Stopwatch timestamp after all application windows have been hidden. Older desktop presents are rejected.</param>
    public Task<CapturedDesktop> CaptureAsync(IReadOnlyList<MonitorInfo> monitors, long notBeforeTimestamp, CancellationToken cancellationToken = default)
    {
        if (notBeforeTimestamp < 0 || notBeforeTimestamp > Stopwatch.GetTimestamp())
            throw new ArgumentOutOfRangeException(nameof(notBeforeTimestamp));
        return CaptureAsync(monitors, new CaptureFrameBoundary(notBeforeTimestamp,
            CaptureFrameRequirement.RequirePresentAfterBoundary), cancellationToken);
    }

    /// <summary>
    /// Acquires from a newly created per-output duplication after the caller's window policy boundary.
    /// CurrentDesktopFromNewDuplication permits an unchanged desktop, not frames from a previous request.
    /// A boundary does not itself prove exclusion pixels: the caller must establish the window policy.
    /// </summary>
    public Task<CapturedDesktop> CaptureAsync(IReadOnlyList<MonitorInfo> monitors, CaptureFrameBoundary boundary,
        CancellationToken cancellationToken = default, PixelBounds? region = null)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        var snapshot = monitors.ToArray();
        if (snapshot.Length == 0) throw new ArgumentException(L.Get("Capture.AtLeastOneMonitorRequired"), nameof(monitors));
        if (snapshot.Any(m => m.Bounds.Width <= 0 || m.Bounds.Height <= 0) ||
            snapshot.Select(m => m.DeviceName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != snapshot.Length)
            throw new ArgumentException(L.Get("Capture.InvalidDisplayLayout"), nameof(monitors));
        boundary.Validate(Stopwatch.GetTimestamp());
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_active is { IsCompleted: false }) throw new InvalidOperationException(L.Get("Capture.DesktopCaptureAlreadyActive"));
            var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
            _active = Task.Run(() =>
            {
                using (linked) return Capture(snapshot, boundary, linked.Token, region);
            });
            return _active;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _lifetime.Cancel();
            // Per-request COM objects are disposed by the worker's finally blocks before its task ends.
            if (_active is { IsCompleted: false } active)
                _ = active.ContinueWith(_ => _lifetime.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            else _lifetime.Dispose();
        }
    }

    private static CapturedDesktop Capture(MonitorInfo[] monitors, CaptureFrameBoundary boundary, CancellationToken cancellationToken, PixelBounds? region)
    {
        using var dpi = new ThreadDpiAwarenessScope(WindowsCapabilities.Current);
        cancellationToken.ThrowIfCancellationRequested();
        var crops = monitors.Select(monitor => (Monitor: monitor, Crop: region is { } area ? Intersect(monitor.Bounds, area) : monitor.Bounds))
            .Where(item => item.Crop.Width > 0 && item.Crop.Height > 0).ToArray();
        if (crops.Length == 0) return new CapturedDesktop(region.GetValueOrDefault(), Array.Empty<CapturedDesktop.Tile>());
        long bytes = crops.Sum(item => (long)item.Crop.Width * item.Crop.Height * 4);
        long budget = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
        if (budget > 0 && bytes > budget) throw new NotSupportedException(L.Get("Capture.DesktopTooLarge"));
        int left = crops.Min(item => item.Crop.Left), top = crops.Min(item => item.Crop.Top);
        var bounds = new PixelBounds(left, top, checked(crops.Max(item => item.Crop.Right) - left), checked(crops.Max(item => item.Crop.Bottom) - top));
        var pending = crops.ToDictionary(item => item.Monitor.DeviceName, StringComparer.OrdinalIgnoreCase);
        var tiles = new List<CapturedDesktop.Tile>();
        try { return CaptureTiles(bounds, pending, tiles, boundary, cancellationToken); }
        catch { foreach (var tile in tiles) tile.Image.Dispose(); throw; }
    }

    private static CapturedDesktop CaptureTiles(PixelBounds bounds, Dictionary<string, (MonitorInfo Monitor, PixelBounds Crop)> pending,
        List<CapturedDesktop.Tile> tiles, CaptureFrameBoundary boundary, CancellationToken cancellationToken)
    {
        var captured = new List<CapturedOutputInfo>();
        using var factory = CreateDXGIFactory1<IDXGIFactory1>();
        for (uint adapterIndex = 0; ; adapterIndex++)
        {
            var adapterResult = factory.EnumAdapters1(adapterIndex, out var adapter);
            if (adapterResult == ResultCode.NotFound) break;
            adapterResult.CheckError();
            using (adapter)
            {
                ID3D11Device? device = null;
                ID3D11DeviceContext? context = null;
                try
                {
                    for (uint outputIndex = 0; ; outputIndex++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var outputResult = adapter.EnumOutputs(outputIndex, out var output);
                        if (outputResult == ResultCode.NotFound) break;
                        outputResult.CheckError();
                        using (output)
                        {
                            var description = output.Description;
                            if (!description.AttachedToDesktop || !pending.TryGetValue(description.DeviceName, out var target)) continue;
                            var (monitor, crop) = target;
                            var rect = description.DesktopCoordinates;
                            var actualBounds = new PixelBounds(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                            if (actualBounds != monitor.Bounds)
                                throw new InvalidOperationException($"{L.Get("Capture.DisplayLayoutChanged")} ({monitor.DeviceName}, " +
                                    $"{monitor.Bounds} / {actualBounds})");
                            if (device is null)
                            {
                                var created = D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                                    [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0], out var createdDevice, out ID3D11DeviceContext createdContext);
                                created.CheckError();
                                device = createdDevice;
                                context = createdContext;
                            }
                            using var output1 = output.QueryInterface<IDXGIOutput1>();
                            // DuplicateOutput/AcquireNextFrame provide the current desktop image.
                            // LastPresentTime describes its last content update, not session creation:
                            // https://learn.microsoft.com/windows/win32/api/dxgi1_2/ns-dxgi1_2-dxgi_outdupl_frame_info
                            long duplicationStarted = Stopwatch.GetTimestamp();
                            using var duplication = output1.DuplicateOutput(device);
                            var frame = CaptureOutput(duplication, device, context!, monitor, crop, description.Rotation, boundary,
                                duplicationStarted, cancellationToken);
                            using (frame.Bitmap)
                            {
                                frame.Bitmap.SetImmutable();
                                tiles.Add(new(crop, SKImage.FromBitmap(frame.Bitmap)));
                            }
                            captured.Add(new(monitor.DeviceName, monitor.Bounds, frame.Timestamp, RotationDegrees(description.Rotation), frame.ProtectedContentMaskedOut)
                            {
                                FrameRequirement = boundary.Requirement, FrameBoundaryTimestamp = boundary.Timestamp,
                                DuplicationStartedTimestamp = duplicationStarted, AcquiredTimestamp = frame.AcquiredTimestamp
                            });
                            pending.Remove(monitor.DeviceName);
                        }
                    }
                }
                finally { context?.Dispose(); device?.Dispose(); }
            }
        }
        if (pending.Count != 0) throw new InvalidOperationException(L.Format("Capture.UnmatchedDxgiOutputs", string.Join(", ", pending.Keys)));
        cancellationToken.ThrowIfCancellationRequested();
        return new(bounds, tiles.AsReadOnly()) { Outputs = captured.AsReadOnly(), CapturedAtUtc = DateTimeOffset.UtcNow };
    }

    internal static PixelBounds Intersect(PixelBounds first, PixelBounds second)
    {
        int left = Math.Max(first.Left, second.Left), top = Math.Max(first.Top, second.Top);
        int right = Math.Min(first.Right, second.Right), bottom = Math.Min(first.Bottom, second.Bottom);
        return right <= left || bottom <= top ? default : new(left, top, right - left, bottom - top);
    }

    internal static PixelBounds SourceCrop(PixelBounds display, PixelBounds crop, ModeRotation rotation)
    {
        int x = crop.Left - display.Left, y = crop.Top - display.Top;
        return RotationDegrees(rotation) switch
        {
            90 => new(y, display.Width - x - crop.Width, crop.Height, crop.Width),
            180 => new(display.Width - x - crop.Width, display.Height - y - crop.Height, crop.Width, crop.Height),
            270 => new(display.Height - y - crop.Height, x, crop.Height, crop.Width),
            _ => new(x, y, crop.Width, crop.Height)
        };
    }

    private static (SKBitmap Bitmap, long Timestamp, bool ProtectedContentMaskedOut, long AcquiredTimestamp) CaptureOutput(
        IDXGIOutputDuplication duplication, ID3D11Device device, ID3D11DeviceContext context, MonitorInfo monitor, PixelBounds crop,
        ModeRotation rotation, CaptureFrameBoundary boundary, long duplicationStarted, CancellationToken cancellationToken)
    {
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(3))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var acquired = duplication.AcquireNextFrame(100, out var info, out var resource);
            long acquiredTimestamp = Stopwatch.GetTimestamp();
            if (acquired == ResultCode.WaitTimeout) continue;
            if (acquired == ResultCode.AccessLost)
                throw new InvalidOperationException(L.Get("Capture.ConnectionReset"));
            acquired.CheckError();
            try
            {
                using (resource)
                {
                    // Visual changes retain the old strict present gate. An unchanged, already-excluded
                    // desktop is eligible only through the explicit fresh-session policy.
                    if (!boundary.Accepts(info.LastPresentTime, duplicationStarted, acquiredTimestamp)) continue;
                    // This flag describes already-masked regions, not capture failure. Preserve the
                    // actual pixels and report metadata so callers can explain partial masking.
                    using var texture = resource.QueryInterface<ID3D11Texture2D>();
                    var description = texture.Description;
                    if (description.Format != Format.B8G8R8A8_UNorm)
                        throw new NotSupportedException(L.Format("Capture.UnsupportedPixelFormat", description.Format));
                    var source = SourceCrop(monitor.Bounds, crop, rotation);
                    var full = SourceCrop(monitor.Bounds, monitor.Bounds, rotation);
                    if (full.Width != description.Width || full.Height != description.Height)
                        throw new InvalidOperationException($"{L.Get("Capture.RotationOrResolutionChanged")} ({monitor.DeviceName}, " +
                            $"{full.Width}×{full.Height} / {description.Width}×{description.Height}, {rotation})");
                    var stagingDescription = description;
                    stagingDescription.Width = checked((uint)source.Width);
                    stagingDescription.Height = checked((uint)source.Height);
                    stagingDescription.Usage = ResourceUsage.Staging;
                    stagingDescription.BindFlags = BindFlags.None;
                    stagingDescription.CPUAccessFlags = CpuAccessFlags.Read;
                    stagingDescription.MiscFlags = ResourceOptionFlags.None;
                    using var staging = device.CreateTexture2D(stagingDescription);
                    context.CopySubresourceRegion(staging, 0, 0, 0, 0, texture, 0,
                        new Vortice.Mathematics.Box(source.Left, source.Top, 0, source.Right, source.Bottom, 1));
                    var mapped = context.Map(staging, 0, MapMode.Read, MapFlags.None);
                    try
                    {
                        return (CopyRotated(mapped.DataPointer, checked((int)mapped.RowPitch), source.Width,
                            source.Height, crop, rotation, cancellationToken), info.LastPresentTime,
                            info.ProtectedContentMaskedOut, acquiredTimestamp);
                    }
                    finally { context.Unmap(staging, 0); }
                }
            }
            finally { duplication.ReleaseFrame().CheckError(); }
        }
        throw new TimeoutException(L.Format("Capture.FreshFrameTimedOut", monitor.DeviceName));
    }

    internal static unsafe SKBitmap CopyRotated(nint source, int rowPitch, int sourceWidth, int sourceHeight,
        PixelBounds destination, ModeRotation rotation, CancellationToken cancellationToken)
    {
        var angle = RotationDegrees(rotation);
        var expectedWidth = angle is 90 or 270 ? sourceHeight : sourceWidth;
        var expectedHeight = angle is 90 or 270 ? sourceWidth : sourceHeight;
        if (destination.Width != expectedWidth || destination.Height != expectedHeight)
            throw new InvalidOperationException(L.Get("Capture.RotationOrResolutionChanged"));
        var bitmap = new SKBitmap(new SKImageInfo(destination.Width, destination.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        try
        {
            var pixels = (byte*)bitmap.GetPixels();
            for (var y = 0; y < destination.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var targetRow = (uint*)(pixels + y * bitmap.RowBytes);
                for (var x = 0; x < destination.Width; x++)
                {
                    var (sx, sy) = angle switch
                    {
                        90 => (y, sourceHeight - 1 - x),
                        180 => (sourceWidth - 1 - x, sourceHeight - 1 - y),
                        270 => (sourceWidth - 1 - y, x),
                        _ => (x, y)
                    };
                    targetRow[x] = *(uint*)((byte*)source + sy * rowPitch + sx * 4) | 0xFF000000;
                }
            }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    private static int RotationDegrees(ModeRotation rotation) => rotation switch
    {
        ModeRotation.Rotate90 => 90,
        ModeRotation.Rotate180 => 180,
        ModeRotation.Rotate270 => 270,
        _ => 0
    };
}
