using SyncCity.Models;
using ThreadAction = SyncCity.Models.ThreadAction;

namespace SyncCity.Core
{
    /// <summary>
    /// Deadlock handling strategy enumeration.
    /// </summary>
    public enum DeadlockStrategy
    {
        /// <summary>No prevention — pure observation mode.</summary>
        None,

        /// <summary>Detect cycles and optionally auto-recover.</summary>
        Detection,

        /// <summary>Banker's Algorithm — prevent unsafe allocations.</summary>
        BankersAvoidance
    }

    /// <summary>
    /// Coordinates worker threads, mutex resources, and the deadlock detector.
    /// </summary>
    public sealed class SimulationEngine : IDisposable
    {
        private static readonly (float R, float G, float B)[] Palette =
        {
            (0.20f, 0.80f, 1.00f),
            (0.10f, 0.95f, 0.85f),
            (0.45f, 0.75f, 1.00f),
            (0.30f, 0.95f, 0.60f),
        };

        private static readonly TimeSpan SupervisorTick = TimeSpan.FromMilliseconds(250);

        private readonly Dictionary<int, CancellationTokenSource> _carCts = new();
        private readonly Dictionary<int, Task> _carTasks = new();
        private readonly DeadlockDetector _detector;
        private readonly BankersAlgorithm _bankers;
        private readonly object _gate = new();
        private readonly Random _rng = new();
        private readonly SimulationState _state;
        private readonly ManualResetEventSlim _pauseGate = new(true); // starts un-paused
        private bool _disposed;
        private CancellationTokenSource? _managerCts;
        private Task? _managerTask;
        private int _nextCarId;
        private int _nextPairSeed;
        private bool _running;
        private bool _paused;

        public SimulationEngine(SimulationState state)
        {
            _state = state;
            _detector = new DeadlockDetector(state);
            _bankers = new BankersAlgorithm(state);
            _detector.DeadlockDetected += ids => DeadlockDetected?.Invoke(ids);
            _detector.DeadlockResolved += () => DeadlockResolved?.Invoke();
            _detector.KillThreadCallback = KillCar;
        }

        public event Action<int[]>? DeadlockDetected;
        public event Action? DeadlockResolved;

        public ResourceLock[] Locks { get; private set; } = Array.Empty<ResourceLock>();

        /// <summary>Active deadlock handling strategy.</summary>
        public DeadlockStrategy ActiveStrategy { get; set; } = DeadlockStrategy.Detection;

        /// <summary>Access to the detector for event subscriptions.</summary>
        public DeadlockDetector Detector => _detector;

        /// <summary>Access to Banker's algorithm for UI snapshots.</summary>
        public BankersAlgorithm Bankers => _bankers;

        /// <summary>Whether auto-recovery is enabled on the detector.</summary>
        public bool AutoRecoveryEnabled
        {
            get => _detector.AutoRecoveryEnabled;
            set => _detector.AutoRecoveryEnabled = value;
        }

        /// <summary>Whether the engine is currently paused (threads frozen but alive).</summary>
        public bool IsPaused => _paused;

        /// <summary>The pause gate that worker threads check. Exposed so CarThread can wait on it.</summary>
        public ManualResetEventSlim PauseGate => _pauseGate;

        public void Start()
        {
            if (_running)
            {
                // If paused, just resume
                if (_paused)
                    Resume();
                return;
            }

            // Only reset state if no threads exist (fresh start vs resume)
            if (_state.Cars.IsEmpty)
                _state.ResetRuntimeFlags();

            InitializeLocks();

            _running = true;
            _paused = false;
            _pauseGate.Set(); // ensure gate is open
            _state.IsRunning = true;

            _detector.Start();

            _managerCts = new CancellationTokenSource();
            _managerTask = Task.Factory.StartNew(
                () => RunSupervisor(_managerCts.Token),
                _managerCts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        /// <summary>
        /// Freezes all worker threads without destroying them. Threads remain alive
        /// and hold their current locks/state. New threads can still be spawned
        /// while paused — they will block at the pause gate until Resume.
        /// </summary>
        public void Pause()
        {
            if (!_running || _paused) return;

            _paused = true;
            _pauseGate.Reset(); // block all worker threads at next gate check
            _state.IsRunning = false; // UI shows as not-running

            _detector.Stop(); // stop detector while frozen

            // Stop the supervisor loop
            _managerCts?.Cancel();
            _managerCts = null;
        }

        /// <summary>
        /// Resumes a paused simulation. All frozen threads wake up and continue.
        /// </summary>
        public void Resume()
        {
            if (!_running || !_paused) return;

            _paused = false;
            _pauseGate.Set(); // unblock all worker threads
            _state.IsRunning = true;

            _detector.Start();

            // Restart supervisor
            _managerCts = new CancellationTokenSource();
            _managerTask = Task.Factory.StartNew(
                () => RunSupervisor(_managerCts.Token),
                _managerCts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        public int SpawnCar()
        {
            // Allow spawning when paused (threads will block at the gate)
            if (!_running)
            {
                return -1;
            }

            int[] resourceIds = _state.Buildings.Keys.OrderBy(id => id).ToArray();
            if (resourceIds.Length < 2)
            {
                return -1;
            }

            int firstIndex = _nextPairSeed % resourceIds.Length;
            int secondIndex = (firstIndex + 1) % resourceIds.Length;
            _nextPairSeed++;

            var coordinator = new DeadlockPairCoordinator(participantCount: 2);
            int firstThreadId = SpawnWorker([resourceIds[firstIndex], resourceIds[secondIndex]], coordinator);
            SpawnWorker([resourceIds[secondIndex], resourceIds[firstIndex]], coordinator);

            return firstThreadId;
        }

        /// <summary>
        /// Spawns a single thread with a custom action sequence defined by the user.
        /// </summary>
        public int SpawnCustomThread(List<ThreadAction> actions, string? label = null)
        {
            // Allow spawning when paused (threads will block at the gate)
            if (!_running || actions.Count == 0) return -1;

            // Derive route from request actions (for movement/position)
            int[] route = actions
                .Where(a => a.Type == ThreadActionType.RequestMutex)
                .Select(a => a.ResourceId)
                .Distinct()
                .ToArray();

            if (route.Length == 0) return -1;

            int carId = Interlocked.Increment(ref _nextCarId) - 1;
            (float r, float g, float b) = Palette[carId % Palette.Length];
            (float startX, float startZ) = CreateSpawnPoint(route[0]);

            var car = new Car(carId, r, g, b)
            {
                PositionX = startX,
                PositionZ = startZ,
                Route = route,
                Label = label ?? $"T{carId:D2}",
            };

            // Initialize Banker's metadata
            int resourceCount = _state.Buildings.Keys.DefaultIfEmpty(-1).Max() + 1;
            car.MaxDemand = new int[resourceCount];
            car.BankerAllocated = new int[resourceCount];
            foreach (int res in route)
            {
                if (res >= 0 && res < resourceCount)
                    car.MaxDemand[res] = 1;
            }

            _state.Cars[carId] = car;

            Func<int, int, bool>? canAcquire = ActiveStrategy == DeadlockStrategy.BankersAvoidance
                ? _bankers.CanGrantRequest
                : null;

            var cts = new CancellationTokenSource();
            var worker = new CarThread(car, _state, Locks, canAcquire, customActions: actions, pauseGate: _pauseGate);
            var task = Task.Factory.StartNew(
                () => worker.Run(cts.Token),
                cts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);

            task.ContinueWith(_ => OnWorkerCompleted(carId), TaskScheduler.Default);

            lock (_gate)
            {
                _carCts[carId] = cts;
                _carTasks[carId] = task;
            }

            return carId;
        }

        public void KillCar(int carId)
        {
            lock (_gate)
            {
                if (_carCts.TryGetValue(carId, out CancellationTokenSource? cts))
                {
                    cts.Cancel();
                }
            }
        }

        public void Stop()
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            _paused = false;
            _pauseGate.Set(); // unblock any paused threads so they can be cancelled
            _state.IsRunning = false;
            _state.IsDeadlocked = false;
            _state.DeadlockCycle = null;

            _managerCts?.Cancel();
            _managerCts = null;

            _detector.Stop();

            Task[] tasks;
            lock (_gate)
            {
                foreach (CancellationTokenSource cts in _carCts.Values)
                {
                    cts.Cancel();
                }

                tasks = _carTasks.Values.ToArray();
                _carCts.Clear();
                _carTasks.Clear();
            }

            try
            {
                Task.WaitAll(tasks, TimeSpan.FromSeconds(3));
            }
            catch (AggregateException)
            {
            }

            foreach (ResourceLock resourceLock in Locks)
            {
                resourceLock.Dispose();
            }

            Locks = Array.Empty<ResourceLock>();
            _state.ResetRuntimeFlags();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();
            _detector.Dispose();
            _disposed = true;
        }

        private (float X, float Z) CreateSpawnPoint(int firstResourceId)
        {
            Building resource = _state.Buildings[firstResourceId];
            float jitterX = (_rng.NextSingle() - 0.5f) * 2.5f;
            float jitterZ = (_rng.NextSingle() - 0.5f) * 2.5f;
            return (resource.WorldX * 0.25f + jitterX, resource.WorldZ * 0.25f + jitterZ);
        }

        private void InitializeLocks()
        {
            int maxResourceId = _state.Buildings.Keys.DefaultIfEmpty(-1).Max() + 1;

            // Idempotent — don't reinitialize if locks already exist and match
            if (Locks.Length == maxResourceId) return;

            Locks = new ResourceLock[maxResourceId];

            for (int resourceId = 0; resourceId < maxResourceId; resourceId++)
            {
                Locks[resourceId] = new ResourceLock(resourceId);
            }
        }

        private void OnWorkerCompleted(int carId)
        {
            lock (_gate)
            {
                _carCts.Remove(carId);
                _carTasks.Remove(carId);
            }

            _state.Cars.TryRemove(carId, out _);
        }

        private void RunSupervisor(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                // Supervisor monitors only — no auto-spawning.
                // Threads are created exclusively via the Thread Spawner UI.

                if (ct.WaitHandle.WaitOne(SupervisorTick))
                {
                    break;
                }
            }
        }

        private int SpawnWorker(int[] route, DeadlockPairCoordinator? pairCoordinator)
        {
            int carId = Interlocked.Increment(ref _nextCarId) - 1;
            (float r, float g, float b) = Palette[carId % Palette.Length];
            (float startX, float startZ) = CreateSpawnPoint(route[0]);

            var car = new Car(carId, r, g, b)
            {
                PositionX = startX,
                PositionZ = startZ,
                Route = route,
            };

            // Initialize Banker's metadata
            int resourceCount = _state.Buildings.Keys.DefaultIfEmpty(-1).Max() + 1;
            car.MaxDemand = new int[resourceCount];
            car.BankerAllocated = new int[resourceCount];
            foreach (int res in route)
            {
                if (res >= 0 && res < resourceCount)
                    car.MaxDemand[res] = 1;
            }

            _state.Cars[carId] = car;

            // Build Banker's gate predicate (only active in BankersAvoidance mode)
            Func<int, int, bool>? canAcquire = ActiveStrategy == DeadlockStrategy.BankersAvoidance
                ? _bankers.CanGrantRequest
                : null;

            var cts = new CancellationTokenSource();
            var worker = new CarThread(car, _state, Locks, canAcquire, pairCoordinator, pauseGate: _pauseGate);
            var task = Task.Factory.StartNew(
                () => worker.Run(cts.Token),
                cts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);

            task.ContinueWith(_ => OnWorkerCompleted(carId), TaskScheduler.Default);

            lock (_gate)
            {
                _carCts[carId] = cts;
                _carTasks[carId] = task;
            }

            return carId;
        }
    }
}
