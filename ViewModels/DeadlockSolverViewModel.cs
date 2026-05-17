using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using SyncCity.Core.Deadlock;

namespace SyncCity.ViewModels;

// ─── Editable row for the DataGrid ─────────────────────────────────────────────
/// <summary>
/// Represents one row in the Solver DataGrid:
///   [ Process ID ] | [ Resources Held  ] | [ Waiting For ]
/// 
/// Format for resource fields uses a simple comma-separated list.
/// Single-instance:  R1, R3
/// Multi-instance:   R1:2, R2:1   (colon + count)
/// </summary>
public sealed class SolverRow : INotifyPropertyChanged
{
    private string _processId = "";
    private string _heldText = "";
    private string _waitingText = "";

    public string ProcessId
    {
        get => _processId;
        set { _processId = value.Trim(); OnPropertyChanged(); }
    }

    /// <summary>e.g. "R1, R2:2" — resources this process currently holds.</summary>
    public string HeldText
    {
        get => _heldText;
        set { _heldText = value; OnPropertyChanged(); }
    }

    /// <summary>e.g. "R3:1" — resources this process is waiting/requesting.</summary>
    public string WaitingText
    {
        get => _waitingText;
        set { _waitingText = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// Editable row for the Resources definition table.
///   [ Resource ID ] | [ Total Instances ]
/// </summary>
public sealed class ResourceRow : INotifyPropertyChanged
{
    private string _resourceId = "";
    private int _totalInstances = 1;

    public string ResourceId
    {
        get => _resourceId;
        set { _resourceId = value.Trim(); OnPropertyChanged(); }
    }

    public int TotalInstances
    {
        get => _totalInstances;
        set { _totalInstances = Math.Max(1, value); OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

// ─── ViewModel ─────────────────────────────────────────────────────────────────
public sealed class DeadlockSolverViewModel : INotifyPropertyChanged
{
    // ── Observable collections bound to the DataGrids ───────────────────────
    public ObservableCollection<SolverRow>   ProcessRows   { get; } = new();
    public ObservableCollection<ResourceRow> ResourceRows  { get; } = new();

    // ── Result panel state ──────────────────────────────────────────────────
    private string _resultText = "Enter data above and press [SOLVE] to run the algorithm.";
    public string ResultText
    {
        get => _resultText;
        private set { _resultText = value; OnPropertyChanged(); }
    }

    private bool _isDeadlocked;
    public bool IsDeadlocked
    {
        get => _isDeadlocked;
        private set { _isDeadlocked = value; OnPropertyChanged(); }
    }

    private string _cycleText = "";
    public string CycleText
    {
        get => _cycleText;
        private set { _cycleText = value; OnPropertyChanged(); }
    }

    private bool _hasResult;
    public bool HasResult
    {
        get => _hasResult;
        private set { _hasResult = value; OnPropertyChanged(); }
    }

    // ── Commands ─────────────────────────────────────────────────────────────
    public ICommand AddProcessCommand    { get; }
    public ICommand RemoveProcessCommand { get; }
    public ICommand AddResourceCommand   { get; }
    public ICommand RemoveResourceCommand{ get; }
    public ICommand SolveCommand         { get; }
    public ICommand ClearAllCommand      { get; }
    public ICommand LoadExample1Command  { get; }
    public ICommand LoadExample2Command  { get; }

    public SolverRow? SelectedProcessRow { get; set; }
    public ResourceRow? SelectedResourceRow { get; set; }

    // ──────────────────────────────────────────────────────────────────────────
    public DeadlockSolverViewModel()
    {
        AddProcessCommand     = new RelayCommand<object>(_ => ProcessRows.Add(new SolverRow { ProcessId = $"P{ProcessRows.Count + 1}" }));
        RemoveProcessCommand  = new RelayCommand<object>(_ => RemoveSelectedProcess(), _ => SelectedProcessRow != null);
        AddResourceCommand    = new RelayCommand<object>(_ => ResourceRows.Add(new ResourceRow { ResourceId = $"R{ResourceRows.Count + 1}" }));
        RemoveResourceCommand = new RelayCommand<object>(_ => RemoveSelectedResource(), _ => SelectedResourceRow != null);
        SolveCommand          = new RelayCommand<object>(_ => Solve());
        ClearAllCommand       = new RelayCommand<object>(_ => ClearAll());
        LoadExample1Command   = new RelayCommand<object>(_ => LoadExample1());
        LoadExample2Command   = new RelayCommand<object>(_ => LoadExample2());

        // Seed with a blank starter row
        LoadExample1();
    }

    // ── Command implementations ───────────────────────────────────────────────
    private void RemoveSelectedProcess()
    {
        if (SelectedProcessRow != null)
            ProcessRows.Remove(SelectedProcessRow);
    }

    private void RemoveSelectedResource()
    {
        if (SelectedResourceRow != null)
            ResourceRows.Remove(SelectedResourceRow);
    }

    private void ClearAll()
    {
        ProcessRows.Clear();
        ResourceRows.Clear();
        HasResult    = false;
        IsDeadlocked = false;
        CycleText    = "";
        ResultText   = "Enter data above and press [SOLVE] to run the algorithm.";
    }

    // ── Example 1: Classic deadlock (3 processes, 3 resources, single-instance)
    // P1 holds R1, waits R2
    // P2 holds R2, waits R3
    // P3 holds R3, waits R1
    private void LoadExample1()
    {
        ProcessRows.Clear();
        ResourceRows.Clear();

        ResourceRows.Add(new ResourceRow { ResourceId = "R1", TotalInstances = 1 });
        ResourceRows.Add(new ResourceRow { ResourceId = "R2", TotalInstances = 1 });
        ResourceRows.Add(new ResourceRow { ResourceId = "R3", TotalInstances = 1 });

        ProcessRows.Add(new SolverRow { ProcessId = "P1", HeldText = "R1",   WaitingText = "R2" });
        ProcessRows.Add(new SolverRow { ProcessId = "P2", HeldText = "R2",   WaitingText = "R3" });
        ProcessRows.Add(new SolverRow { ProcessId = "P3", HeldText = "R3",   WaitingText = "R1" });

        ResetResult();
    }

    // ── Example 2: Multi-instance, no deadlock
    private void LoadExample2()
    {
        ProcessRows.Clear();
        ResourceRows.Clear();

        ResourceRows.Add(new ResourceRow { ResourceId = "R1", TotalInstances = 2 });
        ResourceRows.Add(new ResourceRow { ResourceId = "R2", TotalInstances = 3 });
        ResourceRows.Add(new ResourceRow { ResourceId = "R3", TotalInstances = 3 });

        ProcessRows.Add(new SolverRow { ProcessId = "P0", HeldText = "R1:1, R2:1",          WaitingText = "" });
        ProcessRows.Add(new SolverRow { ProcessId = "P1", HeldText = "",                     WaitingText = "R1:1" });
        ProcessRows.Add(new SolverRow { ProcessId = "P2", HeldText = "R3:3",                 WaitingText = "R1:1" });
        ProcessRows.Add(new SolverRow { ProcessId = "P3", HeldText = "R2:2, R3:2",           WaitingText = "R2:1" });
        ProcessRows.Add(new SolverRow { ProcessId = "P4", HeldText = "R1:1, R2:1",           WaitingText = "R2:2" });

        ResetResult();
    }

    private void ResetResult()
    {
        HasResult    = false;
        IsDeadlocked = false;
        CycleText    = "";
        ResultText   = "Press [SOLVE] to run the detection algorithm.";
    }

    // ── Core: parse the grids → build RAG nodes → run detector ───────────────
    private void Solve()
    {
        if (ProcessRows.Count == 0 || ResourceRows.Count == 0)
        {
            ResultText   = "⚠  Please add at least one process and one resource.";
            HasResult    = true;
            IsDeadlocked = false;
            return;
        }

        try
        {
            var resources = ResourceRows
                .Select(r => new ResourceNode { Id = r.ResourceId, TotalInstances = r.TotalInstances })
                .ToList();

            var processes = new List<ProcessNode>();
            foreach (var row in ProcessRows)
            {
                var p = new ProcessNode { Id = row.ProcessId };

                ParseResourceString(row.HeldText,    p.Allocation);
                ParseResourceString(row.WaitingText, p.Request);

                processes.Add(p);
            }

            // Compute AvailableInstances = TotalInstances − sum of all allocations
            foreach (var res in resources)
            {
                int allocated = processes.Sum(p =>
                    p.Allocation.TryGetValue(res.Id, out int v) ? v : 0);
                res.AvailableInstances = Math.Max(0, res.TotalInstances - allocated);
            }

            var result = DeadlockDetector.Detect(processes, resources);

            IsDeadlocked = result.IsDeadlocked;
            CycleText    = result.CyclePath;
            ResultText   = result.Explanation;
            HasResult    = true;
        }
        catch (Exception ex)
        {
            ResultText   = $"⚠  Parse error: {ex.Message}";
            HasResult    = true;
            IsDeadlocked = false;
        }
    }

    /// <summary>
    /// Parses "R1, R2:2, R3" into a dictionary {R1:1, R2:2, R3:1}.
    /// </summary>
    private static void ParseResourceString(string raw, Dictionary<string, int> target)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = token.Split(':', StringSplitOptions.TrimEntries);
            string rid   = parts[0];
            int    count = parts.Length >= 2 && int.TryParse(parts[1], out int c) ? c : 1;

            if (!string.IsNullOrEmpty(rid))
                target[rid] = target.TryGetValue(rid, out int existing) ? existing + count : count;
        }
    }

    // ── INotifyPropertyChanged ────────────────────────────────────────────────
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
