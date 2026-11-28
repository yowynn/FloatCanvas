using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed class CaptionHelpPopup
{
    private static readonly ConditionalWeakTable<Popup, CaptionHelpPopup> Popups = new();
    [ThreadStatic] private static CaptionHelpPopup? active;

    private readonly Window owner;
    private readonly Button button;
    private readonly PopupHandle popup;
    private readonly RoundedSurfaceBorder surface;
    private readonly TextBlock heading = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly MarkdownView reader = new(compact: true);
    private readonly ApplicationDiagnostics? trace = Environment.GetEnvironmentVariable("FLOATCANVAS_TRACE_CAPTION_HELP") == "1"
        ? new(ApplicationPaths.ProfileDirectory) : null;

    private void Trace(string stage, DependencyObject? hit = null)
    {
        if (trace is null) return;
        var popupSource = PresentationSource.FromVisual(surface);
        var hitSource = hit is null ? null : PresentationSource.FromDependencyObject(hit);
        trace.Write("CaptionHelp." + stage, new
        {
            Owner = owner.GetType().Name, Topic = heading.Text, OwnerActive = owner.IsActive, OwnerVisible = owner.IsVisible,
            Hit = hit?.GetType().Name, InHelp = popupSource != null && ReferenceEquals(hitSource, popupSource),
            Focus = System.Windows.Input.Keyboard.FocusedElement?.GetType().Name, Capture = Mouse.Captured?.GetType().Name,
            FocusHwnd = SessionWindowCoordinator.CurrentKeyboardFocus.ToInt64(),
            HelpHwnd = (popupSource as System.Windows.Interop.HwndSource)?.Handle.ToInt64(),
            Foreground = SessionWindowCoordinator.CurrentForeground.ToInt64(),
            Cause = stage == "Close" ? new System.Diagnostics.StackTrace(1, false).ToString() : null
        });
    }

    private CaptionHelpPopup(Window owner, Button button, Popup template)
    {
        this.owner = owner;
        this.button = button;
        var layout = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);
        layout.Children.Add(reader);
        surface = new RoundedSurfaceBorder { BorderThickness = new(1), CornerRadius = new(10), Padding = new(14), Child = layout };
        surface.SetResourceReference(Border.BackgroundProperty, "CanvasSurface");
        surface.SetResourceReference(Border.BorderBrushProperty, "CanvasBorder");
        heading.SetResourceReference(TextBlock.ForegroundProperty, "CanvasText");
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        template.Child = surface;
        popup = PopupHandle.For(template);
        // Help content bubbles input to its window. The question mark only
        // positions the popup and handles presses on its own button surface.
        popup.InputRouteParent = owner;
        popup.CustomPopupPlacementCallback = Place;
        popup.OnClosed((_, _) => StopWatching());
    }

    internal static void Toggle(Window owner, Button button, Popup template)
    {
        if (CloseFor(owner)) return;
        CloseActive();
        Popups.GetValue(template, source => new(owner, button, source)).Open();
    }

    internal static bool CloseFor(Window owner)
    {
        if (active is not { } help || !ReferenceEquals(help.owner, owner)) return false;
        help.Close();
        return true;
    }

    internal static bool CloseActive()
    {
        if (active is not { } help) return false;
        help.Close();
        return true;
    }

    internal static bool ContainsInput(DependencyObject? source, Window? owner = null) =>
        active is { } help && (owner is null || ReferenceEquals(help.owner, owner)) &&
        source is not null && PresentationSource.FromVisual(help.surface) is { } popupSurface &&
        ReferenceEquals(PresentationSource.FromDependencyObject(source), popupSurface);

    private void Open()
    {
        heading.Text = owner.TryFindResource("CanvasWindowHelpTitle") as string ?? "";
        var text = owner.TryFindResource("CanvasWindowHelpText") as string ?? "";
        reader.Text = text.Replace("[rename-key]", Shortcut("Selection.Rename"), StringComparison.Ordinal)
            .Replace("[group-key]", Shortcut("Edit.Group"), StringComparison.Ordinal)
            .Replace("[canvas-key]", Shortcut("Tool.Canvas"), StringComparison.Ordinal);
        AutomationProperties.SetName(reader, heading.Text);

        var point = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        var work = System.Windows.Forms.Screen.FromPoint(new((int)point.X, (int)point.Y)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(button);
        surface.Width = Math.Clamp(work.Width / dpi.DpiScaleX - 16, 1, 444);
        surface.MaxHeight = Math.Clamp(work.Height / dpi.DpiScaleY * .68, 1, 510);

        active = this;
        button.Tag = "HelpOpen";
        AutomationProperties.SetItemStatus(button, L.Get("Window.HelpExpanded"));
        owner.LocationChanged += OwnerChanged;
        owner.SizeChanged += OwnerResized;
        owner.Deactivated += OwnerChanged;
        owner.Closed += OwnerChanged;
        button.Unloaded += AnchorUnloaded;
        InputManager.Current.PreProcessInput += BeforeInput;
        try
        {
            popup.IsOpen = true;
            Trace("Open");
            if (!popup.IsOpen) StopWatching();
        }
        catch
        {
            StopWatching();
            throw;
        }
    }

    private static string Shortcut(string id) => EditorCommandCatalog.Hint(id) is { Length: > 0 } hint
        ? hint : L.Get("Shortcuts.Unbound");

    private CustomPopupPlacement[] Place(Size size, Size target, Point offset)
    {
        const double gap = 6;
        Point anchor = button.TranslatePoint(new Point(), owner);
        return
        [
            new(new Point(owner.ActualWidth - anchor.X + gap, -anchor.Y), PopupPrimaryAxis.Horizontal),
            new(new Point(-anchor.X - size.Width - gap, -anchor.Y), PopupPrimaryAxis.Horizontal),
            new(new Point(target.Width - size.Width, target.Height + gap), PopupPrimaryAxis.Vertical),
            new(new Point(target.Width - size.Width, -size.Height - gap), PopupPrimaryAxis.Vertical)
        ];
    }

    private void OwnerChanged(object? sender, EventArgs args) => Close();
    private void OwnerResized(object sender, SizeChangedEventArgs args) => Close();
    private void AnchorUnloaded(object sender, RoutedEventArgs args) => Close();

    private void BeforeInput(object sender, PreProcessInputEventArgs args)
    {
        switch (args.StagingItem.Input)
        {
            case MouseButtonEventArgs { RoutedEvent: var route, ButtonState: MouseButtonState.Pressed } mouse
                when route == Mouse.PreviewMouseDownEvent:
                Trace("Press", mouse.OriginalSource as DependencyObject ?? mouse.MouseDevice.Target as DependencyObject);
                if ((mouse.OriginalSource as DependencyObject ?? mouse.MouseDevice.Target as DependencyObject) is { } hit &&
                    !OverlayPopupWindow.BelongsTo(hit, button) && !OverlayPopupWindow.BelongsTo(hit, surface))
                    Close();
                break;
            case KeyboardFocusChangedEventArgs { RoutedEvent: var route, NewFocus: DependencyObject focus }
                when route == Keyboard.GotKeyboardFocusEvent:
                if (!OverlayPopupWindow.BelongsTo(focus, button) && !OverlayPopupWindow.BelongsTo(focus, surface)) Close();
                break;
            case KeyEventArgs { Handled: false, RoutedEvent: var route, Key: Key.Escape } key
                when route == Keyboard.PreviewKeyDownEvent:
                key.Handled = true;
                if (!AppInputPolicy.IsRepeat(key)) Close();
                break;
        }
    }

    private void Close()
    {
        StopWatching();
        popup.CloseWithoutReturningFocus();
    }

    private void StopWatching()
    {
        if (!ReferenceEquals(active, this)) return;
        Trace("Close");
        active = null;
        InputManager.Current.PreProcessInput -= BeforeInput;
        owner.LocationChanged -= OwnerChanged;
        owner.SizeChanged -= OwnerResized;
        owner.Deactivated -= OwnerChanged;
        owner.Closed -= OwnerChanged;
        button.Unloaded -= AnchorUnloaded;
        button.Tag = null;
        AutomationProperties.SetItemStatus(button, L.Get("Window.HelpCollapsed"));
    }
}
