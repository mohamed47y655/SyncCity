namespace SyncCity.Models;

/// <summary>
/// Type of edge in a Resource Allocation Graph.
/// </summary>
public enum RagEdgeType
{
    /// <summary>Thread → Resource: the thread is requesting this resource.</summary>
    Request,

    /// <summary>Resource → Thread: the resource is assigned to this thread.</summary>
    Assignment
}

/// <summary>
/// A single directed edge in the Resource Allocation Graph.
/// </summary>
public sealed record RagEdge(
    int FromId,
    bool FromIsThread,
    int ToId,
    bool ToIsThread,
    RagEdgeType Type,
    bool IsInCycle
);
