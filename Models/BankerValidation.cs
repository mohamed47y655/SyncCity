namespace SyncCity.Models;

/// <summary>
/// Captures a single step-by-step Banker's Algorithm validation result.
/// Used to display the visual "Validation Overlay" in the matrix panel.
/// </summary>
public sealed class BankerValidation
{
    /// <summary>Thread label that made the request.</summary>
    public string ThreadLabel { get; init; } = "";

    /// <summary>Resource label requested.</summary>
    public string ResourceLabel { get; init; } = "";

    /// <summary>The request vector (usually [0..0, 1, 0..0]).</summary>
    public int[] RequestVector { get; init; } = [];

    /// <summary>The Need row for the requesting thread.</summary>
    public int[] NeedRow { get; init; } = [];

    /// <summary>The Available vector at the time of the request.</summary>
    public int[] AvailableVector { get; init; } = [];

    /// <summary>Resource labels for column headers.</summary>
    public string[] ResourceLabels { get; init; } = [];

    /// <summary>Step 1 result: Request ≤ Need?</summary>
    public bool RequestLeqNeed { get; init; }

    /// <summary>Step 2 result: Request ≤ Available?</summary>
    public bool RequestLeqAvailable { get; init; }

    /// <summary>Step 3 result: Is the resulting state safe?</summary>
    public bool IsSafe { get; init; }

    /// <summary>The safe sequence found (thread indices), or empty if unsafe.</summary>
    public int[] SafeSequence { get; init; } = [];

    /// <summary>Thread labels for displaying safe sequence.</summary>
    public string[] ThreadLabels { get; init; } = [];

    /// <summary>Per-thread: could this thread finish during safety check? (for row highlighting)</summary>
    public bool[] ThreadCanFinish { get; init; } = [];

    /// <summary>Overall: was the request granted?</summary>
    public bool Granted { get; init; }

    /// <summary>Timestamp.</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;
}
