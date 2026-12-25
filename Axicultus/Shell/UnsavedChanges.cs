using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;

namespace Axicultus.Wpf.Shell;

/// <summary>The question of FrmEditItem and FrmInfoScreen when an editor closes with an edit that is not on disk.</summary>
internal static class UnsavedChanges
{
    // A window that was never shown holds nothing of the operator.
    internal static async void AskBeforeClose(Window window, CancelEventArgs e, Func<bool> hasChanges, string prompt, Func<Task> save)
    {
        if (!window.IsLoaded) return;
        await DecideAsync(e, hasChanges,
            () => MessageBox.Show(window, prompt, window.Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question),
            save, () => { if (window.IsLoaded) window.Close(); }).ConfigureAwait(true);
    }

    internal static async Task DecideAsync(CancelEventArgs e, Func<bool> hasChanges, Func<MessageBoxResult> ask, Func<Task> save, Action close)
    {
        if (e.Cancel || !hasChanges()) return;
        var answer = ask();
        if (answer == MessageBoxResult.No) return;
        e.Cancel = true;
        if (answer != MessageBoxResult.Yes) return;
        // A window cannot close inside its own Closing event: this one is cancelled first.
        await Task.Yield();
        await save().ConfigureAwait(true);
        // A save that failed leaves the window open with the reason and the edit.
        if (!hasChanges()) close();
    }
}
