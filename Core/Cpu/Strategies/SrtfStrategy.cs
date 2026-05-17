using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class SrtfStrategy : ISchedulingAlgorithm
{
    public string Name => "SRTF (Shortest Remaining Time First - Preemptive)";

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        // Preemptive: constantly evaluate the shortest remaining time
        var candidates = readyQueue.ToList();
        if (currentProcess != null && currentProcess.RemainingTime > 0)
            candidates.Add(currentProcess);

        return candidates.OrderBy(p => p.RemainingTime).ThenBy(p => p.ArrivalTime).FirstOrDefault();
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process) { }
    public void Reset() { }
}
