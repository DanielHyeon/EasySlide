using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Axicultus.Wpf.Theme;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a087: pictures of the main window's strips for a review on a one-screen PC (the harness shows the window only with two
// screens). Nothing is shown on screen: each strip is parsed from MainWindow.xaml with the window's resources (as the
// text-size tests do) and drawn off screen, in both themes. A strip that does not parse leaves a text file saying why.
// Run alone: AXI_A087_SHOTS=<folder> dotnet test --filter "FullyQualifiedName~MainWindowTextSizeTests.DrawTheStripsForReview"
public sealed partial class MainWindowTextSizeTests
{
    private sealed class ShotsFactAttribute : FactAttribute
    {
        public ShotsFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AXI_A087_SHOTS"))) Skip = "Set AXI_A087_SHOTS to a folder for the pictures.";
        }
    }

    [ShotsFact]
    public void DrawTheStripsForReview() => StaHelper.RunOnSta(() =>
    {
        var folder = Directory.CreateDirectory(Environment.GetEnvironmentVariable("AXI_A087_SHOTS")!).FullName;
        EnsureStyles();
        (string Name, Func<XElement, bool> Which, double Width)[] strips =
        [
            ("menu", e => e.Name.LocalName == "Menu" && Attr(e, "AutomationProperties.Name") == "주 메뉴", 900),
            ("toolbar", e => Attr(e, "Name") == "toolStripContainerMain", 1180), // (with its own background)
            ("toolbar-narrow", e => Attr(e, "Name") == "toolStripContainerMain", 780),
            ("item-tabs", e => e.Name.LocalName == "Border" && e.Elements().Any(c => Attr(c, "Name") == "ItemSettingsTabs"), 300),
        ];
        foreach (var theme in new[] { ColorTheme.Light, ColorTheme.Dark })
        {
            try
            {
                new ThemeService().ApplyTheme(theme);
                // (the tab strips' own content does not parse loose: the styles on stand-in tabs, the second chosen)
                var tabs = new[] { ("EsTabView.FrmMainSourceTabs", new[] { "폴더", "정보화면", "PowerPoint", "성경", "이미지", "기본" }), ("EsTabView.FrmMainBottom", ["예배 순서", "찬양집"]) }
                    .Select(strip =>
                    {
                        var control = new TabControl { Style = (Style)Application.Current.Resources[strip.Item1], Height = 80, SelectedIndex = 1 };
                        foreach (var header in strip.Item2) control.Items.Add(new TabItem { Header = header });
                        return (strip.Item1.Split('.')[1], (FrameworkElement)control);
                    });
                foreach (var (name, which, width) in strips.Select(s => (s.Name, (Func<FrameworkElement>)(() => ParseWithWindowResources(s.Which)), s.Width))
                    .Concat(tabs.Select(t => (t.Item1, (Func<FrameworkElement>)(() => t.Item2), 300d))))
                {
                    string file = Path.Combine(folder, $"{name}-{theme}".ToLowerInvariant());
                    try
                    {
                        var host = which();
                        host.SetResourceReference(System.Windows.Documents.TextElement.FontSizeProperty, "Type.Body.FontSize");
                        host.Measure(new Size(width, 400));
                        var size = new Size(width, Math.Clamp(host.DesiredSize.Height, 24, 400));
                        Layout(host, size);
                        var page = new System.Windows.Shapes.Rectangle { Width = size.Width, Height = size.Height };
                        page.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Brush.Surface.Page");
                        Layout(page, size);
                        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(page);
                        bitmap.Render(host);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var stream = File.Create(file + ".png");
                        encoder.Save(stream);
                    }
                    catch (Exception e)
                    {
                        File.WriteAllText(file + ".txt", e.ToString());
                    }
                }
            }
            finally
            {
                new ThemeService().ApplyTheme(ColorTheme.Light);
            }
        }
    });
}
