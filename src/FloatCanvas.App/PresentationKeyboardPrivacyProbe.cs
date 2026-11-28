using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace FloatCanvas.App;

internal enum PresentationFocusKind { Ordinary, Editable, UnknownEditability, Password }

/// <summary>One lazy MTA query worker. A stalled accessibility provider cannot accumulate workers or block disposal.</summary>
internal sealed class PresentationKeyboardPrivacyProbe : IDisposable
{
    private readonly record struct RequestInfo(long Id, nint Foreground);
    private readonly object gate = new();
    private readonly Action<long, nint, PresentationFocusKind?> completed;
    private readonly Func<PresentationFocusKind?> query;
    private readonly Func<nint> foreground;
    private readonly TaskCompletionSource termination = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private RequestInfo? pending;
    private Thread? worker;
    private bool disposed;

    internal Task Completed => termination.Task;

    internal PresentationKeyboardPrivacyProbe(Action<long, nint, bool?> completed, Func<bool?>? query = null, Func<nint>? foreground = null)
        : this((id, window, kind) => completed(id, window, kind is null ? null : kind == PresentationFocusKind.Password),
            query is null ? ClassifyFocus : () => query() switch { true => PresentationFocusKind.Password, false => PresentationFocusKind.Ordinary, _ => null }, foreground)
    { }

    internal PresentationKeyboardPrivacyProbe(Action<long, nint, PresentationFocusKind?> completed, Func<PresentationFocusKind?> query, Func<nint>? foreground = null)
    {
        this.completed = completed ?? throw new ArgumentNullException(nameof(completed));
        this.query = query;
        this.foreground = foreground ?? GetForegroundWindow;
    }

    internal void Request(long requestId, nint expectedForeground)
    {
        lock (gate)
        {
            if (disposed) return;
            pending = new(requestId, expectedForeground);
            if (worker is null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "FloatCanvas presentation privacy" };
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            }
            Monitor.Pulse(gate);
        }
    }

    private void Run()
    {
        try
        {
            while (true)
            {
                RequestInfo request;
                lock (gate)
                {
                    while (!disposed && pending is null) Monitor.Wait(gate);
                    if (disposed) return;
                    request = pending!.Value; pending = null;
                }
                PresentationFocusKind? result = null;
                try
                {
                    if (request.Foreground != 0 && foreground() == request.Foreground)
                    {
                        result = query();
                        if (foreground() != request.Foreground) result = null;
                    }
                }
                catch { result = null; }
                if (Volatile.Read(ref disposed)) return;
                // The owner rechecks request ID/epoch on its dispatcher. Never hold the request gate across external code.
                try { completed(request.Id, request.Foreground, result); }
                catch { /* A callback failure must not terminate the background process or create another worker. */ }
            }
        }
        finally { termination.TrySetResult(); }
    }

    internal static PresentationFocusKind? ClassifyFocus() => ClassifyElement(AutomationElement.FocusedElement);

    internal static PresentationFocusKind? ClassifyElement(AutomationElement? element)
    {
        if (element is null) return null;
        var password = element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
        if (password is true) return PresentationFocusKind.Password;
        var type = element.Current.ControlType;
        // Native non-text controls commonly omit IsPassword altogether.
        if (type == ControlType.Button || type == ControlType.CheckBox || type == ControlType.RadioButton ||
            type == ControlType.TabItem || type == ControlType.MenuItem || type == ControlType.Slider)
            return PresentationFocusKind.Ordinary;
        if (password is not false) return null;
        try { return ClassifyEditability(element, type); }
        catch (ElementNotAvailableException) { return null; }
        catch (InvalidOperationException) { return PresentationFocusKind.UnknownEditability; }
        catch (COMException) { return PresentationFocusKind.UnknownEditability; }
    }

    private static PresentationFocusKind ClassifyEditability(AutomationElement element, ControlType type)
    {
        bool textControl = type == ControlType.Edit || type == ControlType.Document || type == ControlType.ComboBox;
        if (textControl && element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
            return ((ValuePattern)value).Current.IsReadOnly ? PresentationFocusKind.Ordinary : PresentationFocusKind.Editable;
        if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
        {
            var text = (TextPattern)pattern;
            var range = text.SupportedTextSelection == SupportedTextSelection.None ? text.DocumentRange :
                text.GetSelection().FirstOrDefault() ?? text.DocumentRange;
            if (range.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool readOnly)
                return readOnly ? PresentationFocusKind.Ordinary : PresentationFocusKind.Editable;
        }
        return type == ControlType.Edit ? PresentationFocusKind.Editable : PresentationFocusKind.Ordinary;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            Volatile.Write(ref disposed, true); pending = null; Monitor.PulseAll(gate);
            if (worker is null) termination.TrySetResult();
        }
    }
}
