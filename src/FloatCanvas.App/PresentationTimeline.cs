using FloatCanvas.Core;
using FloatCanvas.Windows;
using PhysicalKey = FloatCanvas.App.PresentationKeyboardState.Identity;

namespace FloatCanvas.App;

internal sealed record PresentationRuntimeDemand(bool Keyboard, bool Pointer, bool Clicks, bool Trail,
    bool AllPhysicalKeys, double KeyHoldMilliseconds, double ClickMilliseconds, double TrailMilliseconds)
{
    internal static PresentationRuntimeDemand Empty { get; } = new(false, false, false, false, false, 900, 450, 800);
    internal bool ScopedKeyboard { get; init; }
    internal bool FilterTextInput { get; init; }
    internal bool MouseButtons { get; init; }
    internal bool GamepadButtons { get; init; }
    internal bool Any => Keyboard || Pointer;
}

/// <summary>Bounded, transient input state. It has no document, asset, history or file dependency.</summary>
internal sealed class PresentationTimeline
{
    private sealed record ChordState(PhysicalKey Main, PresentationKeyCap[] Keys, TimeSpan Time, bool Held)
    {
        public bool InPhysicalHistory { get; set; } = true;
        public bool InShortcutHistory { get; set; } = PresentationChord.IsShortcut(Keys);
    }
    private readonly PresentationKeyboardState keyboard = new();
    private readonly HashSet<(PresentationDeviceKind Kind, long Device, int Code)> heldButtons = [];
    private readonly Dictionary<(long Device, int Code), TimeSpan> wheelPulses = [];
    private static readonly TimeSpan WheelHighlight = TimeSpan.FromMilliseconds(150);
    private IReadOnlyDictionary<PhysicalKey, PresentationKeyCap> held => keyboard.Held;
    private readonly Dictionary<PhysicalKey, PresentationKeyCap> pendingModifiers = [];
    private TimeSpan pendingModifierTime;
    private readonly List<ChordState> chords = [];
    private readonly List<PresentationClick> clicks = [];
    private readonly List<PresentationTrailSample> trail = [];
    private PointD? cursor;
    private PresentationLockState lockState;
    private TimeSpan lastTime;
    internal long Revision { get; private set; }
    internal bool KeyboardSuppressed { get; private set; }
    internal bool HasTransients => wheelPulses.Count > 0 || clicks.Count > 0 || trail.Count > 0 || chords.Any(chord => !chord.Held);
    internal bool HasHeldKeys => keyboard.HasHeldKeys;
    internal void ReleaseEditingMouse()
    {
        if (heldButtons.RemoveWhere(button => button.Kind == PresentationDeviceKind.Mouse &&
            button.Device == PresentationMouseSource.EditingHook) > 0) Revision++;
    }

    internal void Clear()
    {
        keyboard.Clear(); heldButtons.Clear(); wheelPulses.Clear(); pendingModifiers.Clear(); chords.Clear(); clicks.Clear(); trail.Clear(); cursor = null;
        lockState = PresentationLockState.None; lastTime = TimeSpan.Zero;
        KeyboardSuppressed = false; Revision++;
    }
    internal void SetKeyboardSuppressed(bool value)
    {
        if (KeyboardSuppressed == value) return;
        KeyboardSuppressed = value; keyboard.Clear(); heldButtons.RemoveWhere(button => button.Kind != PresentationDeviceKind.Mouse);
        pendingModifiers.Clear(); chords.Clear(); Revision++;
    }
    internal void ClearKeyboard()
    { keyboard.Clear(); heldButtons.Clear(); wheelPulses.Clear(); pendingModifiers.Clear(); chords.Clear(); KeyboardSuppressed = false; Revision++; }
    internal void ReleaseHeldKeys(TimeSpan timestamp, bool keepFocusNavigation = false)
    {
        if (heldButtons.RemoveWhere(button => !keepFocusNavigation || button.Kind != PresentationDeviceKind.Mouse) > 0) Revision++;
        if (!keepFocusNavigation && wheelPulses.Count > 0) { wheelPulses.Clear(); Revision++; }
        if (!keyboard.HasHeldKeys) return;
        timestamp = timestamp < lastTime ? lastTime : timestamp;
        keyboard.ReleaseAll(change => OnKeyChanged(change, timestamp), keepFocusNavigation); lastTime = timestamp;
    }
    internal void Apply(PresentationObservedBatch batch, PresentationRuntimeDemand demand, TimeSpan now)
    {
        if (batch.Overflowed)
        {
            bool suppressed = KeyboardSuppressed; var previousLockState = lockState;
            var previousTime = lastTime;
            Clear();
            KeyboardSuppressed = suppressed; lockState = previousLockState; lastTime = previousTime;
        }
        now = now < lastTime ? lastTime : now;
        Trim(now, demand);
        foreach (var input in batch.Changes)
        {
            if (input.Milliseconds < 0) continue;
            var timestamp = FromMilliseconds(input.Milliseconds); if (timestamp > now) timestamp = now;
            if (timestamp < lastTime) timestamp = lastTime; lastTime = timestamp;
            if (input.Kind == PresentationObservedKind.DeviceRemoved)
            {
                if (heldButtons.RemoveWhere(key => key.Kind == input.DeviceKind && key.Device == input.Device) > 0) Revision++;
                if (input.DeviceKind == PresentationDeviceKind.Mouse &&
                    (wheelPulses.Remove((input.Device, 6)) | wheelPulses.Remove((input.Device, 7)))) Revision++;
                keyboard.RemoveDevice(input.Device, input.DeviceKind, change => OnKeyChanged(change, timestamp)); continue;
            }
            if (input.Kind == PresentationObservedKind.LockStateChanged)
            {
                var flag = input.VirtualKey switch
                {
                    0x14 => PresentationLockState.CapsLock,
                    0x90 => PresentationLockState.NumLock,
                    0x91 => PresentationLockState.ScrollLock,
                    _ => PresentationLockState.None
                };
                if (flag == PresentationLockState.None) continue;
                var next = input.IsLocked ? lockState | flag : lockState & ~flag;
                if (next != lockState) { lockState = next; Revision++; }
                continue;
            }
            if (input.Kind is PresentationObservedKind.KeyDown or PresentationObservedKind.KeyUp or PresentationObservedKind.RawKeyDown or PresentationObservedKind.RawKeyUp)
            {
                // A release may arrive while we are declining new presses during focus classification.
                if ((!demand.Keyboard && input.Kind is not (PresentationObservedKind.KeyUp or PresentationObservedKind.RawKeyUp)) || KeyboardSuppressed || input.VirtualKey is <= 0 or > 255) continue;
                keyboard.Apply(input, demand.AllPhysicalKeys, change => OnKeyChanged(change, timestamp));
            }
            else if (input.Kind == PresentationObservedKind.Wheel && demand.MouseButtons &&
                     input.DeviceKind == PresentationDeviceKind.Mouse && input.Button is 5 or 6)
            {
                var pulse = (input.Device, input.Button + 1);
                if (wheelPulses.Count < PresentationLimits.MaximumHeldKeys || wheelPulses.ContainsKey(pulse))
                {
                    wheelPulses[pulse] = timestamp + WheelHighlight;
                    Revision++;
                }
            }
            else if (input.Kind is PresentationObservedKind.ButtonDown or PresentationObservedKind.ButtonUp)
            {
                bool down = input.Kind == PresentationObservedKind.ButtonDown;
                bool observeButton = input.DeviceKind switch
                {
                    PresentationDeviceKind.Mouse => (demand.MouseButtons || !down) && input.Button is >= 0 and < 5,
                    PresentationDeviceKind.Gamepad => demand.Keyboard && !KeyboardSuppressed && demand.GamepadButtons &&
                        input.Button is >= 0 and < (int)PresentationGamepadButton.RightTrigger,
                    _ => false
                };
                var button = (Kind: input.DeviceKind, Device: input.Device, Code: input.Button + 1);
                if (observeButton)
                {
                    bool accept = true;
                    if (input.DeviceKind == PresentationDeviceKind.Mouse)
                    {
                        // A device-backed edge takes ownership from the anonymous hook.
                        // Preserve independent holds of the same button on different mice.
                        if (input.Device != PresentationMouseSource.EditingHook)
                        {
                            if (heldButtons.Remove((input.DeviceKind, PresentationMouseSource.EditingHook, button.Code))) Revision++;
                        }
                        else if (down)
                            accept = !heldButtons.Any(held => held.Kind == input.DeviceKind && held.Code == button.Code);
                    }
                    if (accept && (down ? heldButtons.Count < PresentationLimits.MaximumHeldKeys && heldButtons.Add(button) : heldButtons.Remove(button))) Revision++;
                }
                if (down && input.DeviceKind != PresentationDeviceKind.Gamepad && demand.Clicks && input.HasPosition && input.Button is >= 0 and < 5)
                {
                    if (clicks.Count == PresentationLimits.MaximumClicks) clicks.RemoveAt(0);
                    clicks.Add(new(new(input.X, input.Y), (PresentationMouseButton)input.Button, timestamp)); Revision++;
                }
            }
        }
        if (demand.Pointer && batch.Cursor is { } movement)
        {
            var point = new PointD(movement.X, movement.Y); var timestamp = FromMilliseconds(Math.Max(0, movement.Milliseconds));
            if (timestamp > now) timestamp = now; if (timestamp < lastTime) timestamp = lastTime; lastTime = timestamp;
            if (cursor != point)
            {
                cursor = point; Revision++;
                if (demand.Trail && (trail.Count == 0 || trail[^1].ScreenPoint.DistanceTo(point) >= .75))
                {
                    bool start = trail.Count == 0 || timestamp - trail[^1].Timestamp > TimeSpan.FromMilliseconds(200);
                    if (trail.Count == PresentationLimits.MaximumTrailPoints) { trail.RemoveAt(0); if (trail.Count > 0) trail[0] = trail[0] with { StartsSegment = true }; }
                    trail.Add(new(point, timestamp, start));
                }
            }
        }
    }
    internal void Trim(TimeSpan time, PresentationRuntimeDemand demand)
    {
        int removed = clicks.RemoveAll(click => time - click.Timestamp >= TimeSpan.FromMilliseconds(demand.ClickMilliseconds));
        removed += trail.RemoveAll(point => time - point.Timestamp >= TimeSpan.FromMilliseconds(demand.TrailMilliseconds));
        removed += chords.RemoveAll(chord => !chord.Held && time - chord.Time >= TimeSpan.FromMilliseconds(demand.KeyHoldMilliseconds));
        foreach (var pulse in wheelPulses.Where(pulse => pulse.Value <= time).Select(pulse => pulse.Key).ToArray())
            if (wheelPulses.Remove(pulse)) removed++;
        if (removed > 0) { if (trail.Count > 0) trail[0] = trail[0] with { StartsSegment = true }; Revision++; }
    }
    internal PresentationFrame Capture(long epoch, long sequence, TimeSpan now, bool awaitingFocus = false, bool hideMouse = false)
    {
        if (now < lastTime) now = lastTime;
        var recent = new List<PresentationChord>();
        var shortcuts = new List<PresentationChord>();
        foreach (var chord in chords)
        {
            var entry = new PresentationChord(chord.Keys, chord.Time, chord.Held);
            if (chord.InPhysicalHistory) recent.Add(entry);
            if (chord.InShortcutHistory) shortcuts.Add(entry);
        }
        var pending = PendingCaps();
        if (pending.Length > 0)
        {
            var entry = new PresentationChord(pending, pendingModifierTime, true);
            recent.Add(entry); shortcuts.Add(entry);
        }
        var buttons = heldButtons.Select(button => (Device: button.Kind == PresentationDeviceKind.Mouse
            ? PresentationKeyDevice.Mouse : PresentationKeyDevice.Gamepad, button.Code))
            .Concat(wheelPulses.Where(pulse => pulse.Value > now).Select(pulse => (Device: PresentationKeyDevice.Mouse, pulse.Key.Code))).Distinct()
            .OrderBy(button => button.Device).ThenBy(button => button.Code)
            .Select(button => new PresentationKeyCap(button.Code, PresentationDeviceButtons.Label(button.Device, button.Code), DeviceType: button.Device));
        bool hideHeld = KeyboardSuppressed || awaitingFocus;
        var visibleButtons = buttons.Where(cap => cap.DeviceType == PresentationKeyDevice.Mouse ? !hideMouse : !hideHeld);
        var visibleKeys = visibleButtons.Concat(KeyboardSuppressed ? [] :
            awaitingFocus ? Caps().Where(cap => cap.VirtualKey is 0x09 or 0x1B) : Caps()).Take(PresentationLimits.MaximumHeldKeys);
        return new(epoch, sequence, now, visibleKeys,
            KeyboardSuppressed ? [] : recent.TakeLast(PresentationLimits.MaximumChords), cursor, clicks, trail, hideHeld,
            hideHeld ? PresentationLockState.None : lockState, awaitingFocus && !KeyboardSuppressed,
            KeyboardSuppressed ? [] : shortcuts.TakeLast(PresentationLimits.MaximumChords));
    }
    private void OnKeyChanged(PresentationKeyboardState.Change change, TimeSpan timestamp)
    {
        Revision++;
        var key = change.Key;
        switch (change.Kind)
        {
            case PresentationKeyboardState.ChangeKind.Reset:
                pendingModifiers.Clear(); chords.Clear(); break;
            case PresentationKeyboardState.ChangeKind.Cancelled:
                pendingModifiers.Remove(key); ReleaseChords(timestamp); break;
            case PresentationKeyboardState.ChangeKind.Released:
                if (pendingModifiers.ContainsKey(key))
                {
                    bool sameFamilyRemains = pendingModifiers.Any(other => other.Key != key &&
                        held.ContainsKey(other.Key) && ModifierFamily(other.Value.VirtualKey) == ModifierFamily(change.Cap.VirtualKey));
                    if (!sameFamilyRemains) CommitPending(timestamp, key);
                    else pendingModifiers.Remove(key);
                }
                ReleaseChords(timestamp); break;
            case PresentationKeyboardState.ChangeKind.Pressed:
                if (change.Cap.IsModifier)
                {
                    if (pendingModifiers.Count == 0) pendingModifierTime = timestamp;
                    pendingModifiers[key] = change.Cap;
                }
                else
                {
                    pendingModifiers.Clear();
                    AddChord(new(key, ChordCaps(change.Cap), timestamp, true));
                }
                break;
        }
    }
    private void CommitPending(TimeSpan timestamp, PhysicalKey key)
    {
        var preview = PendingCaps();
        if (preview.Length > 0)
        {
            AddChord(new(key, preview, timestamp, false));
        }
        pendingModifiers.Clear();
    }
    private void AddChord(ChordState chord)
    {
        chords.Add(chord);
        if (chords.Count <= PresentationLimits.MaximumChords) return;
        // Retain the union of the last N physical entries and the last N shortcuts.
        int physical = 0, shortcuts = 0;
        for (int i = chords.Count - 1; i >= 0; i--)
        {
            var entry = chords[i];
            if (entry.InPhysicalHistory && ++physical > PresentationLimits.MaximumChords) entry.InPhysicalHistory = false;
            if (entry.InShortcutHistory && ++shortcuts > PresentationLimits.MaximumChords) entry.InShortcutHistory = false;
            if (!entry.InPhysicalHistory && !entry.InShortcutHistory) chords.RemoveAt(i);
        }
    }
    private void ReleaseChords(TimeSpan timestamp)
    {
        for (int index = 0; index < chords.Count; index++)
        {
            var chord = chords[index];
            if (chord.Held && (!held.ContainsKey(chord.Main) || chord.Keys.Any(key => key.IsModifier &&
                !held.Values.Any(current => current.IsModifier && ModifierFamily(current.VirtualKey) == key.VirtualKey))))
                chords[index] = chord with { Held = false, Time = timestamp };
        }
    }
    private PresentationKeyCap[] PendingCaps() => pendingModifiers.Values
        .GroupBy(cap => ModifierFamily(cap.VirtualKey))
        .Select(group => group.OrderBy(cap => cap.VirtualKey).First() with { VirtualKey = group.Key })
        .OrderBy(cap => ModifierOrder(cap.VirtualKey)).ToArray();
    private PresentationKeyCap[] ChordCaps(PresentationKeyCap main) => held.Values.Where(cap => cap.IsModifier)
        .GroupBy(cap => ModifierFamily(cap.VirtualKey))
        .Select(group => group.OrderBy(cap => cap.VirtualKey).First() with { VirtualKey = group.Key })
        .OrderBy(cap => ModifierOrder(cap.VirtualKey)).Append(main).ToArray();
    private PresentationKeyCap[] Caps() => held.Values.DistinctBy(cap => (cap.VirtualKey, cap.ScanCode, cap.IsExtended))
        .OrderBy(cap => ModifierOrder(cap.VirtualKey)).ThenBy(cap => cap.VirtualKey).ThenBy(cap => cap.ScanCode).ThenBy(cap => cap.IsExtended)
        .Take(PresentationLimits.MaximumHeldKeys).ToArray();
    private static int ModifierFamily(int vk) => vk switch
    { 0xA0 or 0xA1 => 0x10, 0xA2 or 0xA3 => 0x11, 0xA4 or 0xA5 => 0x12, 0x5C => 0x5B, _ => vk };
    internal static bool IsModifier(int vk) => PresentationKeyboardState.IsModifier(vk);
    private static int ModifierOrder(int vk) => vk is 0x11 or 0xA2 or 0xA3 ? 0 : vk is 0x12 or 0xA4 or 0xA5 ? 1 : vk is 0x10 or 0xA0 or 0xA1 ? 2 : vk is 0x5B or 0x5C ? 3 : 4;
    internal static TimeSpan FromMilliseconds(long value) => TimeSpan.FromTicks(Math.Clamp(value, 0, TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond) * TimeSpan.TicksPerMillisecond);
}
