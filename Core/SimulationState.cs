using System.Collections.Concurrent;
using SyncCity.Models;

namespace SyncCity.Core
{
    /// <summary>
    /// Shared runtime state sampled by the WPF scene and updated by worker
    /// threads and the deadlock detector.
    /// </summary>
    public sealed class SimulationState
    {
        private int[]? _deadlockCycle;

        public ConcurrentDictionary<int, Building> Buildings { get; } = new();
        public ConcurrentDictionary<int, Car> Cars { get; } = new();

        public int[]? DeadlockCycle
        {
            get => Volatile.Read(ref _deadlockCycle);
            set => Interlocked.Exchange(ref _deadlockCycle, value);
        }

        public volatile bool IsDeadlocked;
        public volatile bool IsRunning;

        public static SimulationState CreateDefault()
        {
            const int resourceCount = 10;
            const float ringRadius = 18.0f;
            const double startAngleDegrees = 18.0;

            float[] heights =
            [
                10.5f,
                14.0f,
                12.0f,
                18.5f,
                11.5f,
                16.0f,
                13.0f,
                20.0f,
                15.0f,
                17.5f,
            ];

            var state = new SimulationState();

            for (int resourceId = 0; resourceId < resourceCount; resourceId++)
            {
                double angleRadians = (startAngleDegrees + (360.0 / resourceCount * resourceId)) * Math.PI / 180.0;
                float x = (float)(Math.Cos(angleRadians) * ringRadius);
                float z = (float)(Math.Sin(angleRadians) * ringRadius);
                float height = heights[resourceId];
                string label = $"MUTEX-{(char)('A' + resourceId)}";

                state.Buildings[resourceId] = new Building(resourceId, label, x, z, height);
            }

            return state;
        }

        public void ResetRuntimeFlags()
        {
            IsRunning = false;
            IsDeadlocked = false;
            DeadlockCycle = null;

            Cars.Clear();

            foreach (Building resource in Buildings.Values)
            {
                resource.IsLocked = false;
                resource.OwnerCarId = -1;
                resource.AvailableInstances = resource.TotalInstances;
                resource.OwnerCarIds.Clear();
            }
        }
    }
}
