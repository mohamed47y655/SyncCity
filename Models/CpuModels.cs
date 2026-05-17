using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SyncCity.Models;

public enum CpuProcessState
{
    New,
    Ready,
    Running,
    Waiting,
    Terminated,
    Killed
}

public sealed class CpuProcess : INotifyPropertyChanged
{
    private int _remainingTime;
    private CpuProcessState _state;
    private int? _responseTime;
    private int _arrivalTime;
    private int _burstTime;
    private int _priority;

    public int Id { get; init; }
    public string Name { get; init; }

    public int ArrivalTime
    {
        get => _arrivalTime;
        set => Set(ref _arrivalTime, value);
    }

    public int BurstTime
    {
        get => _burstTime;
        set
        {
            var oldVal = _burstTime;
            Set(ref _burstTime, value);
            if (oldVal != _burstTime && State == CpuProcessState.New)
                RemainingTime = value;
        }
    }

    public int Priority
    {
        get => _priority;
        set => Set(ref _priority, value);
    }

    public string Color { get; init; }

    public int RemainingTime
    {
        get => _remainingTime;
        set => Set(ref _remainingTime, value);
    }

    public CpuProcessState State
    {
        get => _state;
        set => Set(ref _state, value);
    }

    public int? ResponseTime
    {
        get => _responseTime;
        set => Set(ref _responseTime, value);
    }

    public int CompletionTime { get; set; }
    public int TurnaroundTime => CompletionTime - ArrivalTime;
    public int WaitingTime => TurnaroundTime - BurstTime;

    public CpuProcess(int id, int arrivalTime, int burstTime, int priority, string? name = null)
    {
        Id = id;
        _arrivalTime = arrivalTime;
        _burstTime = burstTime;
        RemainingTime = burstTime;
        _priority = priority;
        State = CpuProcessState.New;
        Color = GenerateNeonColor();
        Name = name ?? $"P{id}";
    }

    public CpuProcess Clone()
    {
        return new CpuProcess(Id, ArrivalTime, BurstTime, Priority, Name)
        {
            Color = this.Color, // Maintain same color
            RemainingTime = this.RemainingTime,
            State = this.State,
            ResponseTime = this.ResponseTime,
            CompletionTime = this.CompletionTime
        };
    }

    private static readonly Random Rnd = new();
    private static readonly string[] NeonColors = 
    {
        "#39FF14", // Neon Green
        "#FF00FF", // Neon Magenta
        "#00FFFF", // Cyan
        "#FF073A", // Neon Red
        "#FFFF00", // Neon Yellow
        "#FF9933", // Neon Orange
        "#00FF66", // Spring Green
        "#FE019A", // Hot Pink
        "#8A2BE2", // Blue Violet
        "#00BFFF"  // Deep Sky Blue
    };

    private static string GenerateNeonColor()
    {
        return NeonColors[Rnd.Next(NeonColors.Length)];
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public record GanttBlock(int ProcessId, string Color, int StartTime, int EndTime)
{
    public int Duration => EndTime - StartTime;
}

