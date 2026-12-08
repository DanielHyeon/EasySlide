using System;
using Axicultus.Wpf.Library;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Library;

public sealed class SongEditorRetentionTests
{
    [Fact]
    public void EditorViewModelIsNotKeptByTheRootServiceProvider()
    {
        // SongEditorWindow is a transient resolved from the root provider at every edit. The root provider keeps
        // each IDisposable transient it makes until the app exits, so a disposable view model was never freed.
        typeof(IDisposable).IsAssignableFrom(typeof(SongEditorViewModel)).Should().BeFalse();
    }
}
