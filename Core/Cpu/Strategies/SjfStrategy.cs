using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class SjfStrategy : ISchedulingAlgorithm
{
    public string Name => "SJF (Shortest Job First - Non-Preemptive)";

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        // Non-preemptive
        if (currentProcess != null && currentProcess.RemainingTime > 0)
            return currentProcess;

        return readyQueue.OrderBy(p => p.BurstTime).ThenBy(p => p.ArrivalTime).FirstOrDefault();
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process) { }
    public void Reset() { }
}
