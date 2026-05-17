using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SyncCity.Models;

public sealed class Page : INotifyPropertyChanged
{
    public int PageId { get; init; }
    public int ProcessId { get; init; }
    
    private bool _isInMemory;
    public bool IsInMemory
    {
        get => _isInMemory;
        set => Set(ref _isInMemory, value);
    }
    
    public int LoadTime { get; set; }
    public int LastAccessTime { get; set; }
    
    public string Color => MemoryColorMap.GetColorForPage(PageId);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class Frame : INotifyPropertyChanged
{
    public int FrameNumber { get; init; }
    
    private Page? _assignedPage;
    public Page? AssignedPage
    {
        get => _assignedPage;
        set => Set(ref _assignedPage, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public record MemoryRequest(int RequestId, int PageId, bool IsPageFault)
{
    public string Color => MemoryColorMap.GetColorForPage(PageId);
}

public static class MemoryColorMap
{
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

    public static string GetColorForPage(int pageId)
    {
        // Simple hash mapped to the array length so it's consistent for a given ID
        int index = Math.Abs(pageId.GetHashCode()) % NeonColors.Length;
        return NeonColors[index];
    }
}
