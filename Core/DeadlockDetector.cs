using SyncCity.Models;

namespace SyncCity.Core
{
    /// <summary>
    /// Watches the resource-allocation graph and marks threads trapped in a
    /// circular wait. Also produces typed RAG edges and Coffman condition snapshots.
    /// </summary>
    public sealed class DeadlockDetector : IDisposable
    {
        private static readonly TimeSpan DetectionInterval = TimeSpan.FromMilliseconds(250);

        private readonly SimulationState _state;
        private CancellationTokenSource? _cts;
        private bool _disposed;
        private Task? _watchdog;

        public DeadlockDetector(SimulationState state) => _state = state;

        public event Action<int[]>? DeadlockDetected;
        public event Action? DeadlockResolved;
        public event Action<CoffmanState>? CoffmanStateChanged;
        public event Action<List<RagEdge>>? RagEdgesUpdated;

        /// <summary>When true, automatically kills the thread with fewest held locks to break cycles.</summary>
        public bool AutoRecoveryEnabled { get; set; }

        /// <summary>Callback to kill a thread by ID (injected by SimulationEngine).</summary>
        public Action<int>? KillThreadCallback { get; set; }

        /// <summary>Latest RAG edges snapshot (thread-safe read).</summary>
        public volatile List<RagEdge>? LatestEdges;

        /// <summary>Latest Coffman state snapshot (thread-safe read).</summary>
        public volatile CoffmanState? LatestCoffmanState;

        public void Start()
        {
            Stop();

            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            _watchdog = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(DetectionInterval, token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    try
                    {
                        RunDetection();
                    }
                    catch
                    {
                    }
                }
            }, token);
        }

        public void Stop()
        {
            _cts?.Cancel();
            _cts = null;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();
            _disposed = true;
        }

        private void RunDetection()
        {
            var waitingFor = new Dictionary<int, int>(capacity: 32);
            var heldBy = new Dictionary<int, int>(capacity: _state.Buildings.Count);

            foreach (Car car in _state.Cars.Values)
            {
                if (car.State == CarState.Dead)
                {
                    continue;
                }

                if (car.WaitingForBuildingId >= 0)
                {
                    waitingFor[car.Id] = car.WaitingForBuildingId;
                }
            }

            foreach (Building resource in _state.Buildings.Values)
            {
                if (resource.OwnerCarId >= 0)
                {
                    heldBy[resource.Id] = resource.OwnerCarId;
                }
            }

            var cycleCarIds = new HashSet<int>();

            foreach (int startCarId in waitingFor.Keys)
            {
                var walk = new List<int>();
                var visitIndex = new Dictionary<int, int>();
                int currentCarId = startCarId;

                while (true)
                {
                    if (visitIndex.TryGetValue(currentCarId, out int cycleStartIndex))
                    {
                        for (int index = cycleStartIndex; index < walk.Count; index++)
                        {
                            cycleCarIds.Add(walk[index]);
                        }

                        break;
                    }

                    visitIndex[currentCarId] = walk.Count;
                    walk.Add(currentCarId);

                    if (!waitingFor.TryGetValue(currentCarId, out int wantedResourceId))
                    {
                        break;
                    }

                    if (!heldBy.TryGetValue(wantedResourceId, out currentCarId))
                    {
                        break;
                    }
                }
            }

            bool foundDeadlock = cycleCarIds.Count > 0;
            bool wasDeadlocked = _state.IsDeadlocked;

            _state.IsDeadlocked = foundDeadlock;
            _state.DeadlockCycle = foundDeadlock ? cycleCarIds.OrderBy(id => id).ToArray() : null;

            foreach (Car car in _state.Cars.Values)
            {
                if (car.State == CarState.Dead)
                {
                    continue;
                }

                bool inCycle = cycleCarIds.Contains(car.Id);

                if (inCycle)
                {
                    car.State = CarState.Deadlocked;
                    continue;
                }

                if (car.State == CarState.Deadlocked)
                {
                    car.State = car.WaitingForBuildingId >= 0
                        ? CarState.Waiting
                        : car.HasHeldLocks ? CarState.Locked : CarState.Driving;
                }
            }

            if (foundDeadlock && !wasDeadlocked)
            {
                DeadlockDetected?.Invoke(cycleCarIds.OrderBy(id => id).ToArray());
            }

            if (!foundDeadlock && wasDeadlocked)
            {
                DeadlockResolved?.Invoke();
            }

            // Build and publish RAG edges
            var edges = BuildRagEdges(cycleCarIds);
            LatestEdges = edges;
            RagEdgesUpdated?.Invoke(edges);

            // Build and publish Coffman state
            var coffman = CoffmanAnalyzer.Analyze(_state);
            LatestCoffmanState = coffman;
            CoffmanStateChanged?.Invoke(coffman);

            // Auto-recovery: kill thread with fewest held locks
            if (foundDeadlock && AutoRecoveryEnabled && KillThreadCallback != null)
            {
                int? victim = cycleCarIds
                    .OrderBy(id => _state.Cars.TryGetValue(id, out var c) ? c.HeldLockIds.Count : int.MaxValue)
                    .FirstOrDefault();

                if (victim.HasValue)
                {
                    KillThreadCallback(victim.Value);
                }
            }
        }

        private List<RagEdge> BuildRagEdges(HashSet<int> cycleCarIds)
        {
            var edges = new List<RagEdge>();

            foreach (Car car in _state.Cars.Values)
            {
                if (car.State == CarState.Dead) continue;
                bool inCycle = cycleCarIds.Contains(car.Id);

                // Assignment edges: Resource → Thread (for each held lock)
                foreach (int heldId in car.SnapshotHeldLockIds())
                {
                    edges.Add(new RagEdge(
                        heldId, false,
                        car.Id, true,
                        RagEdgeType.Assignment,
                        inCycle));
                }

                // Request edges: Thread → Resource (if waiting)
                if (car.WaitingForBuildingId >= 0)
                {
                    edges.Add(new RagEdge(
                        car.Id, true,
                        car.WaitingForBuildingId, false,
                        RagEdgeType.Request,
                        inCycle));
                }
            }

            return edges;
        }
    }
}
