using System;
using System.IO;
using System.Text;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// The section jump (legacy FrmMain Preview verse buttons 1~9, c, b): a073 removed the preview column and its buttons (the
/// next strip's verse marks pick a section now); the keys on the preview lyrics stay.
/// </summary>
public class LyricsSectionJumpUiTests
{
    private static string Xaml => File.ReadAllText(
        Path.Combine(FindRepositoryRoot(), "Axicultus", "MainWindow.xaml"),
        Encoding.UTF8);

    [Fact]
    public void Preview_VerseButtonsWentWithTheColumn_TheKeysStay()
    {
        var xaml = Xaml;
        xaml.Should().NotContain("x:Name=\"PreviewBtnVerse1\"", "a073: no preview column");
        xaml.Should().NotContain("x:Name=\"SectionJumpBar\"");
        File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Axicultus", "MainWindow.xaml.cs"), Encoding.UTF8)
            .Should().Contain("TryExecuteVerseJumpKey(key, modifiers, _viewModel.JumpToLyricsSectionCommand)", "the verse keys still jump");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Axicultus.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to find repository root.");
    }
}
