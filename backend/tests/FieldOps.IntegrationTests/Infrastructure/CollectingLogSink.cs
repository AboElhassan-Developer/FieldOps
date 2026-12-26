using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace FieldOps.IntegrationTests.Infrastructure;

/// <summary>Keeps log events in memory so tests can assert on what the application logs.</summary>
public sealed class CollectingLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyCollection<LogEvent> Events => _events.ToArray();

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}
