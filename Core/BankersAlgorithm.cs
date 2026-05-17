using SyncCity.Models;

namespace SyncCity.Core;

/// <summary>
/// Implements the Banker's Algorithm for deadlock avoidance.
/// Supports multi-instance resources. Gates individual resource acquisitions
/// by checking if granting a request would keep the system in a safe state.
/// </summary>
public sealed class BankersAlgorithm
{
    private readonly SimulationState _state;
    private readonly object _gate = new();

    public BankersAlgorithm(SimulationState state) => _state = state;

    /// <summary>Fires after each grant/deny decision with full step-by-step details.</summary>
    public event Action<BankerValidation>? ValidationPerformed;

    /// <summary>
    /// Determines whether granting one instance of <paramref name="resourceId"/> to
    /// <paramref name="threadId"/> keeps the system in a safe state.
    /// Thread-safe: serializes calls to prevent TOCTOU races.
    /// </summary>
    public bool CanGrantRequest(int threadId, int resourceId)
    {
        lock (_gate)
        {
            return SimulateGrant(threadId, resourceId);
        }
    }

    /// <summary>
    /// Returns a snapshot of the Banker's matrices for UI display.
    /// </summary>
    public BankerState GetSnapshot()
    {
        lock (_gate)
        {
            return BuildSnapshot();
        }
    }

    /// <summary>
    /// Checks if the current allocation state is safe (without any new grant).
    /// </summary>
    public bool IsSafeState()
    {
        lock (_gate)
        {
            var (resourceIds, threadIds) = GetActiveIds();
            if (threadIds.Length == 0) return true;

            int[] available = BuildAvailable(resourceIds, threadIds);
            int[,] allocation = BuildAllocation(threadIds, resourceIds);
            int[,] need = BuildNeed(threadIds, resourceIds);

            return FindSafeSequence(available, allocation, need, threadIds.Length, resourceIds.Length, out _);
        }
    }

    // ────────────────────────────────────────────────────────────

    private bool SimulateGrant(int threadId, int resourceId)
    {
        var (resourceIds, threadIds) = GetActiveIds();
        if (threadIds.Length == 0) return true;

        int threadIndex = Array.IndexOf(threadIds, threadId);
        int resourceIndex = Array.IndexOf(resourceIds, resourceId);
        if (threadIndex < 0 || resourceIndex < 0) return true;

        int[] available = BuildAvailable(resourceIds, threadIds);
        int[,] allocation = BuildAllocation(threadIds, resourceIds);
        int[,] need = BuildNeed(threadIds, resourceIds);

        // Build request vector
        int rc = resourceIds.Length;
        int[] requestVec = new int[rc];
        requestVec[resourceIndex] = 1;

        // Build labels
        string[] threadLabels = threadIds.Select(id =>
            _state.Cars.TryGetValue(id, out var c) ? c.Label : $"T{id}").ToArray();
        string[] resourceLabels = resourceIds.Select(id =>
            _state.Buildings.TryGetValue(id, out var b) ? b.Name : $"R{id}").ToArray();

        int[] needRow = new int[rc];
        for (int r = 0; r < rc; r++) needRow[r] = need[threadIndex, r];
        int[] availCopy = (int[])available.Clone();

        // Step 1: Request <= Need
        bool requestLeqNeed = true;
        for (int r = 0; r < rc; r++)
        {
            if (requestVec[r] > need[threadIndex, r]) { requestLeqNeed = false; break; }
        }

        // Step 2: Request <= Available
        bool requestLeqAvail = true;
        for (int r = 0; r < rc; r++)
        {
            if (requestVec[r] > available[r]) { requestLeqAvail = false; break; }
        }

        bool isSafe = false;
        int[] safeSeq = [];
        bool[] canFinish = new bool[threadIds.Length];

        if (requestLeqNeed && requestLeqAvail)
        {
            // Step 3: Simulate grant and run safety check
            available[resourceIndex]--;
            allocation[threadIndex, resourceIndex]++;
            need[threadIndex, resourceIndex] = Math.Max(0, need[threadIndex, resourceIndex] - 1);

            isSafe = FindSafeSequence(available, allocation, need,
                threadIds.Length, rc, out safeSeq);

            // Determine which threads can finish (for row highlighting)
            int[] work = (int[])available.Clone();
            bool[] finished = new bool[threadIds.Length];
            bool progress = true;
            while (progress)
            {
                progress = false;
                for (int t = 0; t < threadIds.Length; t++)
                {
                    if (finished[t]) continue;
                    bool ok = true;
                    for (int r = 0; r < rc; r++)
                        if (need[t, r] > work[r]) { ok = false; break; }
                    if (ok)
                    {
                        for (int r = 0; r < rc; r++) work[r] += allocation[t, r];
                        finished[t] = true;
                        canFinish[t] = true;
                        progress = true;
                    }
                }
            }
        }

        bool granted = requestLeqNeed && requestLeqAvail && isSafe;

        // Fire validation event
        try
        {
            ValidationPerformed?.Invoke(new BankerValidation
            {
                ThreadLabel = threadIndex < threadLabels.Length ? threadLabels[threadIndex] : $"T{threadId}",
                ResourceLabel = resourceIndex < resourceLabels.Length ? resourceLabels[resourceIndex] : $"R{resourceId}",
                RequestVector = requestVec,
                NeedRow = needRow,
                AvailableVector = availCopy,
                ResourceLabels = resourceLabels,
                RequestLeqNeed = requestLeqNeed,
                RequestLeqAvailable = requestLeqAvail,
                IsSafe = isSafe,
                SafeSequence = safeSeq,
                ThreadLabels = threadLabels,
                ThreadCanFinish = canFinish,
                Granted = granted,
            });
        }
        catch { /* UI callback errors must not block simulation */ }

        return granted;
    }

    private BankerState BuildSnapshot()
    {
        var (resourceIds, threadIds) = GetActiveIds();

        string[] threadLabels = threadIds.Select(id =>
            _state.Cars.TryGetValue(id, out var c) ? c.Label : $"T{id}").ToArray();
        string[] resourceLabels = resourceIds.Select(id =>
            _state.Buildings.TryGetValue(id, out var b) ? b.Name : $"R{id}").ToArray();

        if (threadIds.Length == 0 || resourceIds.Length == 0)
        {
            return new BankerState(
                [], new int[0, 0], new int[0, 0], new int[0, 0],
                true, [], threadLabels, resourceLabels);
        }

        int[] available = BuildAvailable(resourceIds, threadIds);
        int[,] allocation = BuildAllocation(threadIds, resourceIds);
        int[,] need = BuildNeed(threadIds, resourceIds);
        int[,] maxDemand = BuildMaxDemand(threadIds, resourceIds);

        bool isSafe = FindSafeSequence(available, allocation, need,
            threadIds.Length, resourceIds.Length, out int[] safeSeq);

        return new BankerState(available, maxDemand, allocation, need,
            isSafe, safeSeq, threadLabels, resourceLabels);
    }

    private (int[] ResourceIds, int[] ThreadIds) GetActiveIds()
    {
        int[] resourceIds = _state.Buildings.Keys.OrderBy(id => id).ToArray();
        int[] threadIds = _state.Cars.Values
            .Where(c => c.State is not CarState.Dead)
            .Select(c => c.Id)
            .OrderBy(id => id)
            .ToArray();
        return (resourceIds, threadIds);
    }

    private int[] BuildAvailable(int[] resourceIds, int[] threadIds)
    {
        // Multi-instance: Available = TotalInstances − Σ allocated across all threads
        int[] available = new int[resourceIds.Length];
        for (int r = 0; r < resourceIds.Length; r++)
        {
            int totalInstances = 1;
            if (_state.Buildings.TryGetValue(resourceIds[r], out var building))
                totalInstances = building.TotalInstances;

            int totalHeld = 0;
            foreach (int tid in threadIds)
            {
                if (_state.Cars.TryGetValue(tid, out var car))
                    totalHeld += CountHeld(car, resourceIds[r]);
            }
            available[r] = Math.Max(0, totalInstances - totalHeld);
        }
        return available;
    }

    private int[,] BuildAllocation(int[] threadIds, int[] resourceIds)
    {
        int[,] alloc = new int[threadIds.Length, resourceIds.Length];
        for (int t = 0; t < threadIds.Length; t++)
        {
            if (!_state.Cars.TryGetValue(threadIds[t], out var car)) continue;
            for (int r = 0; r < resourceIds.Length; r++)
            {
                alloc[t, r] = CountHeld(car, resourceIds[r]);
            }
        }
        return alloc;
    }

    private int[,] BuildMaxDemand(int[] threadIds, int[] resourceIds)
    {
        int[,] max = new int[threadIds.Length, resourceIds.Length];
        for (int t = 0; t < threadIds.Length; t++)
        {
            if (!_state.Cars.TryGetValue(threadIds[t], out var car)) continue;

            // If explicit MaxDemand vector is set, use it
            if (car.MaxDemand.Length == resourceIds.Length)
            {
                for (int r = 0; r < resourceIds.Length; r++)
                    max[t, r] = car.MaxDemand[r];
                continue;
            }

            // Fallback: derive from route — count how many times each resource appears
            foreach (int routeRes in car.Route)
            {
                int r = Array.IndexOf(resourceIds, routeRes);
                if (r >= 0) max[t, r] = Math.Max(max[t, r], 1);
            }
        }
        return max;
    }

    private int[,] BuildNeed(int[] threadIds, int[] resourceIds)
    {
        // Need = Max − Allocation (clamped to ≥0)
        int[,] max = BuildMaxDemand(threadIds, resourceIds);
        int[,] alloc = BuildAllocation(threadIds, resourceIds);
        int[,] need = new int[threadIds.Length, resourceIds.Length];
        for (int t = 0; t < threadIds.Length; t++)
            for (int r = 0; r < resourceIds.Length; r++)
                need[t, r] = Math.Max(0, max[t, r] - alloc[t, r]);
        return need;
    }

    /// <summary>
    /// Count how many instances of a specific resource are held by a car.
    /// For single-instance resources this returns 0 or 1.
    /// </summary>
    private static int CountHeld(Car car, int resourceId)
    {
        // The bitmask approach gives 0/1; for multi-instance we also check BankerAllocated
        if (car.BankerAllocated.Length > resourceId && car.BankerAllocated[resourceId] > 0)
            return car.BankerAllocated[resourceId];
        return car.HoldsLock(resourceId) ? 1 : 0;
    }

    /// <summary>
    /// Classic Banker's safety algorithm (works for both single and multi-instance).
    /// Returns true if a safe sequence exists.
    /// </summary>
    private static bool FindSafeSequence(
        int[] available, int[,] allocation, int[,] need,
        int threadCount, int resourceCount, out int[] safeSequence)
    {
        int[] work = (int[])available.Clone();
        bool[] finish = new bool[threadCount];
        var sequence = new List<int>(threadCount);

        while (sequence.Count < threadCount)
        {
            bool found = false;
            for (int t = 0; t < threadCount; t++)
            {
                if (finish[t]) continue;

                // Can this thread finish with current work vector?
                bool canFinish = true;
                for (int r = 0; r < resourceCount; r++)
                {
                    if (need[t, r] > work[r])
                    {
                        canFinish = false;
                        break;
                    }
                }

                if (canFinish)
                {
                    // Simulate completion: release all held resource instances
                    for (int r = 0; r < resourceCount; r++)
                        work[r] += allocation[t, r];

                    finish[t] = true;
                    sequence.Add(t);
                    found = true;
                }
            }

            if (!found) break; // No progress → unsafe
        }

        safeSequence = sequence.ToArray();
        return sequence.Count == threadCount;
    }
}
