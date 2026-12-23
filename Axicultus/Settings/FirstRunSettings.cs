using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Settings;

/// <summary>
/// What the first start does to the settings, done without a window (a113). The Setup runs
/// <c>Axicultus.exe --init-settings</c> after it installed the app on a PC that has no settings of it yet: the working
/// folder is then decided at the install and not at the operator's first start, so the Setup's recipes go into the
/// folder the app will use and the preparation server can serve the app before it was started.
/// For a test run: <c>--profile-root &lt;folder&gt;</c> in place of %APPDATA%, <c>--no-registry</c>.
/// </summary>
internal static class FirstRunSettings
{
    internal const string Switch = "--init-settings";

    internal static bool Requested(string[] args) => args.Length > 0 && args[0] == Switch;

    /// <summary>The process exit code: 0 the settings file is there, 1 it is not (the first start tries again), 2 an
    /// argument is not known.</summary>
    internal static async Task<int> RunAsync(string[] args, string appData)
    {
        bool registry = true;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--no-registry") registry = false;
            else if (args[i] == "--profile-root" && i + 1 < args.Length) appData = args[++i];
            else return 2;
        }

        return await ImportAsync(appData, registry).ConfigureAwait(false) ? 0 : 1;
    }

    /// <summary>The steps of App.OnStartup that make the settings file: an earlier WPF profile is copied, else the
    /// WinForms settings are imported, else the defaults are saved. False, and nothing saved, wherever the app itself
    /// would try again on its next start (an earlier file that could not be copied or read, an import that failed):
    /// a file saved now would end those tries. False too where the WinForms working folder is not there now (a drive
    /// that is not attached while the Setup runs): the file would fix the app on its default folder before the
    /// operator has started it once.</summary>
    internal static async Task<bool> ImportAsync(string appData, bool registry)
    {
        bool copied = WpfProfileUpgrade.TryImport(appData, _ => { });
        if (!copied && WpfProfileUpgrade.EarlierSettingsPending(appData)) return false;

        string root = ProductStorage.WpfProfileDirectory(appData);
        var options = SettingsServiceOptions.CreateDefault() with
        {
            SettingsFilePath = Path.Combine(root, "settings.json"),
            BackupRoot = Path.Combine(root, "Backups"),
        };
        if (File.Exists(options.SettingsFilePath)) return true;

        var settings = new SettingsService(options);
        string winForms = Path.Combine(ProductStorage.WinFormsProfileDirectory(appData), "settings.json");
        bool failed = false;
        var imported = await LegacySettingsBootstrap.ImportOnFirstRunAsync(
            settings,
            options.SettingsFilePath,
            () =>
            {
                if (!registry && !File.Exists(winForms)) return null;
                var source = LegacySettingsBootstrap.OpenDefaultSource(appData);
                failed |= source is null && File.Exists(winForms);
                return source;
            },
            _ => failed = true).ConfigureAwait(false);
        if (failed || imported is { Succeeded: false }) return false;
        if (imported is not null && imported.Issues.Any(issue => issue.Key == AxicultusSettingKeys.WorkingFolder.Id))
        {
            File.Delete(options.SettingsFilePath);
            return false;
        }

        // Nothing earlier to take over: the defaults are saved, so the folder read now stays the one the app uses.
        if (!File.Exists(options.SettingsFilePath)) settings.SetValues(new Dictionary<string, object>());
        return File.Exists(options.SettingsFilePath);
    }
}
