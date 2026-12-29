using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace Axicultus.Wpf.Tests;

// No test starts a real drag (AppDragDrop). The mouse moves a test raises, or WPF makes for it, read the real button.
internal static class TestDragDrop
{
    [ModuleInitializer]
    internal static void StartNoRealDrag() => AppDragDrop.DoDragDrop = (_, _, _) => DragDropEffects.None;
}

public sealed class TestDragDropTests
{
    [Fact]
    public void ADragInATestRunIsNotARealOne() => StaHelper.RunOnSta(()
        => Assert.Equal(DragDropEffects.None, AppDragDrop.DoDragDrop(new Border(), "a124", DragDropEffects.Move)));

    // One that goes past AppDragDrop would be a real one in a test run too.
    [Fact]
    public void TheAppStartsEveryDragThroughAppDragDrop()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "Axicultus", "Shell"))) root = root.Parent;
        var past = new[] { "Axicultus", "Axicultus.Captions", "Axicultus.ScoreEditor" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root.FullName, project), "*.cs", SearchOption.AllDirectories))
            .Where(file => Path.GetFileName(file) != "AppDragDrop.cs" && Regex.IsMatch(File.ReadAllText(file), @"(?<!App)DragDrop\s*\.\s*DoDragDrop"));
        Assert.Empty(past);
    }
}
