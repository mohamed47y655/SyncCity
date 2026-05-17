using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Memory.Strategies;

public class LruReplacementStrategy : IPageReplacementAlgorithm
{
    public string Name => "LRU (Least Recently Used)";

    public int GetFrameToReplace(IReadOnlyList<Frame> frames, IReadOnlyList<int> futureRequests)
    {
        // Find the frame with the page that was accessed least recently (lowest LastAccessTime)
        var leastRecentlyUsed = frames.OrderBy(f => f.AssignedPage?.LastAccessTime ?? int.MaxValue).First();
        return leastRecentlyUsed.FrameNumber;
    }
}
