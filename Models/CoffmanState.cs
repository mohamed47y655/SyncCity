namespace SyncCity.Models;

/// <summary>
/// Snapshot of the four Coffman conditions at a single point in time.
/// All four must be true simultaneously for a deadlock to exist.
/// </summary>
public sealed record CoffmanState(
    bool MutualExclusion,
    bool HoldAndWait,
    bool NoPreemption,
    bool CircularWait,
    int[] HoldAndWaitThreadIds,
    int[] CircularWaitThreadIds
);
