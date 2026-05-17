using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using SyncCity.Models;

namespace SyncCity.ViewModels;

/// <summary>
/// Row in the Banker's matrix grid. Each row = one thread, with values
/// indexed by resource in Allocation/Max/Need arrays.
/// </summary>
public sealed class BankerMatrixRow : INotifyPropertyChanged
{
    private string _threadLabel = "";
    private int[] _allocation = [];
    private int[] _max = [];
    private int[] _need = [];
    private bool _canFinish;
    private bool _isHighlighted;

    public string ThreadLabel
    {
        get => _threadLabel;
        set { _threadLabel = value; OnPropertyChanged(); }
    }

    public int[] Allocation
    {
        get => _allocation;
        set { _allocation = value; OnPropertyChanged(); }
    }

    public int[] Max
    {
        get => _max;
        set { _max = value; OnPropertyChanged(); }
    }

    public int[] Need
    {
        get => _need;
        set { _need = value; OnPropertyChanged(); }
    }

    /// <summary>Whether this thread can finish during safety check (green highlight).</summary>
    public bool CanFinish
    {
        get => _canFinish;
        set { _canFinish = value; OnPropertyChanged(); }
    }

    /// <summary>Whether this row is part of the requesting thread (blue highlight).</summary>
    public bool IsHighlighted
    {
        get => _isHighlighted;
        set { _isHighlighted = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// ViewModel for the fully dynamic Banker's Calculation Matrix panel.
/// Binds to live simulation state and reacts on every tick.
/// </summary>
public sealed class BankerMatrixViewModel : INotifyPropertyChanged
{
    private string[] _resourceLabels = [];
    private int[] _available = [];
    private bool _isSafe = true;
    private string _safeSequenceText = "";
    private string _statusText = "Waiting for simulation…";
    private string _validationText = "";
    private bool _hasValidation;
    private bool _validationGranted;

    public ObservableCollection<BankerMatrixRow> Rows { get; } = new();

    public string[] ResourceLabels
    {
        get => _resourceLabels;
        set { _resourceLabels = value; OnPropertyChanged(); }
    }

    public int[] Available
    {
        get => _available;
        set { _available = value; OnPropertyChanged(); OnPropertyChanged(nameof(AvailableText)); }
    }

    public string AvailableText => Available.Length > 0
        ? $"[{string.Join(", ", Available)}]"
        : "[ ]";

    public bool IsSafe
    {
        get => _isSafe;
        set { _isSafe = value; OnPropertyChanged(); OnPropertyChanged(nameof(SafeStatusText)); }
    }

    public string SafeStatusText => IsSafe ? "✓ SAFE STATE" : "✗ UNSAFE STATE";

    public string SafeSequenceText
    {
        get => _safeSequenceText;
        set { _safeSequenceText = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    public string ValidationText
    {
        get => _validationText;
        set { _validationText = value; OnPropertyChanged(); }
    }

    public bool HasValidation
    {
        get => _hasValidation;
        set { _hasValidation = value; OnPropertyChanged(); }
    }

    public bool ValidationGranted
    {
        get => _validationGranted;
        set { _validationGranted = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// Refresh the entire matrix from a live BankerState snapshot.
    /// </summary>
    public void UpdateFromSnapshot(BankerState state)
    {
        if (state.ThreadLabels.Length == 0 || state.ResourceLabels.Length == 0)
        {
            StatusText = "No active threads.";
            Rows.Clear();
            Available = [];
            ResourceLabels = [];
            SafeSequenceText = "";
            return;
        }

        ResourceLabels = state.ResourceLabels;
        Available = state.Available;
        IsSafe = state.IsSafe;

        if (state.SafeSequence.Length > 0)
        {
            SafeSequenceText = "⟨" + string.Join(", ", state.SafeSequence.Select(i =>
                i < state.ThreadLabels.Length ? state.ThreadLabels[i] : $"T{i}")) + "⟩";
        }
        else
        {
            SafeSequenceText = state.IsSafe ? "" : "No safe sequence exists";
        }

        int threadCount = state.ThreadLabels.Length;
        int resourceCount = state.ResourceLabels.Length;

        // Sync row count
        while (Rows.Count > threadCount) Rows.RemoveAt(Rows.Count - 1);
        while (Rows.Count < threadCount) Rows.Add(new BankerMatrixRow());

        for (int t = 0; t < threadCount; t++)
        {
            var row = Rows[t];
            row.ThreadLabel = state.ThreadLabels[t];
            row.Allocation = ExtractRow(state.Allocation, t, resourceCount);
            row.Max = ExtractRow(state.MaxDemand, t, resourceCount);
            row.Need = ExtractRow(state.Need, t, resourceCount);
            row.CanFinish = false;
            row.IsHighlighted = false;
        }

        StatusText = $"{threadCount} threads × {resourceCount} resources";
    }

    /// <summary>
    /// Apply a validation overlay showing step-by-step acquisition math.
    /// </summary>
    public void ApplyValidation(BankerValidation v)
    {
        HasValidation = true;
        ValidationGranted = v.Granted;

        var sb = new StringBuilder();
        sb.AppendLine($"─── REQUEST: {v.ThreadLabel} → {v.ResourceLabel} ───");
        sb.AppendLine();

        // Step 1
        string step1Icon = v.RequestLeqNeed ? "✓" : "✗";
        sb.AppendLine($"Step 1: Request ≤ Need?  {step1Icon}");
        sb.AppendLine($"  Req  = [{string.Join(", ", v.RequestVector)}]");
        sb.AppendLine($"  Need = [{string.Join(", ", v.NeedRow)}]");
        sb.AppendLine();

        // Step 2
        if (v.RequestLeqNeed)
        {
            string step2Icon = v.RequestLeqAvailable ? "✓" : "✗";
            sb.AppendLine($"Step 2: Request ≤ Available?  {step2Icon}");
            sb.AppendLine($"  Req   = [{string.Join(", ", v.RequestVector)}]");
            sb.AppendLine($"  Avail = [{string.Join(", ", v.AvailableVector)}]");
            sb.AppendLine();
        }

        // Step 3
        if (v.RequestLeqNeed && v.RequestLeqAvailable)
        {
            string step3Icon = v.IsSafe ? "✓" : "✗";
            sb.AppendLine($"Step 3: Safety Check  {step3Icon}");

            if (v.IsSafe && v.SafeSequence.Length > 0)
            {
                string seq = string.Join(", ", v.SafeSequence.Select(i =>
                    i < v.ThreadLabels.Length ? v.ThreadLabels[i] : $"T{i}"));
                sb.AppendLine($"  Safe Sequence: ⟨{seq}⟩");
            }
            else if (!v.IsSafe)
            {
                sb.AppendLine("  UNSAFE STATE — REQUEST DENIED");
            }
            sb.AppendLine();
        }

        sb.AppendLine(v.Granted ? "▶ GRANTED" : "▶ DENIED");

        ValidationText = sb.ToString();

        // Highlight rows
        for (int t = 0; t < Rows.Count && t < v.ThreadCanFinish.Length; t++)
        {
            Rows[t].CanFinish = v.ThreadCanFinish[t];
            Rows[t].IsHighlighted = Rows[t].ThreadLabel == v.ThreadLabel;
        }
    }

    public void ClearValidation()
    {
        HasValidation = false;
        ValidationText = "";
        foreach (var row in Rows)
        {
            row.CanFinish = false;
            row.IsHighlighted = false;
        }
    }

    private static int[] ExtractRow(int[,] matrix, int row, int cols)
    {
        int[] result = new int[cols];
        for (int c = 0; c < cols; c++) result[c] = matrix[row, c];
        return result;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
