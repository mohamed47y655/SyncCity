using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using SyncCity.Core;
using SyncCity.Models;

namespace SyncCity.ViewModels
{
    public sealed class MainViewModel : INotifyPropertyChanged
    {
        private readonly SimulationState _state;
        private int _activeThreads;
        private string _deadlockStatus = "READY // boot the simulator";
        private int _deadlockedThreads;
        private bool _isDeadlocked;
        private bool _isRunning;
        private bool _isPaused;
        private int _lockedResources;
        private string _resourceGraphInfo = "The detector snapshot will appear here once the simulation starts.";
        private int _selectedCarId = -1;
        private string _selectedCarInfo = "Left click a thread pulse in the viewport to inspect it.";
        private int _waitingThreads;
        private bool _isLiveMonitorMode;
        private bool _isTerminalMode;
        private bool _isSimulationMode = true;
        private ProcessInfo? _selectedProcess;

        public MainViewModel(SimulationState state)
        {
            _state = state;
            AvailableProcesses = new ObservableCollection<ProcessInfo>();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public int ActiveThreads
        {
            get => _activeThreads;
            private set => Set(ref _activeThreads, value);
        }

        public string DeadlockStatus
        {
            get => _deadlockStatus;
            private set => Set(ref _deadlockStatus, value);
        }

        public int DeadlockedThreads
        {
            get => _deadlockedThreads;
            private set => Set(ref _deadlockedThreads, value);
        }

        public bool IsDeadlocked
        {
            get => _isDeadlocked;
            private set => Set(ref _isDeadlocked, value);
        }

        public bool IsRunning
        {
            get => _isRunning;
            private set => Set(ref _isRunning, value);
        }

        public bool IsPaused
        {
            get => _isPaused;
            private set => Set(ref _isPaused, value);
        }

        public ICommand KillCarCommand { get; set; } = new RelayCommand(() => { });

        public int LockedResources
        {
            get => _lockedResources;
            private set => Set(ref _lockedResources, value);
        }

        public string ResourceGraphInfo
        {
            get => _resourceGraphInfo;
            private set => Set(ref _resourceGraphInfo, value);
        }

        public int SelectedCarId
        {
            get => _selectedCarId;
            set
            {
                if (_selectedCarId == value) return;
                _selectedCarId = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedCarId)));
                RefreshSelectedCar();
            }
        }

        public string SelectedCarInfo
        {
            get => _selectedCarInfo;
            private set => Set(ref _selectedCarInfo, value);
        }

        public ICommand SpawnCarCommand { get; set; } = new RelayCommand(() => { });
        public ICommand StartCommand { get; set; } = new RelayCommand(() => { });
        public ICommand ResetCommand { get; set; } = new RelayCommand(() => { });

        public int WaitingThreads
        {
            get => _waitingThreads;
            private set => Set(ref _waitingThreads, value);
        }

        public bool IsSimulationMode
        {
            get => _isSimulationMode;
            set => Set(ref _isSimulationMode, value);
        }

        public bool IsTerminalMode
        {
            get => _isTerminalMode;
            set => Set(ref _isTerminalMode, value);
        }

        public bool IsLiveMonitorMode
        {
            get => _isLiveMonitorMode;
            set => Set(ref _isLiveMonitorMode, value);
        }

        public ObservableCollection<ProcessInfo> AvailableProcesses { get; }

        public ProcessInfo? SelectedProcess
        {
            get => _selectedProcess;
            set => Set(ref _selectedProcess, value);
        }

        public ICommand RefreshProcessesCommand { get; set; } = new RelayCommand(() => { });
        public ICommand LaunchCompanionCommand { get; set; } = new RelayCommand(() => { });

        public void Refresh()
        {
            Car[] liveThreads = _state.Cars.Values
                .Where(thread => thread.State != CarState.Dead)
                .OrderBy(thread => thread.Id)
                .ToArray();

            ActiveThreads = liveThreads.Length;
            WaitingThreads = liveThreads.Count(thread => thread.State is CarState.Waiting or CarState.Deadlocked);
            LockedResources = _state.Buildings.Values.Count(resource => resource.IsLocked);
            DeadlockedThreads = liveThreads.Count(thread => thread.State == CarState.Deadlocked);
            IsRunning = _state.IsRunning;
            IsPaused = !_state.IsRunning && liveThreads.Length > 0 && !IsDeadlocked;
            IsDeadlocked = _state.IsDeadlocked;

            if (IsDeadlocked)
            {
                string cycle = _state.DeadlockCycle is { Length: > 0 }
                    ? string.Join(" <-> ", _state.DeadlockCycle.Select(id => $"T{id:D2}"))
                    : "cycle unresolved";
                DeadlockStatus = $"DEADLOCK DETECTED // {cycle}";
            }
            else if (IsRunning)
            {
                DeadlockStatus = "DETECTOR ACTIVE // resource graph stable";
            }
            else if (IsPaused)
            {
                DeadlockStatus = $"PAUSED // {liveThreads.Length} threads frozen — spawn more, then resume";
            }
            else
            {
                DeadlockStatus = "READY // boot the simulator";
            }

            ResourceGraphInfo = BuildGraphSnapshot(liveThreads);
            RefreshSelectedCar();
        }

        private string BuildGraphSnapshot(IEnumerable<Car> liveThreads)
        {
            var lines = new List<string>();

            foreach (Building resource in _state.Buildings.Values.OrderBy(resource => resource.Id))
            {
                string owner = resource.OwnerCarId >= 0 ? $"T{resource.OwnerCarId:D2}" : "--";
                lines.Add($"{resource.Name,-8} owner:{owner}");
            }

            lines.Add(string.Empty);

            Car[] threadArray = liveThreads.ToArray();
            if (threadArray.Length == 0)
            {
                lines.Add(_state.IsRunning
                    ? "Thread manager is preparing the next circular wait pair."
                    : "No live thread pulses.");
                return string.Join(Environment.NewLine, lines);
            }

            foreach (Car thread in threadArray)
            {
                string holds = thread.HeldLockIds.Count > 0
                    ? string.Join(",", thread.HeldLockIds.Select(id => _state.Buildings[id].Name[^1].ToString()))
                    : "--";
                string waits = thread.WaitingForBuildingId >= 0
                    ? _state.Buildings[thread.WaitingForBuildingId].Name
                    : "--";

                lines.Add($"{thread.Label,-4} {thread.State,-10} holds:{holds,-4} waits:{waits}");
            }

            return string.Join(Environment.NewLine, lines);
        }

        private void RefreshSelectedCar()
        {
            if (_selectedCarId < 0
                || !_state.Cars.TryGetValue(_selectedCarId, out Car? thread)
                || thread.State == CarState.Dead)
            {
                SelectedCarInfo = "Left click a thread pulse in the viewport to inspect it.";
                return;
            }

            string holds = thread.HeldLockIds.Count > 0
                ? string.Join(", ", thread.HeldLockIds.Select(ResolveResourceName))
                : "none";
            string waits = thread.WaitingForBuildingId >= 0
                ? ResolveResourceName(thread.WaitingForBuildingId)
                : "none";
            string route = string.Join(" -> ", thread.Route.Select(ResolveResourceName));

            SelectedCarInfo =
                $"{thread.Label}  [{thread.State}]{Environment.NewLine}" +
                $"Holds : {holds}{Environment.NewLine}" +
                $"Wants : {waits}{Environment.NewLine}" +
                $"Route : {route}{Environment.NewLine}" +
                $"Pos   : X {thread.PositionX,5:0.0}  Z {thread.PositionZ,5:0.0}";
        }

        private string ResolveResourceName(int resourceId) =>
            _state.Buildings.TryGetValue(resourceId, out Building? resource) ? resource.Name : $"R{resourceId}";

        private void Set<T>(ref T field, T value, [CallerMemberName] string propertyName = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class RelayCommand : ICommand
    {
        private readonly Func<bool>? _canExecute;
        private readonly Action _execute;

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => _execute();
    }

    public class ProcessInfo
    {
        public int ProcessId { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public override string ToString() => $"{ProcessName} ({ProcessId})";
    }
}
