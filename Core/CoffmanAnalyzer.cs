using SyncCity.Models;

namespace SyncCity.Core;

/// <summary>
/// Evaluates the four Coffman necessary conditions for deadlock from the
/// current simulation state. Called each detection tick.
/// </summary>
public static class CoffmanAnalyzer
{
    public static CoffmanState Analyze(SimulationState state)
    {
        var liveThreads = state.Cars.Values
            .Where(c => c.State != CarState.Dead)
            .ToArray();

        // 1. Mutual Exclusion: at least one resource is exclusively held
        bool mutualExclusion = state.Buildings.Values.Any(b => b.IsLocked);

        // 2. Hold and Wait: thread holds ≥1 resource AND is requesting another
        var holdAndWaitIds = liveThreads
            .Where(t => t.HasHeldLocks && t.WaitingForBuildingId >= 0)
            .Select(t => t.Id)
            .ToArray();
        bool holdAndWait = holdAndWaitIds.Length > 0;

        // 3. No Preemption: always true — our simulation never forcibly revokes a mutex
        const bool noPreemption = true;

        // 4. Circular Wait: taken from the detector's cycle data
        int[] circularWaitIds = state.DeadlockCycle ?? [];
        bool circularWait = circularWaitIds.Length > 0;

        return new CoffmanState(
            mutualExclusion,
            holdAndWait,
            noPreemption,
            circularWait,
            holdAndWaitIds,
            circularWaitIds
        );
    }
}
