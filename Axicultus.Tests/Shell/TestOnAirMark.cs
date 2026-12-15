using System;
using System.Runtime.CompilerServices;

namespace Axicultus.Wpf.Tests.Shell;

// The app's code under test takes the on-air mark under a name of this test run, never the real one (a089): a test run
// must not make the service preparation server refuse its work.
internal static class TestOnAirMark
{
    internal static readonly string Name = $@"Local\Axicultus.ShowOnAir.Test.{Environment.ProcessId}";

    [ModuleInitializer]
    internal static void Own() => Axicultus.Wpf.Shell.MainViewModel.OnAirMarkName = Name;
}
