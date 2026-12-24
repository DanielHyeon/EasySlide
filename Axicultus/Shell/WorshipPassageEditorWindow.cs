using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>Edits a passage row of the worship list as FrmEditBibleItem does: its one or two Bible versions.</summary>
public sealed class WorshipPassageEditorWindow : Window
{
    /// <param name="save">Saves the versions; returns null, or why it could not (the window then stays open).</param>
    public WorshipPassageEditorWindow(string title, IEnumerable<BibleVersion> versions, BibleVersion? region1, BibleVersion? region2,
        Func<BibleVersion, BibleVersion?, string?> save)
    {
        static string Text(string name) => UiText.Get(nameof(WorshipPassageEditorWindow), name);
        Title = Text("Title");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(16) };
        Content = root;

        T Add<T>(string label, T control) where T : Control
        {
            root.Children.Add(new TextBlock { Text = Text(label), Margin = new Thickness(0, 0, 0, 4) });
            control.Margin = new Thickness(0, 0, 0, 12);
            AutomationProperties.SetName(control, Text(label));
            root.Children.Add(control);
            return control;
        }

        static ComboBoxItem Choice(BibleVersion version)
            => new() { Content = $"{version.Name} - {version.Description}", Tag = version };
        static ComboBox Choices(IEnumerable<ComboBoxItem> items, BibleVersion? chosen)
        {
            var box = new ComboBox { ItemsSource = items.ToList() };
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, chosen));
            return box;
        }

        Add("ItemTitle", new TextBox { Text = title, IsReadOnly = true });
        var listed = versions.ToList();
        var first = Add("Version1", Choices(listed.Select(Choice), region1));
        var second = Add("Version2", Choices(listed.Select(Choice).Prepend(new ComboBoxItem { Content = Text("None") }), region2));

        var ok = new Button { Content = Text("Ok"), IsDefault = true, MinWidth = 76, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) =>
        {
            var problem = (first.SelectedItem as ComboBoxItem)?.Tag is BibleVersion version
                ? save(version, (second.SelectedItem as ComboBoxItem)?.Tag as BibleVersion) : Text("SelectVersion");
            if (problem is null) DialogResult = true;
            else MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(new Button { Content = Text("Cancel"), IsCancel = true, MinWidth = 76 });
        root.Children.Add(buttons);
    }
}
