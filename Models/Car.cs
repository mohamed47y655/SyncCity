using SyncCity.Core;

namespace SyncCity.Models
{
    /// <summary>
    /// Represents one simulated OS thread. Primitive fields are updated atomically
    /// so the UI can sample them without locking.
    /// </summary>
    public sealed class Car
    {
        private const int MaxTrackableResources = sizeof(int) * 8;

        private volatile int _headingBits;
        private int _heldLockMask;
        private volatile int _stateInt = (int)CarState.Idle;
        private volatile int _waitingFor = -1;
        private volatile int _xBits;
        private volatile int _zBits;

        public Car(int id, float accentR, float accentG, float accentB)
        {
            Id = id;
            ColorR = accentR;
            ColorG = accentG;
            ColorB = accentB;
        }

        public float ColorB { get; }
        public float ColorG { get; }
        public float ColorR { get; }
        public bool HasHeldLocks => Volatile.Read(ref _heldLockMask) != 0;
        public IReadOnlyList<int> HeldLockIds => SnapshotHeldLockIds();
        public float HeadingDegrees
        {
            get => BitConverter.Int32BitsToSingle(_headingBits);
            set => _headingBits = BitConverter.SingleToInt32Bits(value);
        }

        public int Id { get; }
        private string? _label;
        public string Label
        {
            get => _label ?? $"T{Id:D2}";
            set => _label = value;
        }

        public float PositionX
        {
            get => BitConverter.Int32BitsToSingle(_xBits);
            set => _xBits = BitConverter.SingleToInt32Bits(value);
        }

        public float PositionZ
        {
            get => BitConverter.Int32BitsToSingle(_zBits);
            set => _zBits = BitConverter.SingleToInt32Bits(value);
        }

        public int[] Route { get; set; } = Array.Empty<int>();

        /// <summary>Maximum resources this thread may ever request (Banker's Algorithm).</summary>
        public int[] MaxDemand { get; set; } = [];

        /// <summary>Currently allocated resource counts (Banker's Algorithm).</summary>
        public int[] BankerAllocated { get; set; } = [];

        public CarState State
        {
            get => (CarState)_stateInt;
            set => _stateInt = (int)value;
        }

        public int WaitingForBuildingId
        {
            get => _waitingFor;
            set => _waitingFor = value;
        }

        public void ClearHeldLock(int resourceId) => UpdateHeldLock(resourceId, held: false);

        public bool HoldsLock(int resourceId)
        {
            int mask = 1 << resourceId;
            return (Volatile.Read(ref _heldLockMask) & mask) != 0;
        }

        public void MarkHeldLock(int resourceId) => UpdateHeldLock(resourceId, held: true);

        public int[] SnapshotHeldLockIds()
        {
            int snapshot = Volatile.Read(ref _heldLockMask);
            var resourceIds = new List<int>();

            for (int resourceId = 0; resourceId < MaxTrackableResources; resourceId++)
            {
                if ((snapshot & (1 << resourceId)) != 0)
                {
                    resourceIds.Add(resourceId);
                }
            }

            return resourceIds.ToArray();
        }

        private void UpdateHeldLock(int resourceId, bool held)
        {
            int mask = 1 << resourceId;

            while (true)
            {
                int snapshot = Volatile.Read(ref _heldLockMask);
                int updated = held ? snapshot | mask : snapshot & ~mask;

                if (snapshot == updated)
                {
                    return;
                }

                if (Interlocked.CompareExchange(ref _heldLockMask, updated, snapshot) == snapshot)
                {
                    return;
                }
            }
        }
    }
}
