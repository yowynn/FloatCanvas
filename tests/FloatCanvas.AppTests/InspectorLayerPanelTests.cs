using System.Reflection;
using System.Text.Json;
using FloatCanvas.App;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;
using Wpf = System.Windows;
using Controls = System.Windows.Controls;
using Primitives = System.Windows.Controls.Primitives;
using Peers = System.Windows.Automation.Peers;

/// <summary>The property draft survives work in the independent layer window.</summary>
internal static class InspectorLayerPanelTests
{
    internal static void Run(Action<string, bool> check)
    {
        string preference = L.Preference;
        try
        {
            foreach (string language in new[] { "zh-CN", "en" })
            {
                L.Initialize(language);
                var session = new EditorSession();
                session.Add(new() { Kind = ElementKind.Text, Text = "Original", Width = 120, Height = 40 });
                Guid selected = session.Document.Elements.Single().Id;
                var inspector = new InspectorWindow(() => session); inspector.PrepareForShow();
                var layerWindow = new LayersWindow(() => session);
                layerWindow.PrepareForShow();
                var fields = (Dictionary<string, Controls.TextBox>)Field(inspector, "fields");
                var layers = (Controls.ListBox)Field(layerWindow, "layers");
                fields["Text"].Text = "Unsubmitted\n保留草稿";
                string before = JsonSerializer.Serialize(session.Document); int undo = session.UndoCount;
                check(language + " properties and layers are independent custom-chrome windows", !Descendants(inspector).OfType<Controls.ListBox>().Any() &&
                    Descendants(layerWindow).Contains(layers) && inspector.WindowStyle == Wpf.WindowStyle.None && layerWindow.WindowStyle == Wpf.WindowStyle.None);
                var row = layerWindow.Container(selected)!;
                var presenter = LayerTreeRowPresenter.Find(row)!;
                var toggles = new[] { presenter.VisibleButton, presenter.LockedButton };
                check(language + " layer row uses two accessible icon toggles and a drag handle", toggles.Length == 2 &&
                    toggles.All(toggle => Peers.FrameworkElementAutomationPeer.CreatePeerForElement(toggle).GetPattern(Peers.PatternInterface.Toggle) is not null) &&
                    presenter.Children.OfType<Primitives.Thumb>().Count() == 1 && !presenter.Children.OfType<Controls.CheckBox>().Any());
                check(language + " layer commands live in the row context menu with shortcuts", row.ContextMenu.Items.OfType<Controls.MenuItem>().Count() >= 7 &&
                    row.ContextMenu.Items.OfType<Controls.MenuItem>().All(item => item.Icon is not null) &&
                    row.ContextMenu.Items.OfType<Controls.MenuItem>().Any(item => item.InputGestureText == "Ctrl+G"));
                layerWindow.ApplyTemplate();
                var help = (Controls.Button)layerWindow.Template.FindName("Help", layerWindow);
                check(language + " layer help belongs to the shared header without an embedded body button", help.Visibility == Wpf.Visibility.Visible &&
                    Wpf.Automation.AutomationProperties.GetName(help) == L.Get("Layers.Help") &&
                    layerWindow.Resources["CanvasWindowHelpText"] is string text && text == L.Get("Layers.TreeHelp") && layerWindow.Icon is not null);
                inspector.CompletePendingEdit();
                layers.SelectedItems.Clear(); inspector.PrepareForShow();
                check(language + " independent layer selection collapses the empty property list", ((Controls.StackPanel)Field(inspector, "propertyPanel")).Visibility == Wpf.Visibility.Collapsed && session.Selection.Count == 0 && session.Document.Elements.Single().Text == "Unsubmitted\n保留草稿");
                session.SetSelection([selected]); inspector.PrepareForShow(); layerWindow.PrepareForShow();
                check(language + " layer refresh changes no document content or history", JsonSerializer.Serialize(session.Document) == before && session.UndoCount == undo + 1 &&
                    fields["Text"].Text == "Unsubmitted\n保留草稿");
                check(language + " split panel tests create no native windows", new System.Windows.Interop.WindowInteropHelper(inspector).Handle == 0 &&
                    new System.Windows.Interop.WindowInteropHelper(layerWindow).Handle == 0 && !inspector.IsVisible && !layerWindow.IsVisible);
            }
        }
        finally { L.Initialize(preference); }
    }

    internal static void RunHeaderActions(Action<string, bool> check)
    {
        _ = Wpf.Application.Current ?? new Wpf.Application { ShutdownMode = Wpf.ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply("light");
        foreach (string language in new[] { "zh-CN", "en" })
        {
            L.Initialize(language);
            var session = new EditorSession();
            var element = new CanvasElement { Kind = ElementKind.Rectangle, Width = 80, Height = 60 };
            session.Add(element);
            var inspector = new InspectorWindow(() => session);
            CheckHeaderActions(inspector, session, element.Id, language, check);
            inspector.Close();
        }
    }

    private static void CheckHeaderActions(InspectorWindow inspector, EditorSession session, Guid first, string language, Action<string, bool> check)
    {
        var second = new CanvasElement { Kind = ElementKind.Rectangle, Width = 20, Height = 20 };
        session.Add(second);
        session.SetNodeVisible(second.Id, false);
        session.SetNodeLocked(second.Id, true);
        session.SetSelection([first, second.Id]);
        inspector.PrepareForShow();
        var actions = (Controls.StackPanel)inspector.Resources["CanvasWindowActions"];
        var visibility = (Controls.Button)actions.Children[0];
        var locking = (Controls.Button)actions.Children[1];
        var more = (Controls.Button)actions.Children[2];
        var menu = more.ContextMenu.Items.OfType<Controls.MenuItem>().ToArray();
        check(language + " mixed header actions name their next action and expose explicit alternatives",
            Wpf.Automation.AutomationProperties.GetName(visibility) == L.Get("Layers.ShowSelected") &&
            Wpf.Automation.AutomationProperties.GetName(locking) == L.Get("Layers.UnlockSelected") &&
            new[] { "Layers.ShowSelected", "Layers.HideSelected", "Layers.LockSelected", "Layers.UnlockSelected", "Layers.Group", "Layers.Ungroup",
                "Layers.Rename", "Inspector.Duplicate", "Inspector.LocateLayers" }.All(key => menu.Any(item => Equals(item.Header, L.Get(key)))));
        int undo = session.UndoCount;
        visibility.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Button.ClickEvent));
        locking.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Button.ClickEvent));
        check(language + " mixed header actions show and unlock the selection with one undo each",
            session.Document.Elements.All(element => element.Visible && !element.Locked) && session.Selection.SetEquals([first, second.Id]) &&
            session.UndoCount == undo + 2);
        inspector.PrepareForShow();
        visibility.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Button.ClickEvent));
        locking.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Button.ClickEvent));
        check(language + " uniform header actions hide and lock without losing the selection",
            session.Document.Elements.All(element => !element.Visible && element.Locked) && session.Selection.SetEquals([first, second.Id]));
        session.Undo(); session.Undo();
        Guid group = session.GroupSelection()!.Value;
        session.SetNodeLocked(group, true);
        session.SetSelection([first]);
        inspector.PrepareForShow();
        check(language + " an inherited lock disables the action and identifies its group",
            !locking.IsEnabled && locking.ToolTip?.ToString()?.Contains(SceneGraph.Read(session.Document).FindGroup(group)!.Name) == true);
        session.SetSelection([group]);
        inspector.PrepareForShow();
        locking.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Button.ClickEvent));
        check(language + " selecting a group changes its own flag while preserving its children and selection",
            !SceneGraph.Read(session.Document).FindGroup(group)!.Locked && session.Document.Elements.All(element => !element.Locked && element.Visible) &&
            session.Selection.SetEquals([group]));
    }
    private static object Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static IEnumerable<Wpf.DependencyObject> Descendants(Wpf.DependencyObject parent)
    {
        foreach (var child in Wpf.LogicalTreeHelper.GetChildren(parent).OfType<Wpf.DependencyObject>())
        { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
}
