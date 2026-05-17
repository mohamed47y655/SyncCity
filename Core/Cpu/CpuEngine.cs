using System;
using System.Collections.Generic;
using System.Linq;
using SyncCity.Core.Cpu.Strategies;
using SyncCity.Models;

namespace SyncCity.Core.Cpu;

public class CpuEngine
{
    private readonly List<CpuProcess> _allProcesses = new();
    private readonly List<CpuProcess> _readyQueue = new();
    private ISchedulingAlgorithm _activeAlgorithm;
    private CpuProcess? _runningProcess;

    public int CurrentTime { get; private set; } = 0;
    public int TimeQuantum { get; set; } = 3;
    public int ContextSwitchTime { get; set; } = 2;
    private int _contextSwitchRemaining = 0;
    
    // Metrics
    public int TotalIdleTime { get; private set; } = 0;
    public int TotalContextSwitchTime { get; private set; } = 0;

    public event Action? SimulationUpdated;
    public event Action<GanttBlock>? GanttBlockEmitted;

    private int _ganttBlockStart = -1;
    private CpuProcess? _ganttBlockProcess = null;

    // IDLE tracking
    private int _idleStart = -1;

    // CS tracking — we record the start, emit once CS completes
    private int _csStart = -1;

    public CpuEngine(ISchedulingAlgorithm defaultAlgorithm)
    {
        _activeAlgorithm = defaultAlgorithm;
    }

    public void SetAlgorithm(ISchedulingAlgorithm algorithm)
    {
        _activeAlgorithm = algorithm;
    }

    public void ClearProcesses()
    {
        _allProcesses.Clear();
        Reset();
    }

    public void AddProcess(CpuProcess p)
    {
        _allProcesses.Add(p);
        SimulationUpdated?.Invoke();
    }

    /// <summary>
    /// SIGKILL: Immediately terminates a process by PID, removing it from all queues.
    /// If the process is currently running, it is halted and the CPU becomes idle.
    /// </summary>
    public bool KillProcess(int processId)
    {
        var target = _allProcesses.FirstOrDefault(p => p.Id == processId);
        if (target == null) return false;

        // If it's the currently running process, halt execution and emit partial Gantt block
        if (_runningProcess != null && _runningProcess.Id == processId)
        {
            EmitGanttBlock();
            _runningProcess = null;
            _contextSwitchRemaining = 0;
        }

        // Remove from ready queue
        _readyQueue.RemoveAll(p => p.Id == processId);

        // Mark as terminated and remove from master list
        target.State = CpuProcessState.Terminated;
        target.CompletionTime = CurrentTime;
        _allProcesses.Remove(target);

        // Notify algorithm to clear any internal references
        _activeAlgorithm.Reset();
        // Re-register surviving ready queue processes
        foreach (var p in _readyQueue)
            _activeAlgorithm.OnProcessAddedToReadyQueue(p);

        SimulationUpdated?.Invoke();
        return true;
    }

    public bool IsUnderAttack { get; set; } = false;

    /// <summary>
    /// Strict Preemption: Hijacks the CPU immediately for a cyber attack.
    /// </summary>
    public void LaunchAttack(CpuProcess malware)
    {
        // 1. Slice current block at exact current tick
        EmitGanttBlock();
        
        // 2. Freeze/Clear queues
        _readyQueue.Clear();
        _activeAlgorithm.Reset();
        
        // 3. Force Malware execution
        _runningProcess = malware;
        _runningProcess.State = CpuProcessState.Running;
        
        _ganttBlockStart = CurrentTime;
        _ganttBlockProcess = _runningProcess;
        
        // Ensure it's in the master list
        if (!_allProcesses.Contains(malware))
            _allProcesses.Add(malware);
            
        IsUnderAttack = true;
        SimulationUpdated?.Invoke();
    }

    public void Reset()
    {
        CurrentTime = 0;
        TotalIdleTime = 0;
        TotalContextSwitchTime = 0;
        _contextSwitchRemaining = 0;
        _runningProcess = null;
        _ganttBlockStart = -1;
        _ganttBlockProcess = null;
        _idleStart = -1;
        _csStart = -1;
        IsUnderAttack = false;

        _readyQueue.Clear();
        foreach (var p in _allProcesses)
        {
            p.State = CpuProcessState.New;
            p.RemainingTime = p.BurstTime;
            p.ResponseTime = null;
        }
        
        _activeAlgorithm.Reset();
        SimulationUpdated?.Invoke();
    }

    public void Tick()
    {
        if (IsUnderAttack)
        {
            if (_runningProcess != null)
            {
                _runningProcess.RemainingTime--;
                if (_runningProcess.RemainingTime < 0)
                    _runningProcess.RemainingTime = 0;
            }
            CurrentTime++;
            SimulationUpdated?.Invoke();
            return;
        }

        bool changed = false;

        // 1. Check for arriving processes
        foreach (var p in _allProcesses.Where(x => x.State == CpuProcessState.New && x.ArrivalTime <= CurrentTime))
        {
            p.State = CpuProcessState.Ready;
            _readyQueue.Add(p);
            _activeAlgorithm.OnProcessAddedToReadyQueue(p);
            changed = true;
        }

        // 2. Handle ongoing context switch overhead
        if (_contextSwitchRemaining > 0)
        {
            _contextSwitchRemaining--;
            TotalContextSwitchTime++;
            CurrentTime++;

            // When CS finishes, emit the CS gantt block
            if (_contextSwitchRemaining == 0 && _csStart >= 0)
            {
                GanttBlockEmitted?.Invoke(new GanttBlock(-1, "#555555", _csStart, CurrentTime));
                _csStart = -1;
            }

            SimulationUpdated?.Invoke();
            return;
        }

        // 3. Algorithm selects the next process
        var nextProcess = _activeAlgorithm.GetNextProcess(_readyQueue, _runningProcess, CurrentTime, TimeQuantum);

        if (nextProcess != _runningProcess)
        {
            // Context Switch Occurred
            if (_runningProcess != null && _runningProcess.RemainingTime > 0)
            {
                _runningProcess.State = CpuProcessState.Ready;
                if (!_readyQueue.Contains(_runningProcess))
                    _readyQueue.Add(_runningProcess);
                    
                _activeAlgorithm.OnProcessAddedToReadyQueue(_runningProcess);
            }

            // Emit Gantt Block for the PREVIOUS process
            EmitGanttBlock();

            // Close any idle period
            EmitIdleBlock();

            _runningProcess = nextProcess;

            // Start new Gantt Block
            if (_runningProcess != null)
            {
                _ganttBlockStart = CurrentTime;
                _ganttBlockProcess = _runningProcess;
                
                _readyQueue.Remove(_runningProcess);
                _runningProcess.State = CpuProcessState.Running;
                if (_runningProcess.ResponseTime == null)
                    _runningProcess.ResponseTime = CurrentTime - _runningProcess.ArrivalTime;

                // Apply Context Switch overhead
                if (ContextSwitchTime > 0)
                {
                    _csStart = CurrentTime;
                    _contextSwitchRemaining = ContextSwitchTime;
                    // Adjust gantt block start to after the CS period
                    _ganttBlockStart = CurrentTime + ContextSwitchTime;
                    
                    CurrentTime++;
                    TotalContextSwitchTime++;
                    _contextSwitchRemaining--;

                    // If CS finishes immediately (1 tick), emit now
                    if (_contextSwitchRemaining == 0)
                    {
                        GanttBlockEmitted?.Invoke(new GanttBlock(-1, "#555555", _csStart, CurrentTime));
                        _csStart = -1;
                    }

                    SimulationUpdated?.Invoke();
                    return;
                }
            }
            changed = true;
        }

        // 4. Execute the running process
        if (_runningProcess != null)
        {
            // Close any idle period that was open
            EmitIdleBlock();

            _runningProcess.RemainingTime--;
            
            if (_runningProcess.RemainingTime <= 0)
            {
                _runningProcess.RemainingTime = 0;
                _runningProcess.State = CpuProcessState.Terminated;
                _runningProcess.CompletionTime = CurrentTime + 1;
                
                EmitGanttBlock(CurrentTime + 1);
                _runningProcess = null;
            }
        }
        else
        {
            // Idle — start tracking idle period if not already
            if (_idleStart < 0)
                _idleStart = CurrentTime;
            TotalIdleTime++;
        }

        CurrentTime++;
        SimulationUpdated?.Invoke();
    }

    private void EmitGanttBlock(int endTime = -1)
    {
        int actualEndTime = endTime >= 0 ? endTime : CurrentTime;
        if (_ganttBlockProcess != null && _ganttBlockStart >= 0 && actualEndTime > _ganttBlockStart)
        {
            GanttBlockEmitted?.Invoke(new GanttBlock(_ganttBlockProcess.Id, _ganttBlockProcess.Color, _ganttBlockStart, actualEndTime));
        }
        _ganttBlockStart = -1;
        _ganttBlockProcess = null;
    }

    public bool IsFinished => _allProcesses.Count > 0 && _allProcesses.All(p => p.State == CpuProcessState.Terminated);

    /// <summary>
    /// Returns the in-progress Gantt block for the currently running process, or null if idle.
    /// This enables real-time Gantt chart rendering for long-running processes.
    /// </summary>
    public GanttBlock? GetLiveGanttBlock()
    {
        // During context switch, show a live CS block
        if (_contextSwitchRemaining > 0 && _csStart >= 0)
            return new GanttBlock(-1, "#555555", _csStart, CurrentTime);

        // Running process — live process block
        if (_runningProcess != null && _ganttBlockStart >= 0 && CurrentTime >= _ganttBlockStart)
            return new GanttBlock(_runningProcess.Id, _runningProcess.Color, _ganttBlockStart, CurrentTime);

        // Idle — show a live idle block
        if (_idleStart >= 0)
            return new GanttBlock(-2, "#1A2530", _idleStart, CurrentTime);

        return null;
    }

    private void EmitIdleBlock(int endTime = -1)
    {
        int actualEndTime = endTime >= 0 ? endTime : CurrentTime;
        if (_idleStart >= 0 && actualEndTime > _idleStart)
        {
            GanttBlockEmitted?.Invoke(new GanttBlock(-2, "#1A2530", _idleStart, actualEndTime));
        }
        _idleStart = -1;
    }

    // Metrics calculation — only count terminated processes (non-terminated have no valid CompletionTime)
    private IEnumerable<CpuProcess> TerminatedProcesses => _allProcesses.Where(p => p.State == CpuProcessState.Terminated);
    public double AverageWaitingTime => TerminatedProcesses.Any() ? TerminatedProcesses.Average(p => p.WaitingTime) : 0;
    public double AverageTurnaroundTime => TerminatedProcesses.Any() ? TerminatedProcesses.Average(p => p.TurnaroundTime) : 0;
    public double CpuUtilization => CurrentTime == 0 ? 0 : (1.0 - (double)TotalIdleTime / CurrentTime) * 100.0;
    public double Throughput => CurrentTime == 0 ? 0 : (double)TerminatedProcesses.Count() / CurrentTime;

    public IEnumerable<CpuProcess> GetAllProcesses() => _allProcesses;
    public IEnumerable<CpuProcess> GetReadyQueue() => _readyQueue;
    public CpuProcess? GetRunningProcess() => _runningProcess;
}
