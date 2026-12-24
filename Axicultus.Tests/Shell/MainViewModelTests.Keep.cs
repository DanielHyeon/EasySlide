using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Threading;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120: what the operator sets on the main window is there after a restart: each control's command or field is used on one
// view model, and a NEW view model with a NEW settings service from the same file shows it.
public partial class MainViewModelTests
{
    [Fact]
    public void EveryCommandOfTheDefaultFormat_IsThereAfterARestart() => StaHelper.RunOnSta(() =>
    {
        var shown = typeof(MainViewModel).GetProperties().Where(p => p.Name.StartsWith("Active", StringComparison.Ordinal) && p.GetIndexParameters().Length == 0).ToArray();
        object?[] Read(MainViewModel shell) => [.. shown.Select(p => p.GetValue(shell))];
        int kept = 0;
        foreach (var property in typeof(MainViewModel).GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType)
                     && Regex.IsMatch(p.Name, "^(Toggle|Cycle|Increase|Decrease|Apply|SetDefault)")))
        {
            var parameter = property.PropertyType.GetGenericArguments().FirstOrDefault();
            if (parameter is { IsEnum: false }) continue;
            // (one value of a list of choices, not the first two: those are often the default)
            object? argument = parameter is null ? null : Enum.GetValues(parameter).Cast<object>().Last();
            using var temp = TempSettingsFolder.Create();
            object?[] before, after;
            using (var first = CreateSut(settings: temp.CreateSettings(), seedSampleQueue: false))
            {
                before = Read(first);
                var command = (ICommand)property.GetValue(first)!;
                if (command.CanExecute(argument)) command.Execute(argument);
                after = Read(first);
            }
            if (before.SequenceEqual(after)) continue;
            using var again = CreateSut(settings: temp.CreateSettings(), seedSampleQueue: false);
            Read(again).Should().Equal(after, $"{property.Name}({argument}) was used");
            kept++;
        }
        kept.Should().BeGreaterThan(45);
    });

    [Fact]
    public void EveryFieldOfTheDefaultFormatAndTheView_IsThereAfterARestart() => StaHelper.RunOnSta(() =>
    {
        string[] others = ["PanelFontFamily", "PanelHeightPercent", "PreviewAreaShowNotations", "NextSlideRows", "IsSlidesRowOn",
            "IsLivePictureShown", "IsItemSettingsPanelShown", "ItemSettingsPanelWidth", "IsInspectorExpanded"];
        var fields = typeof(MainViewModel).GetProperties()
            .Where(p => p.SetMethod?.IsPublic == true && (p.Name.EndsWith("Input", StringComparison.Ordinal) && !p.Name.StartsWith("Selected", StringComparison.Ordinal) || others.Contains(p.Name))).ToArray();
        fields.Length.Should().BeGreaterThan(25);
        foreach (var field in fields)
        {
            using var temp = TempSettingsFolder.Create();
            object set;
            using (var first = CreateSut(settings: temp.CreateSettings(), seedSampleQueue: false))
            {
                object value = field.GetValue(first)!;
                field.SetValue(first, value switch
                {
                    bool on => !on,
                    int number => number + 1,
                    Enum choice => Enum.GetValues(field.PropertyType).Cast<object>().First(other => !other.Equals(choice)),
                    _ => "Arial",
                });
                set = field.GetValue(first)!;
                set.Should().NotBe(value, field.Name);
            }
            using var again = CreateSut(settings: temp.CreateSettings(), seedSampleQueue: false);
            field.GetValue(again).Should().Be(set, field.Name);
        }
    });

    [Fact]
    public void ASettingThatCannotBeSaved_IsToldOnTheStatusLine_AfterTheCommandsOwnWords() => StaHelper.RunOnSta(() =>
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        using var shell = CreateSut(settings: settings, seedSampleQueue: false);
        string? reason = null;
        settings.SaveFailed += message => reason = message;
        string file = Directory.GetFiles(temp.Root, "settings.json", SearchOption.AllDirectories).Single();
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) shell.ToggleLyricsBoldCommand.Execute(null);
        shell.StatusText = "Bold";
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        reason.Should().NotBeNullOrEmpty();
        shell.StatusText.Should().Contain(reason);
    });
}
