using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Axicultus.Wpf.Tests.Accessibility;
using Axicultus.Wpf.Theme;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Theme;

/// <summary>
/// a061: one compact type and control scale for both apps (body 11, secondary 10, header 12, dialog title 14, controls 26,
/// primary button 28, list row 22, toolbar icon 20, menu icon 16, Segoe UI). The interface size multiplies it.
/// </summary>
[Collection("WPF Application")]
public class CompactScaleTests
{
    public static IEnumerable<object[]> Scale =>
    [
        ["Type.Body.FontSize", 11.0],
        ["Type.Button.FontSize", 11.0],
        ["Type.Caption.FontSize", 10.0],
        ["Type.Title3.FontSize", 12.0],
        ["Type.Title2.FontSize", 13.0],
        ["Type.Title1.FontSize", 14.0],
        ["Type.BodyLarge.FontSize", 12.0],
        ["Type.ButtonLarge.FontSize", 12.0],
        ["Spacing.TargetMin", 24.0],
        ["Spacing.ButtonHeight.Sm", 24.0],
        ["Spacing.ButtonHeight.Md", 26.0],
        ["Spacing.ButtonHeight.Lg", 28.0],
        ["Spacing.RowHeight", 22.0],
        ["Spacing.Icon.Toolbar", 20.0],
        ["Spacing.Icon.Menu", 16.0],
    ];

    [Theory]
    [MemberData(nameof(Scale))]
    public void TheTokenFilesHoldTheCompactScale(string key, double value)
    {
        var tokens = new ResourceDictionary();
        foreach (var file in new[] { "Typography", "Spacing" })
            tokens.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Axicultus;component/Theme/Tokens/{file}.xaml", UriKind.Absolute) });

        tokens[key].Should().Be(value);
    }

    [Theory]
    [MemberData(nameof(Scale))]
    public void StandardSize_AppliesTheCompactScale(string key, double value)
    {
        new ThemeService().ApplyInterfaceSize(InterfaceSize.Standard);

        Application.Current.Resources[key].Should().Be(value);
    }

    [Theory]
    [InlineData(InterfaceSize.Large, 1.2)]
    [InlineData(InterfaceSize.Senior, 1.4)]
    public void LargerSizes_MultiplyTheCompactScale(InterfaceSize size, double factor)
    {
        try
        {
            new ThemeService().ApplyInterfaceSize(size);
            foreach (var row in Scale)
                ((double)Application.Current.Resources[(string)row[0]]).Should().BeApproximately((double)row[1] * factor, 1e-9, (string)row[0]);
        }
        finally
        {
            new ThemeService().ApplyInterfaceSize(InterfaceSize.Standard); // the shared Application keeps Standard for the other tests
        }
    }

    [Fact]
    public void DialogSpacingAndInputPadding_AreCompact()
    {
        var resources = Application.Current.Resources;

        resources["Thickness.Xl"].Should().Be(new Thickness(16));
        resources["Thickness.Md"].Should().Be(new Thickness(12)); // dialog margin
        resources["Thickness.Sm"].Should().Be(new Thickness(8)); // gap between controls
        resources["Thickness.Input.Default"].Should().Be(new Thickness(8, 4, 8, 4));
    }

    [Fact]
    public void ThePrimaryFont_IsSegoeUiWithMalgunGothicForKorean()
    {
        var family = (FontFamily)Application.Current.Resources["Font.Primary"];

        family.Source.Should().StartWith("Segoe UI,").And.Contain("Malgun Gothic");
    }

    // Operator output screens keep the operator's sizes; developer windows are not the app's.
    private static readonly string[] OutputScreens =
    [
        "Axicultus/OutputWindow.xaml", "Axicultus/Controls/OutputScene.xaml", "Axicultus/PreviewWindow.xaml", "Axicultus.Captions/CameraCaptionView.xaml",
    ];

    // Sizes that stand for something other than the operator's text: the interface size choices show their own size, the
    // caption console's previews show the camera screen (1920x1080) scaled down.
    private static readonly string[] AllowedLiterals =
    [
        "Axicultus/SettingsWindow.xaml: FontSize=\"10\"", "Axicultus/SettingsWindow.xaml: FontSize=\"11\"",
        "Axicultus/SettingsWindow.xaml: FontSize=\"13.2\"", "Axicultus/SettingsWindow.xaml: FontSize=\"15.4\"",
        "Axicultus.Captions/CaptionConsole.xaml: FontSize=\"56\"", "Axicultus.Captions/CaptionConsole.xaml: FontSize=\"60\"",
    ];

    [Fact]
    public void OperatorXaml_SetsNoFontSizeOfItsOwn()
    {
        var root = XamlAccessibilityScanner.FindRepoRoot();
        var offenders = new[] { "Axicultus", "Axicultus.Captions", "Axicultus.Atem" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.xaml", SearchOption.AllDirectories))
            .Select(path => (Path: Path.GetRelativePath(root, path).Replace('\\', '/'), Text: File.ReadAllText(path)))
            .Where(file => !file.Path.Contains("/bin/") && !file.Path.Contains("/obj/") && !file.Path.Contains("/Demo/") && !file.Path.Contains("/Poc/")
                && !OutputScreens.Contains(file.Path))
            .SelectMany(file => Regex.Matches(file.Text, @"FontSize=""[0-9.]+""|Property=""(?:TextElement\.)?FontSize""\s+Value=""[0-9.]+""")
                .Select(match => $"{file.Path}: {Regex.Replace(match.Value, @"\s+", " ")}"))
            .Where(found => !AllowedLiterals.Contains(found))
            .ToList();

        offenders.Should().BeEmpty("operator windows take their text size from the Type.* tokens (a061), so the interface size scales them");
    }

    // App.xaml's own resources (WPF-UI theme, tokens, control styles and the implicit styles), read as a loose dictionary:
    // the shared test application only holds the tokens.
    private static ResourceDictionary AppResources()
    {
        var app = File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", "App.xaml"));
        var body = Regex.Match(app, @"<Application\.Resources>\s*(.*)\s*</Application\.Resources>", RegexOptions.Singleline).Groups[1].Value;
        body = Regex.Replace(body, @"Source=""(?!pack:)([^""]+)""", "Source=\"pack://application:,,,/Axicultus;component/$1\"");
        var declarations = string.Join(" ", Regex.Matches(app, @"xmlns(?::\w+)?=""[^""]+""").Select(match => match.Value));
        return (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(new Regex("^<ResourceDictionary>").Replace(body, $"<ResourceDictionary {declarations}>", 1));
    }

    [Fact]
    public void CheckBoxesAndRadios_HaveTheCompactBoxAndTheThemeLook() => StaHelper.RunOnSta(() =>
    {
        var radio = new System.Windows.Controls.RadioButton { Content = "r", IsChecked = true };
        var check = new System.Windows.Controls.CheckBox { Content = "c", IsChecked = true };
        var panel = new System.Windows.Controls.StackPanel { Children = { radio, check } };
        panel.Resources.MergedDictionaries.Add(AppResources());
        panel.Measure(new Size(400, 400));
        panel.Arrange(new Rect(0, 0, 400, 400));

        var ring = (System.Windows.Shapes.Ellipse)radio.Template.FindName("CheckOuterEllipse", radio);
        ring.ActualWidth.Should().Be(16);
        ring.Opacity.Should().Be(1, "a chosen radio shows its accent ring");
        ((SolidColorBrush)ring.Fill).Color.Should().Be(((SolidColorBrush)panel.FindResource("RadioButtonOuterEllipseCheckedStroke")).Color,
            "the ring takes the theme's accent");
        var box = (System.Windows.Controls.Border)check.Template.FindName("ControlBorderIconPresenter", check);
        box.ActualWidth.Should().Be(16);
        check.MinHeight.Should().Be(24);
        radio.MinHeight.Should().Be(24);
        check.MinWidth.Should().Be(0, "WPF UI's 120 DIP least width pushes short labels apart");
        radio.MinWidth.Should().Be(0);
    });

    // In the compiled App.xaml an implicit style's BasedOn="{StaticResource {x:Type X}}" finds the style itself while it loads
    // and ends up based on nothing (seen in the running app: the radio lost WPF UI's accent and grids lost WPF UI's look).
    // WPF UI names each default style, so the app's styles are based on those names.
    [Fact]
    public void AppStyles_AreBasedOnWpfUiNamedStyles()
    {
        var app = File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", "App.xaml"));

        Regex.Matches(app, @"BasedOn=""\{StaticResource \{x:Type").Should().BeEmpty();
        Regex.Matches(app, @"BasedOn=""\{StaticResource Default\w+Style\}""").Should().HaveCount(6);
    }

    // The scrolling forms and lists of the popups: the WPF-UI scroll bar is drawn over the content, so each keeps a gutter.
    private static readonly string[] ScrollingPopups =
    [
        "Axicultus.Captions/CaptionSettingsWindow.xaml", "Axicultus/Library/SongEditorWindow.xaml",
        "Axicultus/Library/PraiseBookIndexWindow.xaml", "Axicultus/Composites/SongSearchQueryPanel.xaml",
        "Axicultus/Library/FolderEditorWindow.xaml", "Axicultus/Shell/NoticeScreenWindow.xaml",
        "Axicultus/Support/AboutWindow.xaml", "Axicultus/Support/HelpWindow.xaml",
    ];

    [Fact]
    public void ScrollingPopups_KeepAGutterForTheScrollBar()
    {
        Application.Current.Resources["Thickness.ScrollGutter"].Should().Be(new Thickness(0, 0, 16, 0));
        var root = XamlAccessibilityScanner.FindRepoRoot();
        foreach (var file in ScrollingPopups)
        {
            var scrollViewer = Regex.Match(File.ReadAllText(Path.Combine(root, file)), @"<ScrollViewer\b[^>]*>").Value;
            scrollViewer.Should().Contain("Padding=\"{DynamicResource Thickness.ScrollGutter}\"", file);
        }
    }
}
