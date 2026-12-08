using System;
using System.Collections.Generic;

namespace Axicultus.Wpf.Shell;

public sealed record CommandTelemetryEntry(
    DateTimeOffset Timestamp,
    string CommandName,
    bool Succeeded,
    string Detail);

public interface ICommandTelemetry
{
    IReadOnlyList<CommandTelemetryEntry> Entries { get; }

    void Record(string commandName, bool succeeded, string detail = "");
}

public sealed class InMemoryCommandTelemetry : ICommandTelemetry
{
    // Only the latest: Record runs at every live command (each slide of a service) and the app never empties it.
    internal const int Capacity = 500;

    private readonly List<CommandTelemetryEntry> _entries = [];

    public IReadOnlyList<CommandTelemetryEntry> Entries => _entries;

    public void Record(string commandName, bool succeeded, string detail = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        if (_entries.Count == Capacity)
        {
            _entries.RemoveAt(0);
        }
        _entries.Add(new CommandTelemetryEntry(
            DateTimeOffset.Now,
            commandName,
            succeeded,
            detail));
    }
}
