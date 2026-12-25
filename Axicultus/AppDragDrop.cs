using System;
using System.Windows;

namespace Axicultus.Wpf;

/// <summary>
/// Every drag the app starts. A test run replaces it: a real drag started on a test's thread while the user holds the
/// mouse button never ends, and Windows refuses drag and drop to every program meanwhile.
/// </summary>
internal static class AppDragDrop
{
    internal static Func<DependencyObject, object, DragDropEffects, DragDropEffects> DoDragDrop = DragDrop.DoDragDrop;
}
