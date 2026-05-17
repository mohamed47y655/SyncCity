using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using SyncCity.Core.Cpu;
using SyncCity.Core.Cpu.Strategies;
using SyncCity.Models;
using SyncCity.Services;
using System.Linq;
using System.Collections.Generic;

namespace SyncCity.ViewModels;

public sealed class CpuSchedulingViewModel : INotifyPropertyChanged
{
    // The single source of truth for injected processes
    private readonly List<CpuProcess> _masterProcessList = new();

    private readonly CpuEngine _engineA;
    private readonly CpuEngine _engineB;
    private readonly DispatcherTimer _timer;
    private bool _enginesLoaded = false;

    public ObservableCollection<CpuProcess> MasterProcessPool { get; } = new(); // Job Pool UI binding

    // Live Gantt block tracking (for in-progress process segments)
    private bool _hasLiveBlockA;
    private bool _hasLiveBlockB;

    // Engine A State
    public ObservableCollection<CpuProcess> ReadyQueueA { get; } = new();
    public ObservableCollection<GanttBlock> GanttBlocksA { get; } = new();
    public CpuProcess? RunningProcessA => _engineA.GetRunningProcess();

    // Engine B State
    public ObservableCollection<CpuProcess> ReadyQueueB { get; } = new();
    public ObservableCollection<GanttBlock> GanttBlocksB { get; } = new();
    public CpuProcess? RunningProcessB => _engineB.GetRunningProcess();

    public ObservableCollection<ISchedulingAlgorithm> AvailableAlgorithms { get; } = new();
    
    private readonly SyncCity.Services.AiAnalysisService _aiService;
    
    private ISchedulingAlgorithm _selectedAlgorithmA;
    public ISchedulingAlgorithm SelectedAlgorithmA
    {
        get => _selectedAlgorithmA;
        set
        {
            if (_selectedAlgorithmA == value) return;
            _selectedAlgorithmA = value;
            _engineA.SetAlgorithm(value);
            OnPropertyChanged();
            UpdateParameterVisibility();
        }
    }

    private ISchedulingAlgorithm _selectedAlgorithmB;
    public ISchedulingAlgorithm SelectedAlgorithmB
    {
        get => _selectedAlgorithmB;
        set
        {
            if (_selectedAlgorithmB == value) return;
            _selectedAlgorithmB = value;
            _engineB.SetAlgorithm(value);
            OnPropertyChanged();
            UpdateParameterVisibility();
        }
    }

    private int _timeQuantum = 3;
    public int TimeQuantum
    {
        get => _timeQuantum;
        set
        {
            if (Set(ref _timeQuantum, value))
            {
                _engineA.TimeQuantum = value;
                _engineB.TimeQuantum = value;
            }
        }
    }

    private int _contextSwitchTime = 0;
    public int ContextSwitchTime
    {
        get => _contextSwitchTime;
        set
        {
            if (Set(ref _contextSwitchTime, value))
            {
                _engineA.ContextSwitchTime = value;
                _engineB.ContextSwitchTime = value;
            }
        }
    }

    private bool _isQuantumVisible = true;
    public bool IsQuantumVisible
    {
        get => _isQuantumVisible;
        private set => Set(ref _isQuantumVisible, value);
    }

    private void UpdateParameterVisibility()
    {
        IsQuantumVisible = _selectedAlgorithmA is RrStrategy || _selectedAlgorithmB is RrStrategy;
    }

    // Engine A Metrics
    public int CurrentTimeA => _engineA.CurrentTime;
    public double AverageWaitingTimeA => _engineA.AverageWaitingTime;
    public double AverageTurnaroundTimeA => _engineA.AverageTurnaroundTime;
    public double CpuUtilizationA => _engineA.CpuUtilization;
    public double ThroughputA => _engineA.Throughput;

    // Engine B Metrics
    public int CurrentTimeB => _engineB.CurrentTime;
    public double AverageWaitingTimeB => _engineB.AverageWaitingTime;
    public double AverageTurnaroundTimeB => _engineB.AverageTurnaroundTime;
    public double CpuUtilizationB => _engineB.CpuUtilization;
    public double ThroughputB => _engineB.Throughput;

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set => Set(ref _isRunning, value);
    }

    public ICommand PlayPauseCommand { get; }
    public ICommand StepCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand AddProcessCommand { get; }
    public ICommand AnalyzeCommand { get; }
    public ICommand InjectMalwareCommand { get; }
    public ICommand KillProcessCommand { get; }
    public ICommand ApplyChangesCommand { get; }
    public ICommand LaunchCyberAttackCommand { get; }

    private CpuProcess? _selectedProcess;
    public CpuProcess? SelectedProcess
    {
        get => _selectedProcess;
        set => Set(ref _selectedProcess, value);
    }

    private string _aiAnalysisText = "Ready for Dual AI Comparative Analysis.";
    public string AiAnalysisText { get => _aiAnalysisText; set => Set(ref _aiAnalysisText, value); }

    private bool _isAnalyzing;
    public bool IsAnalyzing { get => _isAnalyzing; set => Set(ref _isAnalyzing, value); }

    // Inputs for Add Process
    private int _newArrival = 0;
    public int NewArrival { get => _newArrival; set => Set(ref _newArrival, value); }

    private int _newBurst = 5;
    public int NewBurst { get => _newBurst; set => Set(ref _newBurst, value); }

    private int _newPriority = 1;
    public int NewPriority { get => _newPriority; set => Set(ref _newPriority, value); }

    private int _processIdCounter = 1;
    private int _malwarePid = -1;

    public CpuSchedulingViewModel()
    {
        AvailableAlgorithms.Add(new FcfsStrategy());
        AvailableAlgorithms.Add(new SjfStrategy());
        AvailableAlgorithms.Add(new SrtfStrategy());
        AvailableAlgorithms.Add(new PriorityStrategy { IsPreemptive = false });
        AvailableAlgorithms.Add(new PriorityStrategy { IsPreemptive = true });
        AvailableAlgorithms.Add(new RrStrategy());

        _selectedAlgorithmA = AvailableAlgorithms[0]; // FCFS
        _selectedAlgorithmB = AvailableAlgorithms[5]; // RR

        _engineA = new CpuEngine(_selectedAlgorithmA);
        _engineB = new CpuEngine(_selectedAlgorithmB);

        _engineA.TimeQuantum = _timeQuantum;
        _engineB.TimeQuantum = _timeQuantum;
        _engineA.ContextSwitchTime = _contextSwitchTime;
        _engineB.ContextSwitchTime = _contextSwitchTime;

        UpdateParameterVisibility();

        _engineA.SimulationUpdated += OnSimulationUpdated;
        _engineA.GanttBlockEmitted += (b) =>
        {
            // Remove stale live block before adding the real completed one
            if (_hasLiveBlockA && GanttBlocksA.Count > 0)
            {
                GanttBlocksA.RemoveAt(GanttBlocksA.Count - 1);
                _hasLiveBlockA = false;
            }
            GanttBlocksA.Add(b);
        };

        _engineB.SimulationUpdated += OnSimulationUpdated;
        _engineB.GanttBlockEmitted += (b) =>
        {
            if (_hasLiveBlockB && GanttBlocksB.Count > 0)
            {
                GanttBlocksB.RemoveAt(GanttBlocksB.Count - 1);
                _hasLiveBlockB = false;
            }
            GanttBlocksB.Add(b);
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => 
        {
            if (_engineA.IsFinished && _engineB.IsFinished)
            {
                IsRunning = false;
                _timer.Stop();
            }
            else
            {
                if (!_engineA.IsFinished) _engineA.Tick();
                if (!_engineB.IsFinished) _engineB.Tick();
            }
        };

        PlayPauseCommand = new RelayCommand<object>(_ => TogglePlayPause());
        StepCommand = new RelayCommand<object>(_ => Step(), _ => !IsRunning);
        ResetCommand = new RelayCommand<object>(_ => ResetSimulation());
        AddProcessCommand = new RelayCommand<object>(_ => AddCustomProcess());
        AnalyzeCommand = new RelayCommand<object>(_ => AnalyzeSimulationAsync(), _ => !IsAnalyzing);
        InjectMalwareCommand = new RelayCommand<object>(_ => InjectMalware());
        KillProcessCommand = new RelayCommand<object>(_ => KillSelectedProcess(), _ => _selectedProcess != null);
        ApplyChangesCommand = new RelayCommand<object>(_ => ApplyChanges());
        LaunchCyberAttackCommand = new RelayCommand<object>(_ => LaunchCyberAttack());

        _aiService = new SyncCity.Services.AiAnalysisService();
        string? key = SyncCity.Services.ApiKeyStore.Load();
        if (!string.IsNullOrWhiteSpace(key))
        {
            _aiService.Initialize(key);
        }

        // Cross-module: listen for ransomware from TermiCore
        EventBus.MalwareSpawned += OnMalwareSpawnedFromTermiCore;
    }

    private void OnMalwareSpawnedFromTermiCore()
    {
        // Must marshal to UI thread since EventBus fires from TermiCore's dispatcher
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            InjectMalware();

            // Auto-play if not already running
            if (!IsRunning && _masterProcessList.Count > 0)
                TogglePlayPause();
        });
    }

    private void ApplyChanges()
    {
        if (IsRunning)
        {
            _timer.Stop();
            IsRunning = false;
        }

        SoftResetForLiveUpdate();
        LoadMasterToEngines();

        // Instantly recalculate Gantt chart
        while (!_engineA.IsFinished) _engineA.Tick();
        while (!_engineB.IsFinished) _engineB.Tick();

        // Sync final state back to Master
        SyncCollections();
        OnSimulationUpdated();
    }

    private void InjectToMaster(CpuProcess p)
    {
        _masterProcessList.Add(p);
        MasterProcessPool.Add(p);
    }

    private void LoadMasterToEngines()
    {
        _engineA.ClearProcesses();
        _engineB.ClearProcesses();
        
        // Deep clone process definitions into both engines so they don't share memory states
        foreach (var mp in _masterProcessList)
        {
            _engineA.AddProcess(mp.Clone());
            _engineB.AddProcess(mp.Clone());
        }

        _enginesLoaded = true;
        SyncCollections();
    }

    private void TogglePlayPause()
    {
        if (!IsRunning)
        {
            if (_masterProcessList.Count == 0) return;

            // Load fresh deep clones into engines on first play or after reset
            if (!_enginesLoaded)
                LoadMasterToEngines();

            IsRunning = true;
            _timer.Start();
        }
        else
        {
            IsRunning = false;
            _timer.Stop();
        }
    }

    private void Step()
    {
        if (_masterProcessList.Count == 0) return;

        if (!_enginesLoaded)
            LoadMasterToEngines();

        if (!_engineA.IsFinished) _engineA.Tick();
        if (!_engineB.IsFinished) _engineB.Tick();
    }

    private void ResetSimulation()
    {
        SoftResetForLiveUpdate();

        _masterProcessList.Clear();
        MasterProcessPool.Clear();
        _processIdCounter = 1;
    }

    private void SoftResetForLiveUpdate()
    {
        IsRunning = false;
        _timer.Stop();
        
        GanttBlocksA.Clear();
        GanttBlocksB.Clear();

        _engineA.ClearProcesses();
        _engineB.ClearProcesses();

        _enginesLoaded = false;
        _hasLiveBlockA = false;
        _hasLiveBlockB = false;

        SyncCollections();
        OnSimulationUpdated();
    }

    private void AddCustomProcess()
    {
        var p = new CpuProcess(_processIdCounter++, NewArrival, NewBurst, NewPriority);
        InjectToMaster(p);
    }

    private void InjectMalware()
    {
        int arrivalTime = _enginesLoaded ? Math.Max(_engineA.CurrentTime, _engineB.CurrentTime) : 0;
        var malware = new CpuProcess(-999, arrivalTime, 999, 0)
        {
            Color = "#FF0000"
        };
        _malwarePid = -999;
        InjectToMaster(malware);

        // If engines are already loaded/running, inject live clones
        if (_enginesLoaded)
        {
            _engineA.AddProcess(malware.Clone());
            _engineB.AddProcess(malware.Clone());
            SyncCollections();
        }
    }

    private void LaunchCyberAttack()
    {
        // 1. Trigger the Interrupt (Pause & Save Context)
        _timer.Stop();
        IsRunning = false;

        int currentTime = _enginesLoaded ? Math.Max(_engineA.CurrentTime, _engineB.CurrentTime) : 0;

        // 2. Inject the Malicious Process (Preemption)
        // Set a high burst time (e.g., 999) to simulate infinite execution
        var malware = new CpuProcess(-666, currentTime, 999, 0, "MALWARE")
        {
            Color = "#FF0033" // Neon Red
        };
        
        InjectToMaster(malware);

        // Force Context Switch in both engines with strict preemption
        if (_enginesLoaded)
        {
            _engineA.LaunchAttack(malware.Clone());
            _engineB.LaunchAttack(malware.Clone());
        }

        // 4. System Crash / Queue Flush
        // Update Master Pool to indicate pending processes are KILLED
        foreach (var p in MasterProcessPool)
        {
            if (p.Id != -666 && (p.State == CpuProcessState.New || p.State == CpuProcessState.Ready || p.State == CpuProcessState.Running))
            {
                p.State = CpuProcessState.Killed;
            }
        }

        // 3. Update the Gantt Chart (Visual Feedback)
        OnSimulationUpdated();

        // Automatically resume simulation to show the attack in progress
        IsRunning = true;
        _timer.Start();
    }

    private void KillSelectedProcess()
    {
        if (_selectedProcess == null) return;
        int targetId = _selectedProcess.Id;
        bool wasMalware = (targetId == _malwarePid);

        // Remove from master pool
        var masterTarget = _masterProcessList.FirstOrDefault(p => p.Id == targetId);
        if (masterTarget != null)
        {
            _masterProcessList.Remove(masterTarget);
            MasterProcessPool.Remove(masterTarget);
        }

        // SIGKILL in both engines
        if (_enginesLoaded)
        {
            _engineA.KillProcess(targetId);
            _engineB.KillProcess(targetId);
            SyncCollections();
        }

        SelectedProcess = null;

        // Notify TermiCore that the threat was neutralized
        if (wasMalware)
        {
            _malwarePid = -1;
            EventBus.PublishMalwareKilled();
        }
    }

    private void OnSimulationUpdated()
    {
        SyncCollections();
        UpdateLiveGanttBlocks();
        
        OnPropertyChanged(nameof(RunningProcessA));
        OnPropertyChanged(nameof(CurrentTimeA));
        OnPropertyChanged(nameof(AverageWaitingTimeA));
        OnPropertyChanged(nameof(AverageTurnaroundTimeA));
        OnPropertyChanged(nameof(CpuUtilizationA));
        OnPropertyChanged(nameof(ThroughputA));

        OnPropertyChanged(nameof(RunningProcessB));
        OnPropertyChanged(nameof(CurrentTimeB));
        OnPropertyChanged(nameof(AverageWaitingTimeB));
        OnPropertyChanged(nameof(AverageTurnaroundTimeB));
        OnPropertyChanged(nameof(CpuUtilizationB));
        OnPropertyChanged(nameof(ThroughputB));
    }

    private async void AnalyzeSimulationAsync()
    {
        if (!_aiService.IsReady)
        {
            AiAnalysisText = "⚠ AI not initialized. Please set your Gemini API key in the SyncCity settings.";
            return;
        }

        IsAnalyzing = true;
        AiAnalysisText = "The AI Referee is analyzing the comparative algorithm race data... Please wait.";

        try
        {
            string result = await _aiService.AnalyzeRaceAsync(
                _selectedAlgorithmA.Name, _engineA.GetAllProcesses(), GanttBlocksA, AverageWaitingTimeA, AverageTurnaroundTimeA, ThroughputA,
                _selectedAlgorithmB.Name, _engineB.GetAllProcesses(), GanttBlocksB, AverageWaitingTimeB, AverageTurnaroundTimeB, ThroughputB,
                _contextSwitchTime
            );
            AiAnalysisText = result;
        }
        catch (Exception ex)
        {
            AiAnalysisText = $"⚠ Error: {ex.Message}";
        }
        finally
        {
            IsAnalyzing = false;
        }
    }

    private void SyncCollections()
    {
        ReadyQueueA.Clear();
        foreach (var p in _engineA.GetReadyQueue()) ReadyQueueA.Add(p);

        ReadyQueueB.Clear();
        foreach (var p in _engineB.GetReadyQueue()) ReadyQueueB.Add(p);
    }

    private void UpdateLiveGanttBlocks()
    {
        // Engine A
        if (_hasLiveBlockA && GanttBlocksA.Count > 0)
            GanttBlocksA.RemoveAt(GanttBlocksA.Count - 1);

        var liveA = _engineA.GetLiveGanttBlock();
        _hasLiveBlockA = liveA != null;
        if (liveA != null) GanttBlocksA.Add(liveA);

        // Engine B
        if (_hasLiveBlockB && GanttBlocksB.Count > 0)
            GanttBlocksB.RemoveAt(GanttBlocksB.Count - 1);

        var liveB = _engineB.GetLiveGanttBlock();
        _hasLiveBlockB = liveB != null;
        if (liveB != null) GanttBlocksB.Add(liveB);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
    
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
