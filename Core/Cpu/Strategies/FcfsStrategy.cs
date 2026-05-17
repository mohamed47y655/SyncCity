using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class FcfsStrategy : ISchedulingAlgorithm
{
    public string Name => "FCFS (First-Come, First-Served)";

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        // Non-preemptive: If current process is still running, keep it
        if (currentProcess != null && currentProcess.RemainingTime > 0)
            return currentProcess;

        // Otherwise pick the one that arrived first
        return readyQueue.OrderBy(p => p.ArrivalTime).ThenBy(p => p.Id).FirstOrDefault();
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process) { }
    public void Reset() { }
}
