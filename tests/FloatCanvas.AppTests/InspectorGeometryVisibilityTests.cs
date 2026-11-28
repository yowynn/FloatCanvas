using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using FloatCanvas.App;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

internal static class InspectorGeometryVisibilityTests
{
    internal static void Run(Action<string, bool> check)
    {
        _ = Application.Current ?? new Application();
        var session = new EditorSession();
        var inspector = new InspectorWindow(() => session);
        var panel = (StackPanel)typeof(InspectorWindow).GetField("propertyPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inspector)!;
        var nodePanel = (NodeTransformPanel)typeof(InspectorWindow).GetField("nodeTransforms", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inspector)!;
        var singleFlip = FlipRow(panel);
        var multiFlip = FlipRow(nodePanel);
        var containers = (Dictionary<string, FrameworkElement>)typeof(InspectorWindow)
            .GetField("fieldContainers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inspector)!;
        check("flip ends the position and size section just before placement", panel.Children.IndexOf(singleFlip) + 1 ==
            panel.Children.IndexOf(containers["Placement"]) && panel.Children.IndexOf(singleFlip) == panel.Children.IndexOf(containers["Angle"]) + 1);
        foreach (var row in new[] { singleFlip, multiFlip })
        {
            foreach (bool horizontal in new[] { true, false })
            {
                string key = horizontal ? "GroupTransform.FlipHorizontal" : "GroupTransform.FlipVertical";
                var content = (DockPanel)AxisButton(row, key).Content;
                var icon = (Canvas)content.Children.OfType<Viewbox>().Single().Child;
                var path = icon.Children.OfType<System.Windows.Shapes.Path>().Single();
                string expected = horizontal ? CommandGlyphs.FlipHorizontal : CommandGlyphs.FlipVertical;
                check("flip button displays its matching mirror icon and label", path.Data.ToString() ==
                    System.Windows.Media.Geometry.Parse(expected).ToString() && content.Children.OfType<TextBlock>().Single().Text == L.Get(key));
            }
        }
        foreach (var kind in new[] { ElementKind.Rectangle, ElementKind.Text, ElementKind.Ellipse })
        {
            session.Add(new() { Kind = kind, Width = 120, Height = 80 });
            session.Add(new() { Kind = kind, Width = 80, Height = 60 });
            session.SetSelection(session.Document.Elements.TakeLast(2).Select(element => element.Id));
            inspector.PrepareForShow();
            var labels = new[] { "Property.Position", "Property.Size" }.Select(L.Get).ToHashSet();
            var rows = panel.Children.OfType<Grid>().Where(row => row.Children.OfType<TextBlock>().Any(label => labels.Contains(label.Text))).ToArray();
            check($"{kind}: duplicate position and size rows collapse with their controls", rows.Length == 2 && rows.All(row => row.Visibility == Visibility.Collapsed));
            var heading = panel.Children.OfType<Border>().Single(border => border.Child is TextBlock text && text.Text == L.Get("Inspector.GeometrySection"));
            check($"{kind}: empty geometry section heading collapses", heading.Visibility == Visibility.Collapsed);
            check($"{kind}: one flip row for multiple layers", singleFlip.Visibility == Visibility.Collapsed && multiFlip.IsEnabled);
            var vertical = AxisButton(multiFlip, "GroupTransform.FlipVertical");
            vertical.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, vertical));
            check($"{kind}: vertical flip button reflects both selected layers", session.SelectedElements().All(item => item.Transform.M22 == -1));
            session.Undo();
            session.SetSelection([session.Document.Elements.Last().Id]);
            inspector.PrepareForShow();
            check($"{kind}: single selection restores geometry controls and heading", rows.All(row => row.Visibility == Visibility.Visible) && heading.Visibility == Visibility.Visible);
            var horizontal = AxisButton(singleFlip, "GroupTransform.FlipHorizontal");
            horizontal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, horizontal));
            check($"{kind}: single-layer horizontal flip reflects geometry", singleFlip.Visibility == Visibility.Visible &&
                session.SelectedElements().Single().Transform.M11 == -1);
        }

        static Grid FlipRow(Panel parent) => parent.Children.OfType<Grid>().Single(grid =>
            grid.Children.OfType<TextBlock>().Any(label => label.Text == L.Get("GroupTransform.Flip")));
        static Button AxisButton(Grid row, string key) => row.Children.OfType<Panel>().Single().Children
            .OfType<Button>().Single(button => AutomationProperties.GetName(button) == L.Get(key));
    }
}
