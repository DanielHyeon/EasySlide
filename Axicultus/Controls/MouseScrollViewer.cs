using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Axicultus.Wpf.Controls;

/// <summary>a140: a scroll area for the mouse: the arrow and Page keys stay the show's and the preview's.</summary>
public sealed class MouseScrollViewer : ScrollViewer
{
    public MouseScrollViewer()
    {
        Focusable = false;
        // (the two keys that every scroll area turns into commands)
        foreach (var key in new[] { Key.PageUp, Key.PageDown }) InputBindings.Add(new KeyBinding(ApplicationCommands.NotACommand, key, ModifierKeys.None));
        SetResourceReference(StyleProperty, typeof(ScrollViewer)); // (the app's own style: it is looked up by the exact type)
    }

    /// <summary>What the page is about: another one opens at its top.</summary>
    public string? Page { get => (string?)GetValue(PageProperty); set => SetValue(PageProperty, value); }
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(nameof(Page), typeof(string), typeof(MouseScrollViewer),
        new PropertyMetadata(null, (area, _) => ((MouseScrollViewer)area).ScrollToTop()));

    protected override void OnKeyDown(KeyEventArgs e) { }
}
