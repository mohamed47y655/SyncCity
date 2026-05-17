namespace SyncCity.Models;

/// <summary>
/// Snapshot of the Banker's Algorithm matrices for UI display.
/// </summary>
public sealed record BankerState(
    int[] Available,
    int[,] MaxDemand,
    int[,] Allocation,
    int[,] Need,
    bool IsSafe,
    int[] SafeSequence,
    string[] ThreadLabels,
    string[] ResourceLabels
);
