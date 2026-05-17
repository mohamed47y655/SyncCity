using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SyncCity.Core;
using SyncCity.Models;
using SyncCity.Services;
using SyncCity.ViewModels;

namespace SyncCity.Views
{
    public partial class SyncCityView : UserControl
    {
        private const double CameraHeight = 38.0;
        private const double CameraDistance = 34.0;
        private const double PickRadiusPixels = 42.0;

        private readonly SimulationEngine _engine;
        private readonly LiveMonitorEngine _liveEngine;
        private readonly AiAnalysisService _aiService;
        private readonly DispatcherTimer _sceneTimer;
        private readonly HelixSceneManager _scene;
        private readonly SimulationState _state;
        private readonly MainViewModel _vm;
        private double _animationSeconds;
        private int _requeryCounter;

        public SyncCityView()
        {
            _state = SimulationState.CreateDefault();
            _engine = new SimulationEngine(_state);
            _liveEngine = new LiveMonitorEngine(_state);
            _aiService = new AiAnalysisService();
            _vm = new MainViewModel(_state);

            InitializeComponent();

            _vm.StartCommand = new RelayCommand(ToggleSimulation);
            _vm.SpawnCarCommand = new RelayCommand(InjectCircularWaitPair, () => !_vm.IsDeadlocked && _vm.IsSimulationMode);
            _vm.KillCarCommand = new RelayCommand(KillSelectedThread, () => (_vm.IsRunning || _engine.IsPaused) && _vm.SelectedCarId >= 0 && _vm.IsSimulationMode);
            _vm.ResetCommand = new RelayCommand(ResetSimulation, () => _vm.IsSimulationMode);
            
            _vm.RefreshProcessesCommand = new RelayCommand(RefreshProcesses);
            _vm.LaunchCompanionCommand = new RelayCommand(LaunchCompanion);
            _vm.PropertyChanged += Vm_PropertyChanged;

            DataContext = _vm;

            HelixView.Camera = BuildCamera();

            _scene = new HelixSceneManager(HelixView);
            _scene.AddBuildings(_state.Buildings.Values);

            // Setup RAG panel
            RagPanelControl.SetState(_state);

            // Setup Strategy panel
            StrategyPanelControl.StrategyChanged += strategy =>
            {
                _engine.ActiveStrategy = strategy;
            };
            StrategyPanelControl.AutoRecoveryChanged += enabled =>
            {
                _engine.AutoRecoveryEnabled = enabled;
            };

            // Setup AI panel
            InitializeAi();
            AiPanelControl.Initialize(_aiService, _state, _engine.Detector, _engine.Bankers, id =>
            {
                _engine.KillCar(id);
                _vm.Refresh();
            });

            // Setup Thread Spawner
            ThreadSpawnerControl.SetResources(_state.Buildings.Values);
            ThreadSpawnerControl.SpawnRequested += (actions, label) =>
            {
                // Ensure the engine is at least started (not necessarily running)
                if (!_engine.IsPaused && !_vm.IsRunning)
                    EnsureEngineStarted();

                _engine.SpawnCustomThread(actions, label);

                // Force immediate UI refresh on all panels
                ForceFullUiRefresh();

                // Auto-clear spawner fields so user can build the next thread immediately
                ThreadSpawnerControl.ClearActions();
            };

            // Setup Banker's Matrix Panel
            BankerMatrixControl.SubscribeToEngine(_engine.Bankers);

            _engine.DeadlockDetected += _ => DispatchUiRefresh();
            _engine.DeadlockResolved += DispatchUiRefresh;

            _sceneTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            _sceneTimer.Tick += SceneTimer_Tick;
            Loaded += (_, _) =>
            {
                _sceneTimer.Start();
                if (_vm.IsRunning && _vm.IsSimulationMode) _engine.Start();
            };

            Unloaded += (_, _) =>
            {
                _sceneTimer.Stop();
                if (_vm.IsRunning && _vm.IsSimulationMode) _engine.Stop();
                _liveEngine.StopMonitoring();
            };
        }

        private void InitializeAi()
        {
            string? key = ApiKeyStore.Load();
            if (!string.IsNullOrWhiteSpace(key))
            {
                _aiService.Initialize(key);
            }
        }

        private static PerspectiveCamera BuildCamera() =>
            new()
            {
                Position = new Point3D(0, CameraHeight, CameraDistance),
                LookDirection = new Vector3D(0, -CameraHeight, -CameraDistance),
                UpDirection = new Vector3D(0, 1, 0),
                FieldOfView = 44,
                NearPlaneDistance = 0.1,
                FarPlaneDistance = 500,
            };

        private void DispatchUiRefresh()
        {
            try
            {
                Dispatcher.BeginInvoke(_vm.Refresh);
            }
            catch { }
        }

        private void HelixView_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            Point clickPoint = e.GetPosition(HelixView);
            int bestThreadId = -1;
            double bestDistance = double.MaxValue;

            foreach (Car thread in _state.Cars.Values.Where(t => t.State != CarState.Dead))
            {
                var worldPosition = new Point3D(thread.PositionX, 0.55, thread.PositionZ);
                Point screenPoint = HelixToolkit.Wpf.Viewport3DHelper.Point3DtoPoint2D(HelixView.Viewport, worldPosition);

                double distance = (screenPoint - clickPoint).Length;
                if (distance < PickRadiusPixels && distance < bestDistance)
                {
                    bestDistance = distance;
                    bestThreadId = thread.Id;
                }
            }

            _vm.SelectedCarId = bestThreadId;
            CommandManager.InvalidateRequerySuggested();
        }

        private void InjectCircularWaitPair()
        {
            // Ensure engine is at least started (not necessarily running)
            if (!_engine.IsPaused && !_vm.IsRunning)
                EnsureEngineStarted();

            _engine.SpawnCar();

            // Force immediate UI refresh on all panels
            ForceFullUiRefresh();
        }

        /// <summary>
        /// Starts the engine if it's fully stopped (not paused).
        /// Used by spawn commands to auto-boot without toggling pause.
        /// </summary>
        private void EnsureEngineStarted()
        {
            if (_vm.IsSimulationMode && !_vm.IsRunning && !_engine.IsPaused)
            {
                _engine.Start();
                _vm.Refresh();
                CommandManager.InvalidateRequerySuggested();
            }
        }

        /// <summary>
        /// Forces an immediate refresh of ALL UI panels: ViewModel metrics,
        /// RAG graph, Coffman conditions, Banker's matrix, and command states.
        /// Called after any spawn/kill action so the user sees instant feedback.
        /// </summary>
        private void ForceFullUiRefresh()
        {
            _vm.Refresh();
            RagPanelControl.RefreshGraph();

            var coffman = _engine.Detector.LatestCoffmanState;
            CoffmanPanelControl.Update(coffman);

            try
            {
                var bankerSnap = _engine.Bankers.GetSnapshot();
                BankerMatrixControl.UpdateFromSnapshot(bankerSnap);
            }
            catch { }

            CommandManager.InvalidateRequerySuggested();
        }

        private void KillSelectedThread()
        {
            int selectedThreadId = _vm.SelectedCarId;
            if (selectedThreadId < 0) return;

            _engine.KillCar(selectedThreadId);
            _vm.SelectedCarId = -1;
            ForceFullUiRefresh();
        }

        /// <summary>
        /// Full destructive reset: stops engine, clears all threads/locks,
        /// wipes 3D scene, resets all panels to initial state.
        /// </summary>
        private void ResetSimulation()
        {
            // 1. Stop engine (cancels all threads, releases locks, clears Cars)
            _engine.Stop();

            // 2. Clear selection
            _vm.SelectedCarId = -1;

            // 3. Clear 3D scene — remove thread visuals, keep buildings
            _scene.ClearThreadVisuals(_state);

            // 4. Clear thread spawner input
            ThreadSpawnerControl.ClearActions();

            // 5. Clear stale detector snapshots so ForceFullUiRefresh reads null
            _engine.Detector.LatestCoffmanState = null;
            _engine.Detector.LatestEdges = null;

            // 6. Force refresh all panels (Coffman gets null → all indicators inactive)
            ForceFullUiRefresh();
        }

        private void SceneTimer_Tick(object? sender, EventArgs e)
        {
            _animationSeconds += _sceneTimer.Interval.TotalSeconds;
            _scene.Refresh(_state, _vm.SelectedCarId, _animationSeconds);
            _vm.Refresh();

            // Refresh panels every ~6 frames
            _requeryCounter++;
            if (_requeryCounter >= 6)
            {
                _requeryCounter = 0;
                RagPanelControl.RefreshGraph();

                // Update Coffman panel
                var coffman = _engine.Detector.LatestCoffmanState;
                CoffmanPanelControl.Update(coffman);

                // Update Banker's state display + matrix panel
                try
                {
                    var bankerSnap = _engine.Bankers.GetSnapshot();
                    if (_engine.ActiveStrategy == DeadlockStrategy.BankersAvoidance)
                        StrategyPanelControl.UpdateBankerState(bankerSnap);
                    BankerMatrixControl.UpdateFromSnapshot(bankerSnap);
                }
                catch { }

                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void ToggleSimulation()
        {
            if (_vm.IsRunning)
            {
                // PAUSE: freeze threads without destroying state
                if (_vm.IsLiveMonitorMode)
                {
                    _liveEngine.StopMonitoring();
                }
                else
                {
                    _engine.Pause();
                }
            }
            else if (_engine.IsPaused)
            {
                // RESUME: unfreeze paused threads
                _engine.Resume();
            }
            else
            {
                // FRESH START
                if (_vm.IsLiveMonitorMode)
                {
                    if (_vm.SelectedProcess != null)
                    {
                        try
                        {
                            if (System.Threading.EventWaitHandle.TryOpenExisting("SyncCity_DemoStart", out var startEvent))
                            {
                                startEvent.Reset();
                                startEvent.Set();
                                startEvent.Dispose();
                            }
                        }
                        catch { }
                        
                        _liveEngine.StartMonitoring(_vm.SelectedProcess.ProcessId);
                    }
                }
                else
                {
                    _engine.Start();
                }
            }

            _vm.Refresh();
            CommandManager.InvalidateRequerySuggested();
        }



        // ---------------------------------------------------------------
        // Mode switching
        // ---------------------------------------------------------------

        private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.IsLiveMonitorMode) 
                or nameof(MainViewModel.IsSimulationMode))
            {
                // Stop any running mode when switching
                if (_vm.IsRunning) ToggleSimulation();
                if (_vm.IsLiveMonitorMode) RefreshProcesses();
            }
        }

        private void RefreshProcesses()
        {
            _vm.AvailableProcesses.Clear();
            var processes = Process.GetProcesses()
                .Where(p => p.SessionId == Process.GetCurrentProcess().SessionId)
                .OrderBy(p => p.ProcessName)
                .ToList();
                
            foreach (var p in processes)
            {
                _vm.AvailableProcesses.Add(new ProcessInfo { ProcessId = p.Id, ProcessName = p.ProcessName });
            }
        }

        private async void LaunchCompanion()
        {
            try
            {
                string wpfDir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location)!;
                string projectRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(wpfDir, "..", "..", ".."));
                string exePath = System.IO.Path.Combine(projectRoot, "CompanionDemo", "bin", "Debug", "net10.0", "SyncCity.CompanionDemo.exe");
                
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    CreateNoWindow = false
                };
                
                Process demoProcess = Process.Start(psi);
                if (demoProcess != null)
                {
                    int targetPid = demoProcess.Id;
                    await Task.Delay(500);
                    RefreshProcesses();
                    var targetInfo = _vm.AvailableProcesses.FirstOrDefault(p => p.ToString().Contains(targetPid.ToString()));
                    if (targetInfo != null)
                    {
                        _vm.SelectedProcess = targetInfo;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to launch companion: {ex.Message}");
            }
        }
    }

    public class InverseBooleanConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is bool b)
                return !b;
            return false;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is bool b)
                return !b;
            return false;
        }
    }
}
