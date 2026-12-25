using System;
using System.Windows;
using System.Windows.Controls;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

public sealed class WorshipTextItemEditorWindow : Window
{
    private readonly TextBox _titleBox;
    private readonly TextBox _bodyBox;
    private (string Title, string Text) _kept; // the words that a row has

    /// <summary>Asked when the window closes with typed words that no row has; true closes it.</summary>
    internal Func<bool> ConfirmDiscard { get; set; }

    /// <param name="save">Saves the title and the text; returns null, or why it could not (the window then stays open with the words).</param>
    /// <param name="titleIsFixed">The title is shown only (a text file row is named by its file).</param>
    public WorshipTextItemEditorWindow(string title, string text, Func<string, string, string?> save, bool titleIsFixed = false)
    {
        Title = UiText.Get(nameof(WorshipTextItemEditorWindow), "Title");
        Width = 560;
        Height = 430;
        MinWidth = 420;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid
        {
            Margin = new Thickness(16),
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var titleLabel = new TextBlock
        {
            Text = UiText.Get(nameof(WorshipTextItemEditorWindow), "ItemTitle"),
            Margin = new Thickness(0, 0, 0, 4),
        };
        Grid.SetRow(titleLabel, 0);
        root.Children.Add(titleLabel);

        _titleBox = new TextBox
        {
            Text = title,
            IsReadOnly = titleIsFixed,
            Margin = new Thickness(0, 0, 0, 12),
        };
        Grid.SetRow(_titleBox, 1);
        root.Children.Add(_titleBox);

        var bodyLabel = new TextBlock
        {
            Text = UiText.Get(nameof(WorshipTextItemEditorWindow), "ItemText"),
            Margin = new Thickness(0, 0, 0, 4),
        };
        Grid.SetRow(bodyLabel, 2);
        root.Children.Add(bodyLabel);

        _bodyBox = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            AcceptsTab = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(_bodyBox, 3);
        root.Children.Add(_bodyBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var ok = new Button
        {
            Content = UiText.Get(nameof(WorshipTextItemEditorWindow), "Ok"),
            IsDefault = true,
            MinWidth = 76,
            Margin = new Thickness(0, 0, 8, 0),
        };
        ok.Click += (_, _) =>
        {
            if (save(ItemTitle, ItemText) is { } problem)
            {
                MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _kept = (ItemTitle, ItemText);
            DialogResult = true;
        };
        buttons.Children.Add(ok);

        var cancel = new Button
        {
            Content = UiText.Get(nameof(WorshipTextItemEditorWindow), "Cancel"),
            IsCancel = true,
            MinWidth = 76,
        };
        buttons.Children.Add(cancel);

        Grid.SetRow(buttons, 4);
        root.Children.Add(buttons);

        Content = root;
        _kept = (ItemTitle, ItemText);
        ConfirmDiscard = () => MessageBox.Show(this, UiText.Get(nameof(WorshipTextItemEditorWindow), "DiscardPrompt"), Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && _kept != (ItemTitle, ItemText)) e.Cancel = !ConfirmDiscard();
    }

    public string ItemTitle => _titleBox.Text;

    public string ItemText => _bodyBox.Text;
}
