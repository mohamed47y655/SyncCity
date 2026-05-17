using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Memory.Strategies;

public class OptimalReplacementStrategy : IPageReplacementAlgorithm
{
    public string Name => "Optimal (Lookahead)";

    public int GetFrameToReplace(IReadOnlyList<Frame> frames, IReadOnlyList<int> futureRequests)
    {
        int farthestDistance = -1;
        Frame? victim = null;

        foreach (var frame in frames)
        {
            if (frame.AssignedPage == null) return frame.FrameNumber; // Should not happen if memory is full

            int nextUseIndex = futureRequests.ToList().IndexOf(frame.AssignedPage.PageId);

            if (nextUseIndex == -1)
            {
                // Page is never used again, optimal choice for replacement
                return frame.FrameNumber;
            }

            if (nextUseIndex > farthestDistance)
            {
                farthestDistance = nextUseIndex;
                victim = frame;
            }
        }

        return victim?.FrameNumber ?? frames[0].FrameNumber;
    }
}
