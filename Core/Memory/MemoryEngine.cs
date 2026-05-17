using System;
using System.Collections.Generic;
using System.Linq;
using SyncCity.Core.Memory.Strategies;
using SyncCity.Models;

namespace SyncCity.Core.Memory;

public class MemoryEngine
{
    private IPageReplacementAlgorithm _activeAlgorithm;
    
    public int TotalFramesCount { get; private set; }
    public List<Frame> PhysicalMemory { get; private set; } = new();
    
    public Queue<int> ReferenceStringQueue { get; private set; } = new();
    public List<MemoryRequest> RequestHistory { get; private set; } = new();

    public int TotalRequests { get; private set; } = 0;
    public int PageHits { get; private set; } = 0;
    public int PageFaults { get; private set; } = 0;
    public double PageFaultRate => TotalRequests == 0 ? 0 : ((double)PageFaults / TotalRequests) * 100.0;
    
    public int GlobalTime { get; private set; } = 0;

    public event Action? SimulationUpdated;
    public event Action<MemoryRequest>? RequestProcessed;

    public MemoryEngine(IPageReplacementAlgorithm defaultAlgorithm, int totalFramesCount)
    {
        _activeAlgorithm = defaultAlgorithm;
        TotalFramesCount = totalFramesCount;
        InitializeFrames();
    }

    public void SetAlgorithm(IPageReplacementAlgorithm algorithm)
    {
        _activeAlgorithm = algorithm;
    }

    public void ResizeMemory(int newSize)
    {
        TotalFramesCount = newSize;
        Reset();
    }

    public void SetReferenceString(IEnumerable<int> references)
    {
        ReferenceStringQueue.Clear();
        foreach (var r in references)
        {
            ReferenceStringQueue.Enqueue(r);
        }
    }

    public void AddManualRequest(int pageId)
    {
        ReferenceStringQueue.Enqueue(pageId);
        SimulationUpdated?.Invoke();
    }

    public void Reset()
    {
        GlobalTime = 0;
        TotalRequests = 0;
        PageHits = 0;
        PageFaults = 0;
        RequestHistory.Clear();
        ReferenceStringQueue.Clear();
        InitializeFrames();
        SimulationUpdated?.Invoke();
    }

    private void InitializeFrames()
    {
        PhysicalMemory.Clear();
        for (int i = 0; i < TotalFramesCount; i++)
        {
            PhysicalMemory.Add(new Frame { FrameNumber = i, AssignedPage = null });
        }
    }

    public bool IsFinished => ReferenceStringQueue.Count == 0;

    public void Tick()
    {
        if (ReferenceStringQueue.Count == 0) return;

        GlobalTime++;
        int incomingPageId = ReferenceStringQueue.Dequeue();
        TotalRequests++;

        // Check for Hit
        var hitFrame = PhysicalMemory.FirstOrDefault(f => f.AssignedPage?.PageId == incomingPageId);

        MemoryRequest requestRecord;

        if (hitFrame != null)
        {
            // Page Hit
            PageHits++;
            hitFrame.AssignedPage!.LastAccessTime = GlobalTime;
            requestRecord = new MemoryRequest(TotalRequests, incomingPageId, IsPageFault: false);
        }
        else
        {
            // Page Fault
            PageFaults++;
            requestRecord = new MemoryRequest(TotalRequests, incomingPageId, IsPageFault: true);

            var emptyFrame = PhysicalMemory.FirstOrDefault(f => f.AssignedPage == null);

            if (emptyFrame != null)
            {
                // Load into empty frame
                emptyFrame.AssignedPage = new Page
                {
                    PageId = incomingPageId,
                    ProcessId = 1, // simplified
                    IsInMemory = true,
                    LoadTime = GlobalTime,
                    LastAccessTime = GlobalTime
                };
            }
            else
            {
                // Memory is full, need replacement
                List<int> futureRequests = ReferenceStringQueue.ToList();
                int frameToReplaceIdx = _activeAlgorithm.GetFrameToReplace(PhysicalMemory, futureRequests);

                var victimFrame = PhysicalMemory.FirstOrDefault(f => f.FrameNumber == frameToReplaceIdx);
                if (victimFrame != null)
                {
                    if (victimFrame.AssignedPage != null)
                        victimFrame.AssignedPage.IsInMemory = false;

                    victimFrame.AssignedPage = new Page
                    {
                        PageId = incomingPageId,
                        ProcessId = 1,
                        IsInMemory = true,
                        LoadTime = GlobalTime,
                        LastAccessTime = GlobalTime
                    };
                }
            }
        }

        RequestHistory.Add(requestRecord);
        RequestProcessed?.Invoke(requestRecord);
        SimulationUpdated?.Invoke();
    }
}
