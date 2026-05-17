using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using SyncCity.Core.Memory;
using SyncCity.Core.Memory.Strategies;
using SyncCity.Models;

namespace SyncCity.ViewModels;

public record MemoryScenarioPreset(string Name, string Sequence);

public sealed class MemoryMatrixViewModel : INotifyPropertyChanged
{
    private readonly MemoryEngine _engine;
    private readonly DispatcherTimer _timer;
    private readonly SyncCity.Services.AiAnalysisService _aiService;

    public ObservableCollection<IPageReplacementAlgorithm> AvailableAlgorithms { get; } = new();
    
    private IPageReplacementAlgorithm _selectedAlgorithm;
    public IPageReplacementAlgorithm SelectedAlgorithm
    {
        get => _selectedAlgorithm;
        set
        {
            if (Set(ref _selectedAlgorithm, value))
            {
                _engine.SetAlgorithm(value);
            }
        }
    }

    private int _totalFrames = 4;
    public int TotalFrames
    {
        get => _totalFrames;
        set
        {
            if (Set(ref _totalFrames, value))
            {
                // Restart simulation if slider changes
                _engine.ResizeMemory(value);
            }
        }
    }

    private string _newReferenceString = "1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5";
    public string NewReferenceString
    {
        get => _newReferenceString;
        set => Set(ref _newReferenceString, value);
    }

    private string _currentPageInput = "";
    public string CurrentPageInput
    {
        get => _currentPageInput;
        set => Set(ref _currentPageInput, value);
    }

    public ObservableCollection<MemoryScenarioPreset> AvailablePresets { get; } = new();

    private MemoryScenarioPreset? _selectedPreset;
    public MemoryScenarioPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (Set(ref _selectedPreset, value) && value != null)
            {
                if (value.Name != "Custom (Manual Input)")
                {
                    NewReferenceString = value.Sequence;
                }
            }
        }
    }

    // Engine exposed properties
    public ObservableCollection<Frame> RAM { get; } = new();
    public ObservableCollection<MemoryRequest> RequestHistory { get; } = new();

    public int TotalRequests => _engine.TotalRequests;
    public int PageHits => _engine.PageHits;
    public int PageFaults => _engine.PageFaults;
    public double PageFaultRate => _engine.PageFaultRate;

    private bool _isRunning;
    public bool IsRunning { get => _isRunning; set => Set(ref _isRunning, value); }

    // Commands
    public ICommand PlayPauseCommand { get; }
    public ICommand StepCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand InjectPagesCommand { get; }
    public ICommand AnalyzeCommand { get; }
    public ICommand AddPageCommand { get; }

    private string _aiAnalysisText = "Ready for AI Analysis.";
    public string AiAnalysisText { get => _aiAnalysisText; set => Set(ref _aiAnalysisText, value); }

    private bool _isAnalyzing;
    public bool IsAnalyzing { get => _isAnalyzing; set => Set(ref _isAnalyzing, value); }

    private readonly ObservableCollection<int> _originalReferenceSequence = new();

    public MemoryMatrixViewModel()
    {
        AvailablePresets.Add(new MemoryScenarioPreset("Custom (Manual Input)", ""));
        AvailablePresets.Add(new MemoryScenarioPreset("Belady's Anomaly (FIFO Trap)", "1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5"));
        AvailablePresets.Add(new MemoryScenarioPreset("LRU Worst Case (Thrashing)", "1, 2, 3, 4, 1, 2, 3, 4"));
        AvailablePresets.Add(new MemoryScenarioPreset("High Locality of Reference", "1, 1, 2, 2, 3, 3, 3, 1, 1, 2"));

        _selectedPreset = AvailablePresets[0]; // Set Custom as default
        NewReferenceString = _selectedPreset.Sequence;

        AvailableAlgorithms.Add(new FifoReplacementStrategy());
        AvailableAlgorithms.Add(new LruReplacementStrategy());
        AvailableAlgorithms.Add(new OptimalReplacementStrategy());

        _selectedAlgorithm = AvailableAlgorithms[0];
        _engine = new MemoryEngine(_selectedAlgorithm, TotalFrames);
        _engine.SimulationUpdated += SyncCollections;
        _engine.RequestProcessed += OnRequestProcessed;

        _aiService = new SyncCity.Services.AiAnalysisService();
        string? key = SyncCity.Services.ApiKeyStore.Load();
        if (!string.IsNullOrWhiteSpace(key))
        {
            _aiService.Initialize(key);
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
        _timer.Tick += (s, e) => 
        {
            if (_engine.IsFinished) 
            {
                TogglePlayPause();
            }
            else
            {
                _engine.Tick();
            }
        };

        PlayPauseCommand = new RelayCommand<object>(_ => TogglePlayPause());
        StepCommand = new RelayCommand<object>(_ => Step(), _ => !IsRunning);
        ResetCommand = new RelayCommand<object>(_ => ResetSimulation());
        InjectPagesCommand = new RelayCommand<object>(_ => InjectSequence());
        AnalyzeCommand = new RelayCommand<object>(_ => AnalyzeSimulationAsync(), _ => !IsAnalyzing);
        AddPageCommand = new RelayCommand<object>(_ => AddPage());

        InjectSequence();
    }

    private void TogglePlayPause()
    {
        IsRunning = !IsRunning;
        if (IsRunning) _timer.Start();
        else _timer.Stop();
    }

    private void Step()
    {
        if (!_engine.IsFinished) _engine.Tick();
    }

    private void AddPage()
    {
        if (int.TryParse(CurrentPageInput?.Trim(), out int pageId))
        {
            if (string.IsNullOrWhiteSpace(NewReferenceString))
            {
                NewReferenceString = pageId.ToString();
            }
            else
            {
                NewReferenceString += $", {pageId}";
            }
            CurrentPageInput = "";
        }
    }

    private void ResetSimulation()
    {
        if (IsRunning) TogglePlayPause();
        _engine.Reset();
        RequestHistory.Clear();
        
        SelectedPreset = AvailablePresets[0];
        NewReferenceString = string.Empty;
        CurrentPageInput = string.Empty;
        
        InjectSequence(); // Reload current string
    }

    private void InjectSequence()
    {
        var parts = NewReferenceString.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var sequence = new System.Collections.Generic.List<int>();
        foreach (var p in parts)
        {
            if (int.TryParse(p, out int pageId))
            {
                sequence.Add(pageId);
            }
        }
        
        _originalReferenceSequence.Clear();
        foreach (var s in sequence) _originalReferenceSequence.Add(s);

        _engine.SetReferenceString(sequence);
        SyncCollections();
    }

    private async void AnalyzeSimulationAsync()
    {
        if (!_aiService.IsReady)
        {
            AiAnalysisText = "⚠ AI not initialized. Please set your Gemini API key in the SyncCity settings.";
            return;
        }

        IsAnalyzing = true;
        AiAnalysisText = "The AI is analyzing the Memory Matrix and calculating thrashing risks... Please wait.";

        try
        {
            string result = await _aiService.AnalyzeMemoryPagingAsync(
                _selectedAlgorithm.Name,
                TotalFrames,
                PageFaultRate,
                _originalReferenceSequence,
                RequestHistory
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
        RAM.Clear();
        foreach (var frame in _engine.PhysicalMemory)
        {
            RAM.Add(frame);
        }

        OnPropertyChanged(nameof(TotalRequests));
        OnPropertyChanged(nameof(PageHits));
        OnPropertyChanged(nameof(PageFaults));
        OnPropertyChanged(nameof(PageFaultRate));
    }

    private void OnRequestProcessed(MemoryRequest req)
    {
        RequestHistory.Add(req);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
