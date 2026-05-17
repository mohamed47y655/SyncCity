using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SyncCity.ViewModels;

public sealed class ShellViewModel : INotifyPropertyChanged
{
    private object _currentViewModel = null!;
    
    public object CurrentViewModel
    {
        get => _currentViewModel;
        private set
        {
            _currentViewModel = value;
            OnPropertyChanged();
        }
    }
    private bool _isSidebarOpen = false;
    public bool IsSidebarOpen
    {
        get => _isSidebarOpen;
        private set
        {
            _isSidebarOpen = value;
            OnPropertyChanged();
        }
    }

    public ICommand NavigateCommand { get; }
    public ICommand ToggleSidebarCommand { get; }

    // Child ViewModels
    private readonly MainViewModel _syncCityVm;
    private readonly CpuSchedulingViewModel _cpuVm;
    private readonly MemoryMatrixViewModel _memoryVm;
    private readonly TermiCoreViewModel _termiCoreVm;
    private readonly DeadlockSolverViewModel _solverVm;
    private readonly BankersExhibitionViewModel _exhibitionVm;

    public ShellViewModel(MainViewModel syncCityVm)
    {
        _syncCityVm = syncCityVm;
        _cpuVm      = new CpuSchedulingViewModel();
        _memoryVm   = new MemoryMatrixViewModel();
        _termiCoreVm = new TermiCoreViewModel();
        _solverVm   = new DeadlockSolverViewModel();
        _exhibitionVm = new BankersExhibitionViewModel();

        // Default route
        CurrentViewModel = _syncCityVm;

        NavigateCommand = new RelayCommand<string>(Navigate);
        ToggleSidebarCommand = new RelayCommand<object>(_ => IsSidebarOpen = !IsSidebarOpen);
    }

    private void Navigate(string? destination)
    {
        CurrentViewModel = destination switch
        {
            "SyncCity"       => _syncCityVm,
            "CpuArena"       => _cpuVm,
            "MemoryMatrix"   => _memoryVm,
            "TermiCore"      => _termiCoreVm,
            "DeadlockSolver" => _solverVm,
            "Exhibition"     => _exhibitionVm,
            _                => _syncCityVm
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke((T?)parameter) ?? true;
    public void Execute(object? parameter) => _execute((T?)parameter);
}
