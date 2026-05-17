using System.Collections.Generic;
using SyncCity.Models;

namespace SyncCity.Core.Cpu.Strategies;

public class RrStrategy : ISchedulingAlgorithm
{
    public string Name => "Round Robin (RR - Preemptive)";

    private readonly Queue<CpuProcess> _rrQueue = new();
    private int _currentQuantumTicks = 0;

    public CpuProcess? GetNextProcess(List<CpuProcess> readyQueue, CpuProcess? currentProcess, int currentTime, int timeQuantum = 1)
    {
        // Enqueue newly arrived or preempted processes from the outside
        // Wait, readyQueue contains all ready processes. To avoid duplicates, we rely on OnProcessAddedToReadyQueue.

        if (currentProcess != null && currentProcess.RemainingTime > 0)
        {
            _currentQuantumTicks++;
            if (_currentQuantumTicks < timeQuantum)
            {
                return currentProcess; // Keep running
            }
            else
            {
                // Time quantum expired, put it back in queue
                _rrQueue.Enqueue(currentProcess);
                _currentQuantumTicks = 0;
            }
        }
        else
        {
            _currentQuantumTicks = 0; // Current process finished or is null
        }

        if (_rrQueue.Count > 0)
        {
            _currentQuantumTicks = 0;
            return _rrQueue.Dequeue();
        }

        return null;
    }

    public void OnProcessAddedToReadyQueue(CpuProcess process)
    {
        if (!_rrQueue.Contains(process))
            _rrQueue.Enqueue(process);
    }

    public void Reset()
    {
        _rrQueue.Clear();
        _currentQuantumTicks = 0;
    }
}
