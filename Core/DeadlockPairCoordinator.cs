namespace SyncCity.Core
{
    /// <summary>
    /// Synchronizes two workers so they both hold their first resource before
    /// trying to acquire the second one.
    /// </summary>
    internal sealed class DeadlockPairCoordinator
    {
        private readonly ManualResetEventSlim _gate = new(false);
        private readonly int _participantCount;
        private int _arrivedCount;

        public DeadlockPairCoordinator(int participantCount) => _participantCount = participantCount;

        public void WaitForPeer(CancellationToken ct)
        {
            if (Interlocked.Increment(ref _arrivedCount) >= _participantCount)
            {
                _gate.Set();
            }

            _gate.Wait(ct);
        }
    }
}
