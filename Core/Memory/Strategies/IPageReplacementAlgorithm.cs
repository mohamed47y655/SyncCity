using System.Collections.Generic;
using SyncCity.Models;

namespace SyncCity.Core.Memory.Strategies;

public interface IPageReplacementAlgorithm
{
    string Name { get; }
    
    /// <summary>
    /// Determines which frame should be replaced when a page fault occurs and memory is full.
    /// </summary>
    /// <param name="frames">The current physical memory frames.</param>
    /// <param name="futureRequests">A list of upcoming page IDs (useful for Optimal strategy).</param>
    /// <returns>The index of the frame to replace.</returns>
    int GetFrameToReplace(IReadOnlyList<Frame> frames, IReadOnlyList<int> futureRequests);
}
