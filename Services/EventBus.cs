using System;

namespace SyncCity.Services;

/// <summary>
/// Lightweight global event bus for decoupled cross-module communication.
/// No external dependencies required.
/// </summary>
public static class EventBus
{
    /// <summary>Fired when a ransomware payload is executed from TermiCore.</summary>
    public static event Action? MalwareSpawned;

    /// <summary>Fired when the malware process is killed via SIGKILL in CpuArena.</summary>
    public static event Action? MalwareKilled;

    public static void PublishMalwareSpawned() => MalwareSpawned?.Invoke();
    public static void PublishMalwareKilled() => MalwareKilled?.Invoke();
}
