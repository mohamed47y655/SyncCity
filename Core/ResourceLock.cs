namespace SyncCity.Core
{
    /// <summary>
    /// Wraps a mutex with cooperative cancellation so a waiting worker can be
    /// aborted cleanly.
    /// </summary>
    public sealed class ResourceLock : IDisposable
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(75);

        private readonly Mutex _mutex = new(false);
        private bool _disposed;

        public ResourceLock(int buildingId) => BuildingId = buildingId;

        public int BuildingId { get; }
        public volatile int OwnerCarId = -1;

        public void Acquire(int carId, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                if (_mutex.WaitOne(PollInterval))
                {
                    OwnerCarId = carId;
                    return;
                }
            }

            ct.ThrowIfCancellationRequested();
        }

        public void Release()
        {
            OwnerCarId = -1;

            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _mutex.Dispose();
            _disposed = true;
        }
    }
}
