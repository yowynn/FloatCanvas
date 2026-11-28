using L = FloatCanvas.Localization.AppText;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FloatCanvas.Windows;

/// <summary>
/// Suppresses keyboard input during an explicitly maintained editing lease. No SendInput,
/// target-process injection, WPF dispatch or foreground activation is performed here.
/// A second read-only hook records exact mouse-press modifiers on this same input thread;
/// it always passes the original mouse event unchanged.
/// A matching held-key tail remains suppressed until its release or two seconds of stream silence.
/// Only matching observed hook releases (VK/scan/extended flag) clear a tail early; the zero
/// global async state of a suppressed key is not evidence that the physical key was released.
/// Windows chords pass to the OS; foreground outside the acknowledged owner and Alt+Tab/etc end the lease.
/// Delegated leases retain native modifier streams so system switching needs no reconstruction.
/// Ordinary leases never reconstruct already-suppressed modifiers globally and cannot by
/// themselves promise a working OS Alt+Tab chord. Ctrl+Alt+Esc releases the lease
/// on the hook thread. Hook/native/notification failures unconditionally fail open, including tails.
/// </summary>
public sealed class KeyboardInputIsolation : IDisposable
{
    private readonly object gate = new();
    private readonly KeyboardSuppressionState state;
    private readonly KeyboardModifierHistory modifierHistory;
    private readonly IsolatedPointerPresses pointerPresses;
    private readonly CaptureInputObservationBuffer inputObservations = new();
    private readonly PresentationInputTap presentationInput = new();
    private const int RecentKeyboardMessageLimit = 128;
    private readonly List<SeenKeyboardMessage> recentKeyboardMessages = new(RecentKeyboardMessageLimit);
    private int nextKeyboardMessage;
    private readonly record struct KeyboardMessageIdentity(int Key, uint Scan, uint Extended, uint Time, bool Up);
    private readonly record struct SeenKeyboardMessage(KeyboardMessageIdentity Identity, KeyboardMessageSource Sources);
    [Flags]
    private enum KeyboardMessageSource : byte { Hook = 1, Window = 2, Raw = 4 }
    private uint presentationInputMessage;
    private readonly nint notificationWindow;
    private readonly uint notificationThreadId;
    private readonly uint notificationMessage;
    private readonly long heartbeatMilliseconds;
    private readonly Native.HookProcedure callback;
    private readonly Native.HookProcedure pointerCallback;
    private readonly Thread thread;
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private nint hook, pointerHook;
    private uint threadId;
    private int stopped, disposed, lastWin32Error;
    private long lastHeartbeat, externalInputVersion, leaseStartedAt;
    private Exception? failure;
    private bool notificationFailed;
    // Published on the owner UI thread only after native delegation is acknowledged.
    // Hook callbacks never call the thread-affine COM backend.
    private readonly EmojiPanelOpening emojiPanelOpening = new();
    private SystemTextInputPanel? systemTextPanel;
    private nint delegatedForeground;
    private uint delegatedProcess;

    private KeyboardInputIsolation(nint window, uint message, int queueCapacity, TimeSpan timeout)
    {
        RequireOwnWindow(window);
        if (message is < 0x8000 or > 0xBFFF) throw new ArgumentOutOfRangeException(nameof(message), L.Get("Keyboard.PrivateMessageRequired"));
        if (timeout < TimeSpan.FromMilliseconds(250) || timeout > TimeSpan.FromSeconds(10))
            throw new ArgumentOutOfRangeException(nameof(timeout));
        notificationWindow = window; notificationMessage = message; heartbeatMilliseconds = (long)timeout.TotalMilliseconds;
        notificationThreadId = Native.GetWindowThreadProcessId(window, out _);
        state = new(queueCapacity, 2000);
        modifierHistory = new(queueCapacity + 1);
        pointerPresses = new(queueCapacity);
        callback = OnKeyboard;
        pointerCallback = OnPointer;
        thread = new Thread(MessageLoop) { Name = "FloatCanvas private keyboard input", IsBackground = true };
    }

    public static async Task<KeyboardInputIsolation> StartAsync(nint notificationWindow, uint notificationMessage,
        int queueCapacity = 256, TimeSpan? heartbeatTimeout = null, CancellationToken cancellationToken = default)
    {
        var service = new KeyboardInputIsolation(notificationWindow, notificationMessage, queueCapacity,
            heartbeatTimeout ?? TimeSpan.FromMilliseconds(1200));
        try
        {
            service.thread.Start();
            await service.started.Task.WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
            return service;
        }
        catch { service.Dispose(); throw; }
    }

    public bool IsLeaseActive { get { lock (gate) return state.IsActive; } }
    public long CurrentLeaseId { get { lock (gate) return state.LeaseId; } }
    internal void ConfigurePresentationInputTap(bool keyboard, bool pointer, long epoch, uint message)
    {
        if (message is < 0x8000 or > 0xBFFF) throw new ArgumentOutOfRangeException(nameof(message));
        lock (gate)
        {
            presentationInputMessage = message;
            presentationInput.Configure(keyboard, pointer, epoch);
            if (!keyboard) { recentKeyboardMessages.Clear(); nextKeyboardMessage = 0; }
        }
    }
    internal bool TryDrainPresentationInput(uint generation, out PresentationObservedBatch? batch)
    { lock (gate) return presentationInput.TryDrain(generation, out batch); }
    internal void ObserveOrdinaryKeyboardMessage(uint vk, uint scan, uint flags, uint time, uint message, bool raw = false)
    {
        bool up = message is 0x101 or 0x105;
        var identity = KeyboardIdentity(vk, scan, flags, time, up);
        lock (gate)
        {
            long now = Environment.TickCount64;
            nint foreground = Native.GetForegroundWindow();
            if (!state.IsActive || delegatedForeground != 0 || !OwnsWindow(foreground) ||
                now - Volatile.Read(ref lastHeartbeat) > heartbeatMilliseconds ||
                raw && unchecked((int)(time - (uint)leaseStartedAt)) < 0) return;

            // An inherited key was originally left with Windows. Its native release
            // can arrive after entry even if the hook saw it before the lease began.
            if (up && Native.GetAsyncKeyState(identity.Key) >= 0 &&
                state.ReconcilePassedRelease(vk, scan, flags, time, message, foreground, now))
            {
                if (state.IsActive) modifierHistory.Record(time, now, state.CurrentModifiers);
                NotifyLocked();
            }
            if (RememberPresentationKey(identity, raw ? KeyboardMessageSource.Raw : KeyboardMessageSource.Window))
                NotifyPresentationInputLocked(presentationInput.Keyboard(vk, scan, flags, up, now, true));
        }
    }
    private bool RememberPresentationKey(KeyboardMessageIdentity identity, KeyboardMessageSource source)
    {
        if (!presentationInput.ObservesKeyboard) return false;
        for (int offset = 0; offset < recentKeyboardMessages.Count; offset++)
        {
            int index = (nextKeyboardMessage + offset) % recentKeyboardMessages.Count;
            var entry = recentKeyboardMessages[index];
            if (entry.Identity != identity || (entry.Sources & source) != 0) continue;
            recentKeyboardMessages[index] = entry with { Sources = entry.Sources | source };
            return false;
        }
        var message = new SeenKeyboardMessage(identity, source);
        if (recentKeyboardMessages.Count < RecentKeyboardMessageLimit) recentKeyboardMessages.Add(message);
        else
        {
            recentKeyboardMessages[nextKeyboardMessage] = message;
            nextKeyboardMessage = (nextKeyboardMessage + 1) % RecentKeyboardMessageLimit;
        }
        return true;
    }
    private static KeyboardMessageIdentity KeyboardIdentity(uint vk, uint scan, uint flags, uint time, bool up) =>
        new(KeyboardSuppressionState.Canonical((int)vk, scan, flags), scan & 255, flags & 1, time, up);
    private void NotifyPresentationInputLocked(uint generation)
    {
        if (generation == 0 || presentationInputMessage == 0) return;
        if (!OwnsWindow(notificationWindow) || !Native.PostMessage(notificationWindow, presentationInputMessage, generation, 0))
            presentationInput.Clear(); // A visual notification must never change keyboard suppression.
    }
    public int QueuedPacketCount { get { lock (gate) return state.QueuedCount; } }
    public long SuppressedCount { get { lock (gate) return state.SuppressedCount; } }
    public long TailSuppressedCount { get { lock (gate) return state.TailSuppressedCount; } }
    public KeyboardLeaseEndReason? LastEndReason { get { lock (gate) return state.LastEndReason; } }
    public int LastWin32Error => Volatile.Read(ref lastWin32Error);
    public Exception? Failure => Volatile.Read(ref failure);
    public bool IsThreadAlive => thread.IsAlive;
    // The hooks remain installed during clean capture, but never suppress external input.
    internal long ExternalInputVersion => Interlocked.Read(ref externalInputVersion);
    // The UI takes a bounded immutable copy only when publishing a capture boundary.
    internal IReadOnlyList<CaptureInputObservation> GetCaptureInputObservationsAfter(long version, uint? startTime = null)
    { lock (gate) return inputObservations.SnapshotAfter(version, startTime); }
    internal bool TryGetModifiers(uint? messageTime, out OverlayModifiers modifiers)
    {
        lock (gate)
        {
            modifiers = messageTime is { } time ? modifierHistory.At(time, Environment.TickCount64) : state.CurrentModifiers;
            return state.IsActive;
        }
    }
    internal bool IsChordHeld(int virtualKey, OverlayModifiers modifiers)
    {
        lock (gate) return state.IsChordHeld(virtualKey, modifiers);
    }
    internal bool TryGetPointerModifiers(uint messageTime, OverlayPoint position, OverlayMouseButton button,
        bool isPress, out OverlayModifiers modifiers)
    {
        lock (gate)
        {
            if (!state.IsActive) { modifiers = OverlayModifiers.None; return false; }
            if (!isPress || !pointerPresses.TryTake(messageTime, position, button, out modifiers))
                modifiers = modifierHistory.At(messageTime, Environment.TickCount64);
            return true;
        }
    }
    /// <summary>Tail idle timeout. Continuing matching repeats renew it until the observed keyup.</summary>
    public TimeSpan TailQuarantineTimeout => TimeSpan.FromSeconds(2);

    /// <summary>
    /// Call on the UI thread after verifying editing entry. Does not wait for the hook thread.
    /// Keys already globally down retain their repeat/release stream; they are not isolated.
    /// Synchronously resets this thread's private keyboard state for the new lease, preserving
    /// current mouse-button bits. Stale old-lease balances can then safely be ignored by the UI.
    /// </summary>
    public long BeginLease(HotkeyBinding toggle, HotkeyBinding hide)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        if (Volatile.Read(ref stopped) != 0 || Failure is not null) throw new InvalidOperationException(L.Get("Keyboard.IsolationUnavailable"), Failure);
        ValidateHotkey(toggle); ValidateHotkey(hide);
        if (!OwnsWindow(Native.GetForegroundWindow())) throw new InvalidOperationException(L.Get("Keyboard.ForegroundRequired"));
        lock (gate)
        {
            if (Volatile.Read(ref stopped) != 0) throw new InvalidOperationException(L.Get("Keyboard.IsolationStopped"));
            delegatedForeground = 0; delegatedProcess = 0;
            return BeginLeaseCore(toggle, hide);
        }
    }

    internal long BeginDelegatedLease(HotkeyBinding toggle, HotkeyBinding hide, nint target)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ValidateHotkey(toggle); ValidateHotkey(hide);
        lock (gate)
        {
            if (Volatile.Read(ref stopped) != 0 || Failure is not null)
                throw new InvalidOperationException(L.Get("Keyboard.IsolationUnavailable"), Failure);
            uint process = 0;
            if (target == 0 || !Native.IsWindow(target) || Native.GetWindowThreadProcessId(target, out process) == 0 ||
                (Native.GetForegroundWindow() != target && !OwnsWindow(Native.GetForegroundWindow())))
                throw new InvalidOperationException(L.Get("Keyboard.ForegroundRequired"));
            delegatedForeground = target; delegatedProcess = process;
            try { return BeginLeaseCore(toggle, hide); }
            catch { delegatedForeground = 0; delegatedProcess = 0; throw; }
        }
    }

    private bool OwnsKeyboardForeground(nint foreground) => OwnsWindow(foreground) ||
        delegatedForeground != 0 && foreground == delegatedForeground && Native.IsWindow(foreground) &&
        Native.GetWindowThreadProcessId(foreground, out uint process) != 0 && process == delegatedProcess;

    /// <summary>
    /// A caller-owned short internal transition may replace exactly one foreground-ended
    /// lease. Rechecks reason, identity and real foreground under the hook-state lock;
    /// no window activation, focus change or global input reconstruction occurs.
    /// </summary>
    internal bool TryResumeForegroundLease(long endedLease, HotkeyBinding toggle, HotkeyBinding hide, out long lease)
    {
        lease = 0;
        lock (gate)
        {
            if (Volatile.Read(ref disposed) != 0 || Volatile.Read(ref stopped) != 0 || Failure is not null ||
                state.LeaseId != endedLease || !state.CanResumeForegroundLoss ||
                !OwnsWindow(Native.GetForegroundWindow()) || !IsInputDesktopAvailable()) return false;
            lease = BeginLeaseCore(toggle, hide);
            return true;
        }
    }

    internal bool TryGetInputMethodSwitch(long expectedLease, out nint origin)
    {
        lock (gate)
        {
            origin = 0;
            return Failure is null && Volatile.Read(ref stopped) == 0 &&
                state.TryGetInputMethodSwitch(expectedLease, Environment.TickCount64, out origin) && OwnsWindow(origin);
        }
    }

    internal void CancelInputMethodSwitch() { lock (gate) state.CancelInputMethodSwitch(); }

    internal bool TryResumeInputMethodLease(long endedLease, HotkeyBinding toggle, HotkeyBinding hide, out long lease)
    {
        lock (gate)
        {
            lease = 0;
            if (Volatile.Read(ref disposed) != 0 || Volatile.Read(ref stopped) != 0 || Failure is not null ||
                !state.CanResumeForegroundLoss || !state.TryGetInputMethodSwitch(endedLease, Environment.TickCount64, out var origin) ||
                Native.GetForegroundWindow() != origin || !OwnsWindow(origin) || !IsInputDesktopAvailable()) return false;
            lease = BeginLeaseCore(toggle, hide);
            return true;
        }
    }

    private long BeginLeaseCore(HotkeyBinding toggle, HotkeyBinding hide)
    {
        var initial = new byte[256];
        if (!Native.GetKeyboardState(initial)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var beforeRefresh=(byte[])initial.Clone();
        // Serialize this brief snapshot with hook-state updates. No UI callback/wait occurs.
        // Never infer inherited keys from the relay's possibly still-down local state.
        for (int i = 1; i < 255; i++)
            if (i is not (1 or 2 or 4 or 5 or 6))
                initial[i] = (byte)((initial[i] & 0x7F) | (Native.GetAsyncKeyState(i) < 0 ? 0x80 : 0));
        long now = Environment.TickCount64;
        systemTextPanel = null; emojiPanelOpening.Cancel();
        leaseStartedAt = now;
        Volatile.Write(ref lastHeartbeat, now);
        long lease = state.Begin(initial, toggle, hide, now, passModifiers: delegatedForeground != 0);
        modifierHistory.Reset(now, state.CurrentModifiers);
        pointerPresses.Clear();
        if (!Native.SetKeyboardState(state.CopyLocalState()))
        {
            int error = Marshal.GetLastWin32Error();
            Volatile.Write(ref lastWin32Error, error);
            state.End(KeyboardLeaseEndReason.HookFailure, now); NotifyLocked();
            throw new Win32Exception(error, L.Get("Keyboard.LocalStateInitializationFailed"));
        }
        KeyboardStateTrace.RecordWrite("BeginKeyboardLease",lease,0,beforeRefresh,state.CopyLocalState());
        NotifyLocked();
        if (!state.IsActive || Volatile.Read(ref stopped) != 0)
            throw new InvalidOperationException(L.Get("Keyboard.UiNotificationFailed"), Failure);
        return lease;
    }

    public void EndLease(KeyboardLeaseEndReason reason = KeyboardLeaseEndReason.Explicit)
    { lock (gate) { state.End(reason, Environment.TickCount64); delegatedForeground = 0; delegatedProcess = 0; pointerPresses.Clear(); NotifyLocked(); } }
    /// <summary>Atomically replaces both private command bindings without restarting an active lease.</summary>
    public void UpdateHotkeys(HotkeyBinding toggle, HotkeyBinding hide)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ValidateHotkey(toggle); ValidateHotkey(hide);
        if (toggle.VirtualKey != 0 && toggle == hide) throw new ArgumentException(L.Get("Hotkeys.DuplicateBindings"));
        lock (gate) state.UpdateHotkeys(toggle, hide);
    }
    internal void UpdateCommandHotkeys(Dictionary<int, HotkeyBinding> bindings) { lock(gate) state.CommandHotkeys = bindings; }
    internal void SuspendCommands(bool suspended) { lock (gate) state.CommandsSuspended = suspended; }
    /// <summary>Call regularly from the UI dispatcher, including while static and in modal loops.</summary>
    public void Heartbeat() => Volatile.Write(ref lastHeartbeat, Environment.TickCount64);

    /// <summary>
    /// Claims one packet. Until CompletePacket, no following packet notification is posted.
    /// Keep that packet's local keyboard state through the resulting character/TSF processing.
    /// </summary>
    public bool TryDequeue(out KeyboardInputPacket? packet)
    { lock (gate) return state.TryDequeue(out packet); }
    /// <summary>Call after local TranslateMessage/dispatch; queued WM_CHAR must precede the next wake.</summary>
    public void CompletePacket(long sequence)
    { lock (gate) { if (state.Complete(sequence)) NotifyLocked(); } }

    private void NotifyLocked()
    {
        if (notificationFailed || !state.NeedsNotification) return;
        bool own = OwnsWindow(notificationWindow);
        if (!own || !Native.PostMessage(notificationWindow, notificationMessage, 0, 0))
        {
            int error = own ? Marshal.GetLastWin32Error() : 1400;
            Volatile.Write(ref lastWin32Error, error);
            Volatile.Write(ref failure, new Win32Exception(error, "The private keyboard queue could not notify its UI."));
            notificationFailed = true;
            state.End(KeyboardLeaseEndReason.NotificationFailed, Environment.TickCount64);
            // There is no functioning UI sink to balance: stop all suppression and remove the
            // hook through its own pump. Passing the current event must also pass its future up.
            Volatile.Write(ref stopped, 1);
            uint id = Volatile.Read(ref threadId);
            if (id != 0) Native.PostThreadMessage(id, 0x12, 0, 0);
            return;
        }
        state.MarkNotificationPosted();
    }

    private nint OnKeyboard(int code, nuint message, nint data)
    {
        if (code != 0 || Volatile.Read(ref stopped) != 0 || message is not (0x100 or 0x101 or 0x104 or 0x105))
            return Native.CallNextHookEx(0, code, message, data);
        try
        {
            var key = Marshal.PtrToStructure<Native.KeyboardEvent>(data);
            long now = Environment.TickCount64;
            bool suppress;
            lock (gate)
            {
                // Sample the foreground in the same critical section as the lease identity.
                // An old outside snapshot must not end a lease the UI has just replaced.
                nint foreground = Native.GetForegroundWindow();
                bool own = OwnsKeyboardForeground(foreground);
                bool up = message is 0x101 or 0x105;
                bool opening = !up && EmojiPanelOpening.IsShortcut(key.VirtualKey, state.CurrentModifiers) &&
                    !state.IsChordHeld((int)key.VirtualKey, state.CurrentModifiers);
                if (!own || !state.IsActive) { systemTextPanel = null; emojiPanelOpening.Cancel(); }
                else if (opening && systemTextPanel is null)
                    emojiPanelOpening.Begin(now, SystemTextInputPanel.VisiblePanels());
                else
                {
                    if (!up && (state.CurrentModifiers & OverlayModifiers.Windows) != 0 &&
                        key.VirtualKey is not (0x5B or 0x5C or 0xBE or 0xBA)) emojiPanelOpening.Cancel();
                    // Check before routing the first letter as well as on timer ticks.
                    // The shell can present the picker between two ticks.
                    UpdateSystemTextPanel(now);
                }
                bool panelInput = state.IsActive && systemTextPanel is not null;
                bool newPresentationKey = RememberPresentationKey(KeyboardIdentity(key.VirtualKey, key.ScanCode, key.Flags, key.Time, up), KeyboardMessageSource.Hook);
                long tailsBefore = state.TailSuppressedCount;
                bool shiftKey=key.VirtualKey is 0x10 or 0xA0 or 0xA1;
                OverlayPoint? pointerPosition=shiftKey&&Native.GetPhysicalCursorPos(out var cursor)?new(cursor.X,cursor.Y):null;
                bool? pointerLeftDown=shiftKey?Native.GetAsyncKeyState(1)<0:null;
                suppress = state.Process(key.VirtualKey, key.ScanCode, key.Flags, key.Time, up,
                    (uint)message, foreground, own, now - Volatile.Read(ref lastHeartbeat) <= heartbeatMilliseconds, now,pointerPosition,pointerLeftDown,panelInput);
                if (!own && message is 0x100 or 0x104)
                {
                    long observedVersion = CaptureInputIntent.CountsKeyboard(own, suppress)
                        ? Interlocked.Increment(ref externalInputVersion) : ExternalInputVersion;
                    inputObservations.Record(new(observedVersion, CaptureInputSource.KeyboardDown, key.Time, key.Flags,
                        foreground, 0, suppress, state.TailSuppressedCount != tailsBefore));
                }
                if (state.IsActive) modifierHistory.Record(key.Time, now, state.CurrentModifiers);
                try
                {
                    if (newPresentationKey)
                        NotifyPresentationInputLocked(presentationInput.Keyboard(key.VirtualKey, key.ScanCode, key.Flags,
                            up, now, true, foreground == 0 ? PresentationInputOwner.Unknown :
                            own ? PresentationInputOwner.FloatCanvas : PresentationInputOwner.OtherApplication));
                }
                catch { presentationInput.Clear(); } // A visual observer cannot end the editing lease.
                NotifyLocked();
            }
            return suppress && Volatile.Read(ref stopped) == 0 ? 1 : Native.CallNextHookEx(0, code, message, data);
        }
        catch (Exception error)
        {
            Fail(error);
            return Native.CallNextHookEx(0, code, message, data);
        }
    }

    private nint OnPointer(int code, nuint message, nint data)
    {
        if (code == 0 && Volatile.Read(ref stopped) == 0 &&
            (IsCapturePointerInteraction(message) || message is 0x202 or 0x205 or 0x208 or 0x20C))
        {
            try
            {
                var press = Marshal.PtrToStructure<Native.MouseEvent>(data);
                nint foreground = Native.GetForegroundWindow();
                nint target = Native.WindowFromPoint(new(press.X, press.Y));
                bool externalTarget = target != 0 && !OwnsWindow(target);
                // WindowFromPoint is not the recipient while our foreground UI thread
                // owns mouse capture (including the legacy offscreen input carrier).
                var info = new Native.GuiThreadInfo { Size = (uint)Marshal.SizeOf<Native.GuiThreadInfo>() };
                long now = Environment.TickCount64;
                lock (gate)
                {
                    bool own = OwnsKeyboardForeground(foreground);
                    if (message is 0x201 or 0x204 or 0x207 or 0x20B)
                    {
                        emojiPanelOpening.Cancel();
                        systemTextPanel = state.IsActive && own && externalTarget ? SystemTextInputPanel.FromPointer(target) : null;
                    }
                    // With delegation the hit-tested external window is not the input
                    // recipient, even before the first canvas press acquires capture.
                    bool ownCapture = own && state.IsActive && (delegatedForeground != 0 || systemTextPanel is not null) ||
                        externalTarget && own && Native.GetGUIThreadInfo(notificationThreadId, ref info) && OwnsWindow(info.Capture);
                    if (IsCapturePointerInteraction(message) && CaptureInputIntent.CountsPointer(externalTarget, own, ownCapture))
                    {
                        long observedVersion = Interlocked.Increment(ref externalInputVersion);
                        inputObservations.Record(new(observedVersion,
                            message is 0x20A or 0x20E ? CaptureInputSource.PointerWheel : CaptureInputSource.PointerPress,
                            press.Time, press.Flags, foreground, target, false, false));
                        state.ObserveExternalPointerPress(now);
                        pointerPresses.Clear();
                        NotifyLocked();
                    }
                    if (message is 0x201 or 0x204 or 0x207 && own && state.IsActive &&
                        now - Volatile.Read(ref lastHeartbeat) <= heartbeatMilliseconds)
                        pointerPresses.Record((uint)message, press.Time, new(press.X, press.Y), state.CurrentModifiers);
                    try
                    {
                        NotifyPresentationInputLocked(presentationInput.Pointer((uint)message, press.X, press.Y, now,
                            own && state.IsActive && now - Volatile.Read(ref lastHeartbeat) <= heartbeatMilliseconds, press.Data));
                    }
                    catch { presentationInput.Clear(); } // Keep the original pointer stream unchanged.
                }
            }
            catch (Exception error) { Fail(error); }
        }
        // Observation only: this hook never blocks, redirects, or reconstructs mouse input.
        return Native.CallNextHookEx(0, code, message, data);
    }

    // A wheel/X-button action is explicit input even if it leaves foreground on the
    // same external HWND. Merely moving the pointer or releasing a button is not.
    internal static bool IsCapturePointerInteraction(nuint message) => message is
        0x201 or 0x204 or 0x207 or 0x20A or 0x20B or 0x20D or 0x20E;

    // Called with gate held. A closed or cloaked picker stops owning new keys immediately.
    private void UpdateSystemTextPanel(long now)
    {
        if (systemTextPanel is not null && !systemTextPanel.IsVisible) systemTextPanel = null;
        systemTextPanel ??= emojiPanelOpening.FindNew(now, SystemTextInputPanel.VisiblePanels);
    }

    private void Watchdog()
    {
        long now = Environment.TickCount64;
        long observedLease;
        lock (gate)
        {
            if (!state.IsActive) { state.ExpireTails(now); NotifyLocked(); return; }
            observedLease = state.LeaseId;
        }
        bool desktopAvailable = IsInputDesktopAvailable();
        lock (gate)
        {
            nint foreground = Native.GetForegroundWindow();
            bool own = OwnsKeyboardForeground(foreground) && desktopAvailable;
            state.ExpireTails(now);
            if (state.IsActive && state.LeaseId == observedLease)
            {
                if (!own) state.End(KeyboardLeaseEndReason.ForegroundLost, now);
                else if (now - Volatile.Read(ref lastHeartbeat) > heartbeatMilliseconds) state.End(KeyboardLeaseEndReason.HeartbeatExpired, now);
                else
                {
                    UpdateSystemTextPanel(now);
                    if (delegatedForeground == 0 && state.ReconcilePassedReleases(static key => Native.GetAsyncKeyState(key) < 0, foreground, now))
                        modifierHistory.Record(unchecked((uint)now), now, state.CurrentModifiers);
                }
            }
            NotifyLocked();
        }
    }

    private void MessageLoop()
    {
        nuint timer = 0;
        try
        {
            Native.PeekMessage(out _, 0, 0, 0, 0);
            Volatile.Write(ref threadId, Native.GetCurrentThreadId());
            if (Volatile.Read(ref stopped) != 0) { started.TrySetCanceled(); return; }
            nint installed = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
            if (installed == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), L.Get("Keyboard.HookInstallationFailed"));
            Interlocked.Exchange(ref hook, installed);
            nint installedPointer = Native.SetWindowsHookEx(14, pointerCallback, Native.GetModuleHandle(null), 0);
            if (installedPointer == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), L.Get("Keyboard.HookInstallationFailed"));
            Interlocked.Exchange(ref pointerHook, installedPointer);
            timer = Native.SetTimer(0, 0, 100, 0);
            if (timer == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), L.Get("Keyboard.WatchdogStartFailed"));
            if (Volatile.Read(ref stopped) != 0) { started.TrySetCanceled(); return; }
            started.TrySetResult();
            while (Volatile.Read(ref stopped) == 0)
            {
                int result = Native.GetMessage(out var message, 0, 0, 0);
                if (result == 0) break;
                if (result < 0) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (message.Id == 0x113 && message.WParam == timer) Watchdog();
                else { Native.TranslateMessage(ref message); Native.DispatchMessage(ref message); }
            }
        }
        catch (Exception error) { Fail(error); started.TrySetException(error); }
        finally
        {
            Volatile.Write(ref stopped, 1);
            lock (gate) { state.End(KeyboardLeaseEndReason.HookFailure, Environment.TickCount64); NotifyLocked(); }
            if (timer != 0) Native.KillTimer(0, timer);
            RemoveHook(); started.TrySetCanceled(); GC.KeepAlive(callback); GC.KeepAlive(pointerCallback);
        }
    }

    private void Fail(Exception error)
    {
        Volatile.Write(ref failure, error);
        lock (gate) { state.End(KeyboardLeaseEndReason.HookFailure, Environment.TickCount64); NotifyLocked(); }
        // A native/callback failure is unconditionally fail-open, including held-key tails.
        Volatile.Write(ref stopped, 1);
        uint id = Volatile.Read(ref threadId);
        if (id != 0) Native.PostThreadMessage(id, 0x12, 0, 0);
    }
    private void RemoveHook()
    {
        nint installed = Interlocked.Exchange(ref hook, 0);
        if (installed != 0 && !Native.UnhookWindowsHookEx(installed)) Volatile.Write(ref lastWin32Error, Marshal.GetLastWin32Error());
        nint installedPointer = Interlocked.Exchange(ref pointerHook, 0);
        if (installedPointer != 0 && !Native.UnhookWindowsHookEx(installedPointer)) Volatile.Write(ref lastWin32Error, Marshal.GetLastWin32Error());
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        EndLease(KeyboardLeaseEndReason.Disposed);
        Volatile.Write(ref stopped, 1); RemoveHook();
        uint id = Volatile.Read(ref threadId);
        if (id != 0 && thread.IsAlive) Native.PostThreadMessage(id, 0x12, 0, 0);
        if (Thread.CurrentThread != thread && thread.IsAlive) thread.Join(TimeSpan.FromSeconds(2));
        GC.KeepAlive(callback); GC.KeepAlive(pointerCallback);
    }

    private static bool OwnsWindow(nint window) => window != 0 && Native.IsWindow(window) &&
        Native.GetWindowThreadProcessId(window, out uint pid) != 0 && pid == Environment.ProcessId;
    private static void RequireOwnWindow(nint window)
    { if (!OwnsWindow(window)) throw new ArgumentException(L.Get("Keyboard.OwnNotificationWindowRequired"), nameof(window)); }
    /// <summary>Validates the input-isolation contract without native calls or changing any saved setting.</summary>
    public static void ValidateHotkey(HotkeyBinding binding) => KeyboardSuppressionState.ValidateHotkey(binding);
    private static bool IsInputDesktopAvailable()
    {
        nint desktop = Native.OpenInputDesktop(0, false, 1);
        if (desktop == 0) return false;
        try
        {
            nint current = Native.GetThreadDesktop(Native.GetCurrentThreadId());
            // Desktop names are local to the current window station. Fixed stack buffers avoid
            // allocations; this native check runs only on the watchdog, never inside the hook.
            return current != 0 && DesktopNamesEqual(desktop, current);
        }
        finally { Native.CloseDesktop(desktop); }
    }
    private static unsafe bool DesktopNamesEqual(nint input, nint current)
    {
        const int capacity = 256;
        char* inputName = stackalloc char[capacity]; char* currentName = stackalloc char[capacity];
        if (!Native.GetUserObjectInformation(input, 2, inputName, capacity * sizeof(char), out uint inputLength) ||
            !Native.GetUserObjectInformation(current, 2, currentName, capacity * sizeof(char), out uint currentLength) ||
            inputLength == 0 || inputLength != currentLength || inputLength > capacity * sizeof(char)) return false;
        return new ReadOnlySpan<char>(inputName, (int)inputLength / sizeof(char)).Equals(
            new ReadOnlySpan<char>(currentName, (int)currentLength / sizeof(char)), StringComparison.OrdinalIgnoreCase);
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct KeyboardEvent
        { public uint VirtualKey, ScanCode, Flags, Time; public nuint ExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] internal struct MouseEvent
        { public int X, Y; public uint Data, Flags, Time; public nuint ExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] internal readonly struct Point(int x, int y)
        { internal readonly int X = x, Y = y; }
        [StructLayout(LayoutKind.Sequential)] internal struct Message
        { public nint Window; public uint Id; public nuint WParam; public nint LParam; public uint Time; public int X, Y; public uint Private; }
        [StructLayout(LayoutKind.Sequential)] internal struct GuiThreadInfo
        {
            public uint Size, Flags;
            public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int CaretLeft, CaretTop, CaretRight, CaretBottom;
        }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] internal delegate nint HookProcedure(int code, nuint message, nint data);
        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)] internal static extern nint SetWindowsHookEx(int type, HookProcedure callback, nint instance, uint thread);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool UnhookWindowsHookEx(nint hook);
        [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hook, int code, nuint message, nint data);
        [DllImport("user32.dll", EntryPoint = "GetMessageW", SetLastError = true)] internal static extern int GetMessage(out Message message, nint window, uint min, uint max);
        [DllImport("user32.dll", EntryPoint = "PeekMessageW")] internal static extern bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);
        [DllImport("user32.dll")] internal static extern bool TranslateMessage(ref Message message);
        [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] internal static extern nint DispatchMessage(ref Message message);
        [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)] internal static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
        [DllImport("user32.dll", EntryPoint = "PostThreadMessageW", SetLastError = true)] internal static extern bool PostThreadMessage(uint thread, uint message, nuint wParam, nint lParam);
        [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetPhysicalCursorPos(out Point point);
        [DllImport("user32.dll")] internal static extern nint WindowFromPoint(Point point);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);
        [DllImport("user32.dll")] internal static extern bool IsWindow(nint window);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool GetKeyboardState([Out] byte[] state);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetKeyboardState([In] byte[] state);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError = true)] internal static extern nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);
        [DllImport("user32.dll")] internal static extern bool KillTimer(nint window, nuint id);
        [DllImport("user32.dll", SetLastError = true)] internal static extern nint OpenInputDesktop(uint flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint access);
        [DllImport("user32.dll")] internal static extern bool CloseDesktop(nint desktop);
        [DllImport("user32.dll")] internal static extern nint GetThreadDesktop(uint thread);
        [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW", SetLastError = true)] internal static extern unsafe bool GetUserObjectInformation(nint handle, int index, void* information, uint length, out uint required);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] internal static extern nint GetModuleHandle(string? name);
    }
}
