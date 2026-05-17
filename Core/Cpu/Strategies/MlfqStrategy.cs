using System.Collections.Generic;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class MlfqStrategy : ISchedulingAlgorithm
{
    public string Name => "MLFQ (Multilevel Feedback Queue) - Stub";

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        // Stub to be completed later. For now, acts like FCFS.
        if (currentProcess != null && currentProcess.RemainingTime > 0)
            return currentProcess;

        if (readyQueue.Count > 0)
            return readyQueue[0];
            
        return null;
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process) { }
    public void Reset() { }
}
