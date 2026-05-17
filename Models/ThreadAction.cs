namespace SyncCity.Models;

/// <summary>
/// A single step in a user-defined thread execution path.
/// </summary>
public enum ThreadActionType
{
    /// <summary>Request and acquire a mutex.</summary>
    RequestMutex,

    /// <summary>Release a previously acquired mutex.</summary>
    ReleaseMutex,

    /// <summary>Wait (sleep) for a specified duration.</summary>
    Wait
}

/// <summary>
/// One step in a custom thread scenario. Composed into a sequence by the Thread Spawner UI.
/// </summary>
public sealed class ThreadAction
{
    public ThreadActionType Type { get; set; }

    /// <summary>Mutex resource ID (for Request/Release actions).</summary>
    public int ResourceId { get; set; } = -1;

    /// <summary>Resource name for display.</summary>
    public string ResourceName { get; set; } = "";

    /// <summary>Wait duration in milliseconds (for Wait actions).</summary>
    public int WaitMs { get; set; } = 1000;

    public override string ToString() => Type switch
    {
        ThreadActionType.RequestMutex => $"Lock {ResourceName}",
        ThreadActionType.ReleaseMutex => $"Unlock {ResourceName}",
        ThreadActionType.Wait => $"Wait {WaitMs}ms",
        _ => "?"
    };
}
