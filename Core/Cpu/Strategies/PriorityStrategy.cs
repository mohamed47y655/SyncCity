using System.Collections.Generic;
using System.Linq;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class PriorityStrategy : ISchedulingAlgorithm
{
    public string Name => IsPreemptive ? "Priority (Preemptive)" : "Priority (Non-Preemptive)";
    
    public bool IsPreemptive { get; set; } = true; // Flag as requested by user

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        var candidates = readyQueue.ToList();
        
        if (currentProcess != null && currentProcess.RemainingTime > 0)
        {
            if (!IsPreemptive)
                return currentProcess; // Keep running
                
            candidates.Add(currentProcess);
        }

        // Lower priority number = higher priority
        return candidates.OrderBy(p => p.Priority).ThenBy(p => p.ArrivalTime).FirstOrDefault();
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process) { }
    public void Reset() { }
}
