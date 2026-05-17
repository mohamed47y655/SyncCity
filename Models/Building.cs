namespace SyncCity.Models
{
    /// <summary>
    /// Represents one mutex/resource rendered as a procedural data tower.
    /// </summary>
    public sealed class Building
    {
        private volatile bool _isLocked;
        private volatile int _ownerCarId = -1;
        private volatile int _totalInstances = 1;
        private volatile int _availableInstances = 1;
        private readonly object _instanceGate = new();

        public Building(int id, string name, float worldX, float worldZ, float height, float r = 0f, float g = 0.9f, float b = 1f)
        {
            Id = id;
            Name = name;
            WorldX = worldX;
            WorldZ = worldZ;
            Height = height;
            ColorR = r;
            ColorG = g;
            ColorB = b;
            Floors = new List<Floor>();
        }

        public float ColorR { get; set; }
        public float ColorG { get; set; }
        public float ColorB { get; set; }
        
        public List<Floor> Floors { get; }

        public class Floor
        {
            public string Name { get; set; } = string.Empty;
            public float Height { get; set; } = 1.0f;
            public float ColorR { get; set; }
            public float ColorG { get; set; }
            public float ColorB { get; set; }
        }

        public float Height { get; }
        public int Id { get; }

        public bool IsLocked
        {
            get => _isLocked;
            set => _isLocked = value;
        }

        public string Name { get; }

        public int OwnerCarId
        {
            get => _ownerCarId;
            set => _ownerCarId = value;
        }

        public float WorldX { get; }
        public float WorldZ { get; }

        /// <summary>Total instances of this resource (≥1).</summary>
        public int TotalInstances
        {
            get => _totalInstances;
            set => _totalInstances = value;
        }

        /// <summary>Currently available instances (TotalInstances − allocated).</summary>
        public int AvailableInstances
        {
            get => _availableInstances;
            set => _availableInstances = value;
        }

        /// <summary>All thread IDs currently holding an instance of this resource.</summary>
        public List<int> OwnerCarIds { get; } = new();

        /// <summary>Thread-safe: decrement available, add owner.</summary>
        public bool TryAcquireInstance(int carId)
        {
            lock (_instanceGate)
            {
                if (_availableInstances <= 0) return false;
                _availableInstances--;
                OwnerCarIds.Add(carId);
                _isLocked = true;
                _ownerCarId = carId; // last acquirer for backwards compat
                return true;
            }
        }

        /// <summary>Thread-safe: release one instance held by the given car.</summary>
        public void ReleaseInstance(int carId)
        {
            lock (_instanceGate)
            {
                OwnerCarIds.Remove(carId);
                _availableInstances = Math.Min(_availableInstances + 1, _totalInstances);
                if (OwnerCarIds.Count == 0)
                {
                    _isLocked = false;
                    _ownerCarId = -1;
                }
                else
                {
                    _ownerCarId = OwnerCarIds[^1];
                }
            }
        }
    }
}
