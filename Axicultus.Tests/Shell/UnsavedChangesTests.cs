using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

public class UnsavedChangesTests
{
    [Theory]
    [InlineData(false, MessageBoxResult.Yes, true, false, 0, 0)]    // nothing to lose: no question
    [InlineData(true, MessageBoxResult.No, true, false, 0, 0)]
    [InlineData(true, MessageBoxResult.Cancel, true, true, 0, 0)]
    [InlineData(true, MessageBoxResult.None, true, true, 0, 0)]
    [InlineData(true, MessageBoxResult.Yes, true, true, 1, 1)]      // closes itself after the save
    [InlineData(true, MessageBoxResult.Yes, false, true, 1, 0)]     // a failed save keeps the window and the edit
    public async Task Closing_AsksOnlyForAnUnsavedEdit(bool changed, MessageBoxResult answer, bool saveWorks, bool cancelled, int saves, int closes)
    {
        int asked = 0, saved = 0, closed = 0;
        bool dirty = changed;
        var e = new CancelEventArgs();

        await UnsavedChanges.DecideAsync(e, () => dirty, () => { asked++; return answer; },
            () => { saved++; dirty = !saveWorks; return Task.CompletedTask; }, () => closed++);

        asked.Should().Be(changed ? 1 : 0);
        (e.Cancel, saved, closed).Should().Be((cancelled, saves, closes));
    }

    [Fact]
    public async Task ACloseThatIsCancelledAlready_AsksNothing()
    {
        int asked = 0, saved = 0;
        await UnsavedChanges.DecideAsync(new CancelEventArgs(cancel: true), () => true, () => { asked++; return MessageBoxResult.Yes; },
            () => { saved++; return Task.CompletedTask; }, () => { });
        (asked, saved).Should().Be((0, 0));
    }
}
