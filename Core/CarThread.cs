using SyncCity.Models;

namespace SyncCity.Core
{
    /// <summary>
    /// Executes one deterministic hold-and-wait sequence on a dedicated OS thread.
    /// Supports both the legacy 2-resource route AND custom ThreadAction sequences.
    /// Optionally gates resource acquisition through a Banker's Algorithm predicate.
    /// </summary>
    internal sealed class CarThread
    {
        private const float ArrivalDistance = 0.85f;
        private const float MovementStep = 0.16f;
        private static readonly TimeSpan BetweenAcquisitionsDelay = TimeSpan.FromMilliseconds(350);
        private static readonly TimeSpan CriticalSectionDelay = TimeSpan.FromMilliseconds(1600);
        private static readonly TimeSpan MovementTick = TimeSpan.FromMilliseconds(40);
        private static readonly TimeSpan PostCycleDelay = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan BankerRetryDelay = TimeSpan.FromMilliseconds(300);

        private readonly Car _car;
        private readonly ResourceLock[] _locks;
        private readonly DeadlockPairCoordinator? _pairCoordinator;
        private readonly SimulationState _state;
        private readonly Func<int, int, bool>? _canAcquire;
        private readonly List<ThreadAction>? _customActions;
        private readonly ManualResetEventSlim? _pauseGate;

        public CarThread(Car car, SimulationState state, ResourceLock[] locks,
                         Func<int, int, bool>? canAcquire = null,
                         DeadlockPairCoordinator? pairCoordinator = null,
                         List<ThreadAction>? customActions = null,
                         ManualResetEventSlim? pauseGate = null)
        {
            _car = car;
            _state = state;
            _locks = locks;
            _canAcquire = canAcquire;
            _pairCoordinator = pairCoordinator;
            _customActions = customActions;
            _pauseGate = pauseGate;
        }

        public void Run(CancellationToken ct)
        {
            try
            {
                if (_customActions is { Count: > 0 })
                {
                    RunCustomActions(ct);
                }
                else
                {
                    RunLegacyRoute(ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                foreach (int resourceId in _car.SnapshotHeldLockIds())
                {
                    ReleaseLock(resourceId);
                }

                _car.WaitingForBuildingId = -1;
                _car.State = CarState.Dead;
            }
        }

        // ───────────────────── Custom action execution ─────────────────────

        private void RunCustomActions(CancellationToken ct)
        {
            _car.State = CarState.Driving;

            foreach (var action in _customActions!)
            {
                ct.ThrowIfCancellationRequested();

                switch (action.Type)
                {
                    case ThreadActionType.RequestMutex:
                        MoveToward(action.ResourceId, ct);
                        AcquireResource(action.ResourceId, ct);
                        break;

                    case ThreadActionType.ReleaseMutex:
                        ReleaseLock(action.ResourceId);
                        _car.State = CarState.Driving;
                        break;

                    case ThreadActionType.Wait:
                        SleepCancellable(TimeSpan.FromMilliseconds(action.WaitMs), ct);
                        break;
                }
            }

            // Hold for a moment so user can observe the final state
            SleepCancellable(CriticalSectionDelay, ct);
        }

        // ───────────────────── Legacy 2-resource route ─────────────────────

        private void RunLegacyRoute(CancellationToken ct)
        {
            if (_car.Route.Length < 2)
            {
                return;
            }

            int firstResourceId = _car.Route[0];
            int secondResourceId = _car.Route[1];

            _car.State = CarState.Driving;
            MoveToward(firstResourceId, ct);
            AcquireResource(firstResourceId, ct);
            SleepCancellable(BetweenAcquisitionsDelay, ct);

            _pairCoordinator?.WaitForPeer(ct);

            _car.State = CarState.Driving;
            MoveToward(secondResourceId, ct);
            AcquireResource(secondResourceId, ct);

            SleepCancellable(CriticalSectionDelay, ct);

            ReleaseLock(secondResourceId);
            ReleaseLock(firstResourceId);
            _car.State = CarState.Driving;
            SleepCancellable(PostCycleDelay, ct);
        }

        // ───────────────────── Shared helpers ─────────────────────

        private void AcquireResource(int buildingId, CancellationToken ct)
        {
            // Banker's Algorithm gate: check if granting is safe before attempting
            if (_canAcquire != null)
            {
                while (!_canAcquire(_car.Id, buildingId))
                {
                    ct.ThrowIfCancellationRequested();
                    _car.State = CarState.Denied;
                    SleepCancellable(BankerRetryDelay, ct);
                }
            }

            _car.State = CarState.Waiting;
            _car.WaitingForBuildingId = buildingId;

            _locks[buildingId].Acquire(_car.Id, ct);

            _car.WaitingForBuildingId = -1;
            _car.MarkHeldLock(buildingId);
            _car.State = CarState.Locked;
            SetBuildingLocked(buildingId, locked: true);
        }

        private void MoveToward(int buildingId, CancellationToken ct)
        {
            if (!_state.Buildings.TryGetValue(buildingId, out Building? target))
            {
                return;
            }

            float targetX = target.WorldX;
            float targetZ = target.WorldZ;

            // ── Hold-and-Wait midpoint: if this thread already holds a lock,
            // stop at the midpoint between the held resource and the requested one.
            // This makes the "blocked/waiting" state visually unambiguous.
            int[] heldIds = _car.SnapshotHeldLockIds();
            if (heldIds.Length > 0 && _state.Buildings.TryGetValue(heldIds[0], out Building? heldBuilding))
            {
                targetX = (heldBuilding.WorldX + target.WorldX) / 2.0f;
                targetZ = (heldBuilding.WorldZ + target.WorldZ) / 2.0f;
            }

            while (!ct.IsCancellationRequested)
            {
                float dx = targetX - _car.PositionX;
                float dz = targetZ - _car.PositionZ;
                float distance = MathF.Sqrt(dx * dx + dz * dz);

                if (distance <= ArrivalDistance)
                {
                    break;
                }

                _car.HeadingDegrees = MathF.Atan2(dx, dz) * (180f / MathF.PI);

                float stepScale = MathF.Min(MovementStep / distance, 1.0f);
                _car.PositionX += dx * stepScale;
                _car.PositionZ += dz * stepScale;

                SleepCancellable(MovementTick, ct);
            }
        }

        private void ReleaseLock(int buildingId)
        {
            if (!_car.HoldsLock(buildingId))
            {
                return;
            }

            _locks[buildingId].Release();
            _car.ClearHeldLock(buildingId);
            SetBuildingLocked(buildingId, locked: false);
        }

        private void SetBuildingLocked(int buildingId, bool locked)
        {
            if (_state.Buildings.TryGetValue(buildingId, out Building? building))
            {
                building.IsLocked = locked;
                building.OwnerCarId = locked ? _car.Id : -1;
            }
        }

        private void SleepCancellable(TimeSpan duration, CancellationToken ct)
        {
            // Check pause gate — if engine is paused, block here until resumed
            _pauseGate?.Wait(ct);

            if (ct.WaitHandle.WaitOne(duration))
            {
                throw new OperationCanceledException(ct);
            }
        }
    }
}
