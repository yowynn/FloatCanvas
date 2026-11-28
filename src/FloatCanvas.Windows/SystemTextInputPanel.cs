using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;
using static FloatCanvas.Windows.NativeMethods;

namespace FloatCanvas.Windows;

// The shell can host TextInputHost's CoreWindow inside an Explorer-owned frame.
// Neither the frame nor its search box has to become the foreground HWND.
internal sealed record SystemTextInputPanel(nint Content, nint Frame, uint Process)
{
    internal static SystemTextInputPanel? FromPointer(nint target)
    {
        if (target == 0) return null;
        nint frame = GetAncestor(target, 2);
        if (frame == 0) return null;
        nint content = target;
        while (content != 0 && content != frame && Class(content) != "Windows.UI.Core.CoreWindow")
            content = GetAncestor(content, 1);
        if (content == frame && Class(frame) == "ApplicationFrameWindow")
            content = FindWindowExW(frame, 0, "Windows.UI.Core.CoreWindow", null);
        if (content == 0 || Class(content) != "Windows.UI.Core.CoreWindow" ||
            GetWindowThreadProcessId(content, out uint pid) == 0) return null;
        using var process = OpenProcess(0x1000, false, pid);
        if (process.IsInvalid) return null;
        var path = new StringBuilder(1024); int length = path.Capacity;
        if (!QueryFullProcessImageNameW(process, 0, path, ref length) || !IsSystemInputHost(path.ToString())) return null;
        var panel = new SystemTextInputPanel(content, frame, pid);
        return panel.IsVisible ? panel : null;
    }

    internal static IEnumerable<SystemTextInputPanel> VisiblePanels()
    {
        // Windows 11 can keep the frame in Explorer while TextInputHost owns
        // its child. Other builds expose the input CoreWindow directly.
        foreach (var frameClass in new[] { "ApplicationFrameWindow", "Windows.UI.Core.CoreWindow" })
        {
            nint frame = 0;
            while ((frame = FindWindowExW(0, frame, frameClass, null)) != 0)
            {
                if (!IsWindowVisible(frame) || DwmGetWindowAttribute(frame, 14, out int cloak, sizeof(int)) != 0 || cloak != 0) continue;
                if (frameClass == "Windows.UI.Core.CoreWindow")
                {
                    if (FromPointer(frame) is { } standalone) yield return standalone;
                    continue;
                }
                SystemTextInputPanel? panel = null;
                EnumChildWindows(frame, (child, _) =>
                {
                    if (IsWindowVisible(child) && Class(child) == "Windows.UI.Core.CoreWindow")
                        panel = FromPointer(child);
                    return panel is null;
                }, 0);
                if (panel is not null) yield return panel;
            }
        }
    }

    private delegate bool ChildWindowCallback(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, ChildWindowCallback callback, nint parameter);

    internal bool IsVisible => IsWindowVisible(Content) && IsWindowVisible(Frame) &&
        GetAncestor(Content, 2) == Frame && GetWindowThreadProcessId(Content, out uint pid) != 0 && pid == Process &&
        DwmGetWindowAttribute(Frame, 14, out int cloak, sizeof(int)) == 0 && cloak == 0;

    internal static bool IsSystemInputHost(string path)
    {
        var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemApps");
        string relative = Path.GetRelativePath(apps, path);
        string? package = Path.GetDirectoryName(relative);
        return package is not null && !package.Contains(Path.DirectorySeparatorChar) &&
            package.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) &&
            package.EndsWith("_cw5n1h2txyewy", StringComparison.OrdinalIgnoreCase) &&
            (Path.GetFileName(relative).Equals("TextInputHost.exe", StringComparison.OrdinalIgnoreCase) ||
             Path.GetFileName(relative).Equals("InputApp.exe", StringComparison.OrdinalIgnoreCase));
    }

    private static string Class(nint window)
    {
        var name = new StringBuilder(128);
        return GetClassNameW(window,name,name.Capacity) > 0 ? name.ToString() : "";
    }
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder name, ref int size);
}

// Discovery is armed only while Windows handles the opening shortcut. An
// existing touch keyboard or unrelated input surface cannot claim the lease.
internal sealed class EmojiPanelOpening
{
    private SystemTextInputPanel[]? alreadyVisible;
    private long deadline;
    internal static bool IsShortcut(uint key, OverlayModifiers modifiers) =>
        key is 0xBE or 0xBA && modifiers == OverlayModifiers.Windows;

    internal void Begin(long now, IEnumerable<SystemTextInputPanel> visible)
    {
        alreadyVisible = visible.ToArray();
        deadline = now + 3000;
    }

    internal void Cancel() => alreadyVisible = null;

    internal SystemTextInputPanel? FindNew(long now, Func<IEnumerable<SystemTextInputPanel>> visible)
    {
        if (alreadyVisible is null) return null;
        if (now >= deadline) { Cancel(); return null; }
        var found = visible().FirstOrDefault(panel => !alreadyVisible.Contains(panel));
        if (found is not null) Cancel();
        return found;
    }
}
