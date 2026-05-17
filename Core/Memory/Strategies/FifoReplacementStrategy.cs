using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Memory.Strategies;

public class FifoReplacementStrategy : IPageReplacementAlgorithm
{
    public string Name => "FIFO (First-In, First-Out)";

    public int GetFrameToReplace(IReadOnlyList<Frame> frames, IReadOnlyList<int> futureRequests)
    {
        // Find the frame with the page that was loaded first (lowest LoadTime)
        var oldestFrame = frames.OrderBy(f => f.AssignedPage?.LoadTime ?? int.MaxValue).First();
        return oldestFrame.FrameNumber;
    }
}
