using System.Collections.Generic;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public interface ISchedulingAlgorithm
{
    string Name { get; }
    
    /// <summary>
    /// Evaluates the ready queue and the currently running process to determine which process should run next.
    /// </summary>
    CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1);
    
    /// <summary>
    /// Notifies the algorithm that a process has arrived or was preempted back into the ready queue.
    /// </summary>
    void OnProcessAddedToReadyQueue(CpuProcess process);
    
    /// <summary>
    /// Clears any internal state for a reset.
    /// </summary>
    void Reset();
}
