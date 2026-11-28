using System.Collections.ObjectModel;
using System.Text;

namespace FloatCanvas.Core;

public sealed record PresentationKeyCap(int VirtualKey, string Label, bool IsModifier = false, int ScanCode = 0,
    bool IsExtended = false, PresentationKeyDevice DeviceType = PresentationKeyDevice.Keyboard);
[Flags]
public enum PresentationLockState { None = 0, CapsLock = 1, NumLock = 2, ScrollLock = 4 }
public enum PresentationMouseButton { Left = 0, Right = 1, Middle = 2, X1 = 3, X2 = 4 }
public readonly record struct PresentationClick(PointD ScreenPoint, PresentationMouseButton Button, TimeSpan Timestamp);
public readonly record struct PresentationTrailSample(PointD ScreenPoint, TimeSpan Timestamp, bool StartsSegment = false);

public sealed class PresentationChord
{
    public PresentationChord(IEnumerable<PresentationKeyCap> keys, TimeSpan timestamp, bool isHeld = false)
    {
        var owned = PresentationFrame.Freeze(keys, PresentationLimits.MaximumChordKeys);
        if (owned.Length == 0 || timestamp < TimeSpan.Zero || owned.Any(key => !PresentationFrame.ValidKey(key))) throw new ArgumentException("Invalid presentation chord.");
        Keys = Array.AsReadOnly(owned); Timestamp = timestamp; IsHeld = isHeld;
    }
    public IReadOnlyList<PresentationKeyCap> Keys { get; }
    public TimeSpan Timestamp { get; }
    public bool IsHeld { get; }
    public static bool IsShortcut(IReadOnlyList<PresentationKeyCap> keys) => keys.Count > 0 &&
        (keys.All(key => key.IsModifier) || keys.Any(key => key.VirtualKey is
            0x11 or 0xA2 or 0xA3 or 0x12 or 0xA4 or 0xA5 or 0x5B or 0x5C or
            >= 0x70 and <= 0x87 or 0x08 or 0x09 or 0x0D or 0x1B or >= 0x21 and <= 0x2E));
}

/// <summary>Owned immutable host input snapshot. Points are global physical screen pixels; times share one monotonic epoch.</summary>
public sealed class PresentationFrame
{
    public static PresentationFrame Empty { get; } = new(0, 0, TimeSpan.Zero);
    public PresentationFrame(long epoch, long sequence, TimeSpan time, IEnumerable<PresentationKeyCap>? pressedKeys = null,
        IEnumerable<PresentationChord>? recentChords = null, PointD? cursorScreen = null, IEnumerable<PresentationClick>? clicks = null,
        IEnumerable<PresentationTrailSample>? trail = null, bool keyboardSuppressed = false,
        PresentationLockState lockState = PresentationLockState.None, bool showPreviousChords = false,
        IEnumerable<PresentationChord>? shortcutChords = null)
    {
        if (epoch < 0 || sequence < 0 || time < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(time));
        if ((lockState & ~(PresentationLockState.CapsLock | PresentationLockState.NumLock | PresentationLockState.ScrollLock)) != 0)
            throw new ArgumentOutOfRangeException(nameof(lockState));
        var keys = Freeze(pressedKeys, PresentationLimits.MaximumHeldKeys); var chords = Freeze(recentChords, PresentationLimits.MaximumChords);
        var clickValues = Freeze(clicks, PresentationLimits.MaximumClicks); var trailValues = Freeze(trail, PresentationLimits.MaximumTrailPoints);
        var shortcuts = Freeze(shortcutChords ?? chords.Where(c => c is not null && PresentationChord.IsShortcut(c.Keys)), PresentationLimits.MaximumChords);
        if (shortcuts.Any(chord => chord is null || chord.Timestamp > time || !PresentationChord.IsShortcut(chord.Keys)))
            throw new ArgumentException("Invalid shortcut history.");
        if (keys.Any(key => !ValidKey(key)) || chords.Any(chord => chord is null || chord.Timestamp > time) || cursorScreen is { } cursor && !ValidPoint(cursor) ||
            clickValues.Any(click => !ValidPoint(click.ScreenPoint) || !Enum.IsDefined(click.Button) || click.Timestamp < TimeSpan.Zero || click.Timestamp > time) ||
            trailValues.Any(point => !ValidPoint(point.ScreenPoint) || point.Timestamp < TimeSpan.Zero || point.Timestamp > time))
            throw new ArgumentException("Invalid presentation input snapshot.");
        long payload = 132L + keys.Sum(KeyBytes) + chords.Sum(chord => 32L + chord.Keys.Sum(KeyBytes)) + clickValues.Length * 40L + trailValues.Length * 40L;
        payload += shortcuts.Except(chords).Sum(chord => 32L + chord.Keys.Sum(KeyBytes));
        if (payload > PresentationLimits.MaximumFramePayloadBytes) throw new ArgumentException("Presentation frame capacity exceeded.");
        Epoch = epoch; Sequence = sequence; Time = time; CursorScreen = cursorScreen; KeyboardSuppressed = keyboardSuppressed;
        LockState = keyboardSuppressed ? PresentationLockState.None : lockState;
        ShowPreviousChords = showPreviousChords;
        PressedKeys = Array.AsReadOnly(keys); RecentChords = Array.AsReadOnly(chords); Clicks = Array.AsReadOnly(clickValues); Trail = Array.AsReadOnly(trailValues);
        ShortcutChords = Array.AsReadOnly(shortcuts);
        PayloadBytes = payload;
    }
    public long Epoch { get; }
    public long Sequence { get; }
    public TimeSpan Time { get; }
    public IReadOnlyList<PresentationKeyCap> PressedKeys { get; }
    public IReadOnlyList<PresentationChord> RecentChords { get; }
    public IReadOnlyList<PresentationChord> ShortcutChords { get; }
    public IReadOnlyList<PresentationChord> ChordsFor(PresentationKeyDisplayMode mode) =>
        mode == PresentationKeyDisplayMode.ShortcutChords ? ShortcutChords : RecentChords;
    public PointD? CursorScreen { get; }
    public IReadOnlyList<PresentationClick> Clicks { get; }
    public IReadOnlyList<PresentationTrailSample> Trail { get; }
    public bool KeyboardSuppressed { get; }
    public bool ShowPreviousChords { get; }
    public PresentationLockState LockState { get; }
    public long PayloadBytes { get; }
    private readonly PresentationFrame? outsideFloatCanvas, floatCanvasOnly;
    private readonly PresentationFrame? outsideTextInput;

    /// <summary>Combine three independently captured keyboard histories with one shared pointer snapshot.</summary>
    public static PresentationFrame WithKeyboardScopes(PresentationFrame allApplications,
        PresentationFrame outsideFloatCanvas, PresentationFrame floatCanvasOnly, PresentationFrame? outsideTextInput = null)
    {
        ArgumentNullException.ThrowIfNull(allApplications); ArgumentNullException.ThrowIfNull(outsideFloatCanvas); ArgumentNullException.ThrowIfNull(floatCanvasOnly);
        if (new[] { allApplications, outsideFloatCanvas, floatCanvasOnly }.Any(frame => frame.outsideFloatCanvas is not null ||
            frame.Epoch != allApplications.Epoch || frame.Sequence != allApplications.Sequence || frame.Time != allApplications.Time ||
            frame.KeyboardSuppressed != allApplications.KeyboardSuppressed || frame.LockState != allApplications.LockState))
            throw new ArgumentException("Inconsistent presentation keyboard snapshots.");
        if (outsideTextInput is { } filtered && (filtered.outsideFloatCanvas is null || filtered.outsideTextInput is not null ||
            filtered.Epoch != allApplications.Epoch || filtered.Sequence != allApplications.Sequence || filtered.Time != allApplications.Time))
            throw new ArgumentException("Inconsistent filtered keyboard snapshot.", nameof(outsideTextInput));
        return new(allApplications, outsideFloatCanvas, floatCanvasOnly, outsideTextInput);
    }

    private PresentationFrame(PresentationFrame all, PresentationFrame outside, PresentationFrame inside, PresentationFrame? filtered)
    {
        Epoch = all.Epoch; Sequence = all.Sequence; Time = all.Time; CursorScreen = all.CursorScreen;
        KeyboardSuppressed = all.KeyboardSuppressed; PressedKeys = all.PressedKeys; RecentChords = all.RecentChords;
        ShowPreviousChords = all.ShowPreviousChords;
        ShortcutChords = all.ShortcutChords;
        Clicks = all.Clicks; Trail = all.Trail; LockState = all.LockState;
        outsideFloatCanvas = outside; floatCanvasOnly = inside;
        outsideTextInput = filtered;
        PayloadBytes = all.PayloadBytes + outside.PayloadBytes + inside.PayloadBytes;
        if (PayloadBytes > PresentationLimits.MaximumScopedFramePayloadBytes) throw new ArgumentException("Presentation scoped frame capacity exceeded.");
        PayloadBytes += filtered?.PayloadBytes ?? 0;
    }

    /// <summary>Restricted layers never reuse an unclassified all-application history.</summary>
    public PresentationFrame ForKeyboardScope(PresentationKeyboardScope scope, bool hideWhileTyping) =>
        (hideWhileTyping ? outsideTextInput ?? Empty : this).ForKeyboardScope(scope);

    public PresentationFrame ForKeyboardScope(PresentationKeyboardScope scope) => scope switch
    {
        PresentationKeyboardScope.AllApplications => this,
        PresentationKeyboardScope.OutsideFloatCanvas => outsideFloatCanvas ?? Empty,
        PresentationKeyboardScope.FloatCanvasOnly => floatCanvasOnly ?? Empty,
        _ => throw new ArgumentOutOfRangeException(nameof(scope))
    };
    internal static T[] Freeze<T>(IEnumerable<T>? source, int maximum)
    {
        var result = source?.Take(maximum + 1).ToArray() ?? [];
        if (result.Length > maximum) throw new ArgumentException("Presentation input capacity exceeded.");
        return result;
    }
    internal static bool ValidKey(PresentationKeyCap? key) => key is not null && PresentationKeyboardKey.IsValidInput(key.DeviceType, key.VirtualKey) &&
        (key.DeviceType == PresentationKeyDevice.Keyboard || key.ScanCode == 0 && !key.IsExtended && !key.IsModifier) &&
        key.ScanCode is >= 0 and <= ushort.MaxValue &&
        key.Label is { Length: > 0 and <= PresentationLimits.MaximumKeyLabelLength } && !key.Label.Any(char.IsControl);
    private static long KeyBytes(PresentationKeyCap key) => 32L + Encoding.UTF8.GetByteCount(key.Label);
    private static bool ValidPoint(PointD point) => double.IsFinite(point.X) && double.IsFinite(point.Y) &&
        point.X is >= int.MinValue and <= int.MaxValue && point.Y is >= int.MinValue and <= int.MaxValue;
}
