using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SyncCity.Core.Deadlock;

/// <summary>
/// Represents a Resource type in the RAG with total and available instance counts.
/// </summary>
public sealed class ResourceNode : INotifyPropertyChanged
{
    private string _id = "";
    private int _totalInstances = 1;
    private int _availableInstances = 1;

    public string Id
    {
        get => _id;
        set { _id = value; OnPropertyChanged(); }
    }

    public int TotalInstances
    {
        get => _totalInstances;
        set { _totalInstances = value; OnPropertyChanged(); }
    }

    public int AvailableInstances
    {
        get => _availableInstances;
        set { _availableInstances = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// Represents a Process in the RAG with its allocation and request vectors.
/// </summary>
public sealed class ProcessNode : INotifyPropertyChanged
{
    private string _id = "";

    public string Id
    {
        get => _id;
        set { _id = value; OnPropertyChanged(); }
    }

    /// <summary>Key = ResourceId, Value = number of instances allocated</summary>
    public Dictionary<string, int> Allocation { get; } = new();

    /// <summary>Key = ResourceId, Value = number of instances requested/waiting</summary>
    public Dictionary<string, int> Request { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// Result returned by the deadlock detection algorithm.
/// </summary>
public sealed class DeadlockDetectionResult
{
    public bool IsDeadlocked { get; init; }
    public List<string> DeadlockedProcessIds { get; init; } = new();
    public string CyclePath { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;
}
