using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Threading.Tasks;
using SyncCity.Models;

namespace SyncCity.Core
{
    /// <summary>
    /// Live Monitor Engine that replicates the exact same visual behavior
    /// as SimulationEngine by using real CarThread workers with ResourceLocks.
    /// It reads the phase from the CompanionDemo shared memory and mirrors
    /// the deadlock sequence using the same movement/locking code.
    /// </summary>
    public class LiveMonitorEngine
    {
        public SimulationState State { get; }
        private CancellationTokenSource? _cts;
        private int _monitoredPid;

        private const string SharedMapName = "SyncCity_SharedState";

        // Use the same two buildings as the demo: MUTEX-A (0) and MUTEX-B (1)
        private const int BldgA = 0;
        private const int BldgB = 1;

        private ResourceLock[]? _locks;
        private DeadlockDetector? _detector;
        private bool _workersStarted;

        public LiveMonitorEngine(SimulationState state)
        {
            State = state;
        }

        public void StartMonitoring(int pid)
        {
            _monitoredPid = pid;
            _workersStarted = false;
            State.ResetRuntimeFlags();
            State.IsRunning = true;

            // Create resource locks for all buildings (same as SimulationEngine)
            int maxId = 0;
            foreach (var id in State.Buildings.Keys)
                if (id >= maxId) maxId = id + 1;
            _locks = new ResourceLock[maxId];
            for (int i = 0; i < maxId; i++)
                _locks[i] = new ResourceLock(i);

            // Start deadlock detector (same as SimulationEngine)
            _detector = new DeadlockDetector(State);
            _detector.Start();

            _cts = new CancellationTokenSource();
            Task.Run(() => MonitorLoop(_cts.Token));
        }

        public void StopMonitoring()
        {
            _cts?.Cancel();
            _detector?.Stop();
            _detector?.Dispose();
            _detector = null;

            if (_locks != null)
            {
                foreach (var l in _locks) l.Dispose();
                _locks = null;
            }

            _workersStarted = false;
            State.ResetRuntimeFlags();
        }

        private async Task MonitorLoop(CancellationToken token)
        {
            // Wait for the CompanionDemo to write Phase 1 (approaching)
            // Then spawn CarThread workers exactly like SimulationEngine does

            while (!token.IsCancellationRequested)
            {
                byte phase = ReadPhase();

                // Once we see Phase 1 or higher, spawn the workers
                if (phase >= 1 && !_workersStarted)
                {
                    _workersStarted = true;
                    SpawnDeadlockPair(token);
                }

                // Check if demo process is still alive
                if (_monitoredPid > 0)
                {
                    try { Process.GetProcessById(_monitoredPid); }
                    catch { break; }
                }

                try { await Task.Delay(200, token); }
                catch (OperationCanceledException) { break; }
            }
        }

        private byte ReadPhase()
        {
            try
            {
                using var mmf = MemoryMappedFile.OpenExisting(SharedMapName);
                using var acc = mmf.CreateViewAccessor();
                return acc.ReadByte(0);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Spawns a deadlock pair using the EXACT same code path as SimulationEngine.SpawnCar().
        /// Two CarThread workers with reversed routes + a DeadlockPairCoordinator.
        /// </summary>
        private void SpawnDeadlockPair(CancellationToken masterToken)
        {
            if (_locks == null) return;

            var coordinator = new DeadlockPairCoordinator(participantCount: 2);

            // Car 0: route [A, B] — goes to MUTEX-A first, then MUTEX-B
            SpawnWorker(0, new[] { BldgA, BldgB }, coordinator, masterToken);

            // Car 1: route [B, A] — goes to MUTEX-B first, then MUTEX-A
            SpawnWorker(1, new[] { BldgB, BldgA }, coordinator, masterToken);
        }

        private void SpawnWorker(int carId, int[] route, DeadlockPairCoordinator coordinator, CancellationToken masterToken)
        {
            if (_locks == null) return;

            // Use the same palette as SimulationEngine
            float r, g, b;
            if (carId == 0) { r = 0.20f; g = 0.80f; b = 1.00f; }      // Blue
            else            { r = 0.10f; g = 0.95f; b = 0.85f; }       // Cyan

            // Spawn near the first building (same as SimulationEngine.CreateSpawnPoint)
            var firstBldg = State.Buildings[route[0]];
            float startX = firstBldg.WorldX * 0.25f;
            float startZ = firstBldg.WorldZ * 0.25f;

            var car = new Car(carId, r, g, b)
            {
                PositionX = startX,
                PositionZ = startZ,
                Route = route,
            };

            State.Cars[carId] = car;

            var cts = CancellationTokenSource.CreateLinkedTokenSource(masterToken);
            var worker = new CarThread(car, State, _locks, canAcquire: null, coordinator);

            Task.Factory.StartNew(
                () => worker.Run(cts.Token),
                cts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }
    }
}
