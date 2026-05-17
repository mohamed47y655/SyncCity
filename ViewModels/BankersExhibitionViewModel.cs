using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;

namespace SyncCity.ViewModels;

// ─── Editable matrix row ────────────────────────────────────────────────────
public sealed class ExhibRow : INotifyPropertyChanged
{
    private string _label = "";
    public string Label { get => _label; set { _label = value; OnP(); } }

    // Raw int[] storage — UI reads via indexer-style binding
    public int[] Alloc  { get; set; } = [];
    public int[] Max    { get; set; } = [];
    public int[] Need   { get; set; } = [];

    // Display strings (re-computed on demand)
    public string AllocText => "[" + string.Join(", ", Alloc)  + "]";
    public string MaxText   => "[" + string.Join(", ", Max)    + "]";
    public string NeedText  => "[" + string.Join(", ", Need)   + "]";

    public bool IsHighlighted { get; set; }

    public void Refresh() { OnP(nameof(AllocText)); OnP(nameof(MaxText));
                            OnP(nameof(NeedText));  OnP(nameof(IsHighlighted)); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnP([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

// ─── One trace line in the step log ─────────────────────────────────────────
public sealed class TraceLine
{
    public string Text    { get; init; } = "";
    public string Color   { get; init; } = "#E3F6FF";  // WPF hex brushes
    public double FontSz  { get; init; } = 15;
    public bool   IsBold  { get; init; }
}

// ─── Main ViewModel ──────────────────────────────────────────────────────────
public sealed class BankersExhibitionViewModel : INotifyPropertyChanged
{
    // ── Matrices (UI-bound) ──────────────────────────────────────────────────
    public ObservableCollection<ExhibRow> MatrixRows { get; } = new();

    private string[] _resourceLabels = [];
    public  string[] ResourceLabels
    {
        get => _resourceLabels;
        private set { _resourceLabels = value; OnP(); OnP(nameof(ResourceHeader)); }
    }

    public string ResourceHeader =>
        ResourceLabels.Length == 0 ? "" :
        "Resources:  " + string.Join("   ", ResourceLabels.Select((r, i) => $"{r}"));

    private int[] _available = [];
    public  int[] Available
    {
        get => _available;
        private set { _available = value; OnP(); OnP(nameof(AvailableText)); }
    }
    public string AvailableText =>
        Available.Length == 0 ? "[ ]" : "[" + string.Join(", ", Available) + "]";

    // ── Step trace log ───────────────────────────────────────────────────────
    public ObservableCollection<TraceLine> TraceLines { get; } = new();

    // ── Verdict ──────────────────────────────────────────────────────────────
    private bool   _hasVerdict;
    private bool   _isSafe;
    private string _safeSequenceText = "";
    private string _verdictText      = "";

    public bool   HasVerdict       { get => _hasVerdict;       private set { _hasVerdict = value;       OnP(); } }
    public bool   IsSafe           { get => _isSafe;           private set { _isSafe = value;           OnP(); } }
    public string SafeSequenceText { get => _safeSequenceText; private set { _safeSequenceText = value; OnP(); } }
    public string VerdictText      { get => _verdictText;      private set { _verdictText = value;      OnP(); } }

    // ── Step control ─────────────────────────────────────────────────────────
    private int  _stepIndex = -1;
    private bool _isComplete;
    public  bool IsComplete { get => _isComplete; private set { _isComplete = value; OnP(); } }

    private string _stepHint = "Press  [ NEXT STEP ▶ ]  to begin the safety analysis.";
    public  string StepHint  { get => _stepHint;   private set { _stepHint = value;  OnP(); } }

    private int _totalSteps;
    public  int TotalSteps  { get => _totalSteps;  private set { _totalSteps = value; OnP(); } }
    public  int CurrentStep { get => _stepIndex + 1; }

    // ── Preset data ──────────────────────────────────────────────────────────
    private List<StepData> _steps = new();

    // 3D event — fires when a thread "completes" so the 3D view can animate
    public event Action<string>? ThreadCompleted;

    // ── Commands ─────────────────────────────────────────────────────────────
    public ICommand NextStepCommand   { get; }
    public ICommand PrevStepCommand   { get; }
    public ICommand ResetCommand      { get; }
    public ICommand LoadLecture1Command { get; }
    public ICommand LoadLecture2Command { get; }

    // ─────────────────────────────────────────────────────────────────────────
    public BankersExhibitionViewModel()
    {
        NextStepCommand     = new RelayCommand<object>(_ => StepForward(),  _ => !IsComplete);
        PrevStepCommand     = new RelayCommand<object>(_ => StepBack(),     _ => _stepIndex >= 0);
        ResetCommand        = new RelayCommand<object>(_ => Reset());
        LoadLecture1Command = new RelayCommand<object>(_ => LoadLectureExample1());
        LoadLecture2Command = new RelayCommand<object>(_ => LoadLectureExample2());

        LoadLectureExample1();
    }

    // ════════════════════════════════════════════════════════════════════════
    // LECTURE EXAMPLES
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Silberschatz Lecture 10 classic example — 5 processes, 3 resource types.
    /// Available: A=3, B=3, C=2
    /// </summary>
    private void LoadLectureExample1()
    {
        ResourceLabels = ["A", "B", "C"];
        Available      = [3, 3, 2];

        // [Allocation]      [Max]         ==> [Need = Max-Alloc]
        // P0:  0 1 0         7 5 3               7 4 3
        // P1:  2 0 0         3 2 2               1 2 2
        // P2:  3 0 2         9 0 2               6 0 0
        // P3:  2 1 1         2 2 2               0 1 1
        // P4:  0 0 2         4 3 3               4 3 1

        var data = new (string label, int[] alloc, int[] max)[]
        {
            ("P0", [0,1,0], [7,5,3]),
            ("P1", [2,0,0], [3,2,2]),
            ("P2", [3,0,2], [9,0,2]),
            ("P3", [2,1,1], [2,2,2]),
            ("P4", [0,0,2], [4,3,3]),
        };

        BuildMatrixAndPlan(data, Available);
    }

    /// <summary>
    /// Unsafe example — adding P5 with too-large a need causes no safe sequence.
    /// </summary>
    private void LoadLectureExample2()
    {
        ResourceLabels = ["A", "B", "C"];
        Available      = [2, 1, 0];

        var data = new (string label, int[] alloc, int[] max)[]
        {
            ("P0", [0,1,0], [7,5,3]),
            ("P1", [2,0,0], [3,2,2]),
            ("P2", [3,0,1], [9,0,2]),
            ("P3", [2,1,1], [2,2,2]),
            ("P4", [0,0,2], [4,3,3]),
        };

        BuildMatrixAndPlan(data, Available);
    }

    // ════════════════════════════════════════════════════════════════════════
    // MATRIX BUILD + SAFETY ALGORITHM WITH TRACE GENERATION
    // ════════════════════════════════════════════════════════════════════════

    private void BuildMatrixAndPlan(
        (string label, int[] alloc, int[] max)[] data,
        int[] available)
    {
        int n = data.Length;
        int m = available.Length;

        // Populate MatrixRows
        MatrixRows.Clear();
        foreach (var (label, alloc, max) in data)
        {
            var need = max.Zip(alloc, (mx, al) => Math.Max(0, mx - al)).ToArray();
            MatrixRows.Add(new ExhibRow
            {
                Label = label,
                Alloc = alloc,
                Max   = max,
                Need  = need,
            });
        }

        // Run the safety algorithm and capture every decision as a step
        _steps = GenerateSteps(data, available, m);
        TotalSteps = _steps.Count;

        Reset(keepMatrix: true);
    }

    // ─────────────────────────────────────────────────────────────────────────
    private sealed class StepData
    {
        public string? ProcessId  { get; init; }   // null = header/verdict line
        public bool    Checked    { get; init; }   // were we checked?
        public bool    CanFinish  { get; init; }   // result for this step
        public int[]   NeedVec    { get; init; } = [];
        public int[]   WorkBefore { get; init; } = [];
        public int[]   WorkAfter  { get; init; } = [];
        public int[]   AllocVec   { get; init; } = [];
        public bool    IsFinal    { get; init; }
        public bool    IsSafe     { get; init; }
        public string  SafeSeq    { get; init; } = "";
    }

    private static List<StepData> GenerateSteps(
        (string label, int[] alloc, int[] max)[] data,
        int[] initialAvailable, int m)
    {
        int n = data.Length;
        int[] work    = (int[])initialAvailable.Clone();
        bool[] finish = new bool[n];
        var sequence  = new List<string>();
        var steps     = new List<StepData>();

        // Precompute need
        int[][] need = data.Select(d =>
            d.max.Zip(d.alloc, (mx, al) => Math.Max(0, mx - al)).ToArray()
        ).ToArray();

        while (sequence.Count < n)
        {
            bool foundAny = false;

            for (int i = 0; i < n; i++)
            {
                if (finish[i]) continue;

                // Check if need[i] <= work
                bool canFinish = true;
                for (int r = 0; r < m; r++)
                    if (need[i][r] > work[r]) { canFinish = false; break; }

                int[] workBefore = (int[])work.Clone();

                if (canFinish)
                {
                    int[] workAfter = work.Zip(data[i].alloc, (w, a) => w + a).ToArray();

                    steps.Add(new StepData
                    {
                        ProcessId  = data[i].label,
                        Checked    = true,
                        CanFinish  = true,
                        NeedVec    = need[i],
                        WorkBefore = workBefore,
                        WorkAfter  = workAfter,
                        AllocVec   = data[i].alloc,
                    });

                    // Simulate completion
                    for (int r = 0; r < m; r++) work[r] += data[i].alloc[r];
                    finish[i]   = true;
                    foundAny    = true;
                    sequence.Add(data[i].label);
                }
                else
                {
                    steps.Add(new StepData
                    {
                        ProcessId  = data[i].label,
                        Checked    = true,
                        CanFinish  = false,
                        NeedVec    = need[i],
                        WorkBefore = workBefore,
                        WorkAfter  = workBefore, // unchanged
                        AllocVec   = data[i].alloc,
                    });
                }
            }

            if (!foundAny) break;
        }

        bool isSafe  = sequence.Count == n;
        string seqTx = isSafe ? "< " + string.Join(", ", sequence) + " >" : "NONE";

        steps.Add(new StepData
        {
            IsFinal  = true,
            IsSafe   = isSafe,
            SafeSeq  = seqTx,
        });

        return steps;
    }

    // ════════════════════════════════════════════════════════════════════════
    // STEP NAVIGATION
    // ════════════════════════════════════════════════════════════════════════

    private void StepForward()
    {
        if (IsComplete) return;
        _stepIndex++;
        OnP(nameof(CurrentStep));
        ApplyStep(_steps[_stepIndex]);

        if (_stepIndex >= _steps.Count - 1)
            IsComplete = true;

        UpdateHint();
    }

    private void StepBack()
    {
        if (_stepIndex < 0) return;
        _stepIndex--;
        OnP(nameof(CurrentStep));
        IsComplete = false;

        // Replay from scratch up to new index
        TraceLines.Clear();
        ClearHighlights();
        HasVerdict = false;

        for (int i = 0; i <= _stepIndex; i++)
            ApplyStep(_steps[i]);

        UpdateHint();
    }

    private void ApplyStep(StepData s)
    {
        if (s.IsFinal)
        {
            AppendFinalVerdict(s);
            return;
        }

        int stepNum = _steps.IndexOf(s) + 1;
        string vec(int[] v) => "(" + string.Join(", ", v) + ")";

        if (s.CanFinish)
        {
            AddTrace($"━━━ Step {stepNum}: Checking {s.ProcessId} ━━━", "#4FBBD8", 14, bold: true);
            AddTrace($"  Need{vec(s.NeedVec)}  ≤  Work{vec(s.WorkBefore)}?   ✔  YES", "#39FF14", 16, bold: true);
            AddTrace($"  ▶  {s.ProcessId} can run to completion!", "#39FF14", 15);
            AddTrace($"  Action: {s.ProcessId} finishes and releases its allocation.", "#B2EBF2", 14);
            AddTrace($"  New Work = Work + Alloc  =  {vec(s.WorkBefore)} + {vec(s.AllocVec)} = {vec(s.WorkAfter)}", "#FFD54F", 15, bold: true);
            AddTrace("", "#333344", 12);

            // Highlight that row
            HighlightRow(s.ProcessId!, canFinish: true);

            // Fire 3D event
            ThreadCompleted?.Invoke(s.ProcessId!);
        }
        else
        {
            AddTrace($"━━━ Step {stepNum}: Checking {s.ProcessId} ━━━", "#4FBBD8", 14, bold: true);
            AddTrace($"  Need{vec(s.NeedVec)}  ≤  Work{vec(s.WorkBefore)}?   ✘  NO", "#FF6B6B", 16, bold: true);
            AddTrace($"  ▷  Condition false — skipping {s.ProcessId} for now.", "#90A4AE", 13);
            AddTrace("", "#333344", 12);
        }
    }

    private void AppendFinalVerdict(StepData s)
    {
        AddTrace("═══════════════════════════════════════════════", "#4FBBD8", 12);

        if (s.IsSafe)
        {
            AddTrace("✔  SYSTEM STATE:  S A F E", "#39FF14", 22, bold: true);
            AddTrace($"Safe Sequence:  {s.SafeSeq}", "#69F0AE", 18, bold: true);
            AddTrace("All processes can complete without deadlock.", "#B2EBF2", 14);
        }
        else
        {
            AddTrace("✘  SYSTEM STATE:  U N S A F E", "#FF0033", 22, bold: true);
            AddTrace("No safe sequence exists — DEADLOCK RISK!", "#FF6B6B", 17, bold: true);
            AddTrace("The remaining processes are permanently blocked.", "#EF9A9A", 14);
        }

        AddTrace("═══════════════════════════════════════════════", "#4FBBD8", 12);

        IsSafe           = s.IsSafe;
        SafeSequenceText = s.SafeSeq;
        VerdictText      = s.IsSafe ? "✔  SYSTEM STATE: SAFE" : "✘  SYSTEM STATE: UNSAFE";
        HasVerdict       = true;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private void AddTrace(string text, string color, double fs, bool bold = false)
    {
        TraceLines.Add(new TraceLine { Text = text, Color = color, FontSz = fs, IsBold = bold });
    }

    private void HighlightRow(string label, bool canFinish)
    {
        foreach (var r in MatrixRows)
        {
            r.IsHighlighted = r.Label == label && canFinish;
            r.Refresh();
        }
    }

    private void ClearHighlights()
    {
        foreach (var r in MatrixRows) { r.IsHighlighted = false; r.Refresh(); }
    }

    private void UpdateHint()
    {
        if (IsComplete)
            StepHint = "Analysis complete.  Press [ ↩ RESET ] to restart.";
        else
            StepHint = $"Step {CurrentStep} / {TotalSteps}  — press [ NEXT STEP ▶ ] to continue.";
    }

    private void Reset(bool keepMatrix = false)
    {
        _stepIndex = -1;
        IsComplete = false;
        HasVerdict = false;
        IsSafe     = true;
        SafeSequenceText = "";
        VerdictText      = "";
        TraceLines.Clear();
        ClearHighlights();
        StepHint = "Press  [ NEXT STEP ▶ ]  to begin the safety analysis.";
        OnP(nameof(CurrentStep));
    }

    // ── INotifyPropertyChanged ────────────────────────────────────────────────
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnP([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
