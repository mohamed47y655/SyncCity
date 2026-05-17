using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SyncCity.Core.Deadlock;

/// <summary>
/// Implements the graph-reduction deadlock detection algorithm (multi-instance variant,
/// equivalent to the Banker's Algorithm detection phase from Silberschatz OS Concepts).
///
/// Algorithm (Section 7.3.2 – Silberschatz):
///   1. Initialise Work = Available, Finish[i] = false for all Pi.
///   2. Find i such that Finish[i] = false AND Request[i] ≤ Work.
///   3. Work += Allocation[i], Finish[i] = true. Go to 2.
///   4. If any Finish[i] = false → DEADLOCK.
/// </summary>
public static class DeadlockDetector
{
    public static DeadlockDetectionResult Detect(
        IList<ProcessNode> processes,
        IList<ResourceNode> resources)
    {
        if (processes.Count == 0 || resources.Count == 0)
        {
            return new DeadlockDetectionResult
            {
                IsDeadlocked = false,
                Explanation = "No processes or resources defined."
            };
        }

        // ── Build index maps for O(1) lookup ──────────────────────────────────
        var resIndex = resources
            .Select((r, i) => (r.Id, i))
            .ToDictionary(x => x.Id, x => x.i);

        int n = processes.Count;
        int m = resources.Count;

        // ── Work vector = current available instances for each resource ────────
        int[] work = new int[m];
        for (int j = 0; j < m; j++)
            work[j] = resources[j].AvailableInstances;

        // ── Finish array — false = process has not yet been simulated to completion
        bool[] finish = new bool[n];

        // Processes with zero allocation are considered finished trivially
        for (int i = 0; i < n; i++)
        {
            if (processes[i].Allocation.Values.All(v => v == 0))
                finish[i] = true;
        }

        // ── Reduction loop ────────────────────────────────────────────────────
        bool progress = true;
        while (progress)
        {
            progress = false;
            for (int i = 0; i < n; i++)
            {
                if (finish[i]) continue;

                // Check: Request[i] ≤ Work (for every resource)
                bool canSatisfy = true;
                foreach (var kv in processes[i].Request)
                {
                    if (!resIndex.TryGetValue(kv.Key, out int j))
                    {
                        // Resource not in master list — treat as unavailable
                        if (kv.Value > 0) { canSatisfy = false; break; }
                        continue;
                    }
                    if (kv.Value > work[j]) { canSatisfy = false; break; }
                }

                if (!canSatisfy) continue;

                // Simulate Pi completing: release its allocations back to work
                foreach (var kv in processes[i].Allocation)
                {
                    if (resIndex.TryGetValue(kv.Key, out int j))
                        work[j] += kv.Value;
                }

                finish[i] = true;
                progress = true;
            }
        }

        // ── Verdict ───────────────────────────────────────────────────────────
        var deadlocked = Enumerable.Range(0, n)
            .Where(i => !finish[i])
            .Select(i => processes[i].Id)
            .ToList();

        if (deadlocked.Count == 0)
        {
            return new DeadlockDetectionResult
            {
                IsDeadlocked = false,
                Explanation = BuildSafeExplanation(processes)
            };
        }

        // ── Extract cycle path via DFS ─────────────────────────────────────────
        string cycle = ExtractCycle(processes, resources, deadlocked, resIndex);

        return new DeadlockDetectionResult
        {
            IsDeadlocked = true,
            DeadlockedProcessIds = deadlocked,
            CyclePath = cycle,
            Explanation = BuildDeadlockExplanation(deadlocked, cycle)
        };
    }

    // ──────────────────────────────────────────────────────────────────────────
    // DFS-based cycle extraction
    // ──────────────────────────────────────────────────────────────────────────

    private static string ExtractCycle(
        IList<ProcessNode> processes,
        IList<ResourceNode> resources,
        List<string> deadlockedPids,
        Dictionary<string, int> resIndex)
    {
        // Build a simple adjacency: Process waits-for Resource, Resource held-by Process
        // We model edges as string pairs for readable cycle output.

        // P → R : P is requesting R
        // R → P : R is (partially) allocated to P

        var deadSet = new HashSet<string>(deadlockedPids);
        var pidToProcess = processes.ToDictionary(p => p.Id);

        // DFS state
        var visited = new HashSet<string>();
        var stack = new List<string>();
        var stackSet = new HashSet<string>();
        string? foundCycle = null;

        void DfsProcess(string pid)
        {
            if (foundCycle != null) return;
            if (!deadSet.Contains(pid)) return;

            visited.Add(pid);
            stack.Add(pid);
            stackSet.Add(pid);

            if (!pidToProcess.TryGetValue(pid, out var proc)) goto Backtrack;

            foreach (var kv in proc.Request.Where(kv => kv.Value > 0))
            {
                string rid = kv.Key;
                stack.Add(rid);

                // Find who holds this resource
                var holders = processes
                    .Where(p => p.Allocation.TryGetValue(rid, out int v) && v > 0)
                    .Select(p => p.Id)
                    .Where(deadSet.Contains)
                    .ToList();

                foreach (var holder in holders)
                {
                    if (stackSet.Contains(holder))
                    {
                        // Build cycle string from where 'holder' first appears
                        int cycleStart = stack.IndexOf(holder);
                        var cycleNodes = stack.Skip(cycleStart).Append(holder).ToList();
                        foundCycle = string.Join(" → ", cycleNodes);
                        return;
                    }

                    DfsProcess(holder);
                    if (foundCycle != null) return;
                }

                stack.RemoveAt(stack.Count - 1); // pop rid
            }

        Backtrack:
            stack.RemoveAt(stack.Count - 1);
            stackSet.Remove(pid);
        }

        foreach (var pid in deadlockedPids)
        {
            if (!visited.Contains(pid))
                DfsProcess(pid);
            if (foundCycle != null) break;
        }

        return foundCycle ?? string.Join(" → ", deadlockedPids);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Explanation builders
    // ──────────────────────────────────────────────────────────────────────────

    private static string BuildSafeExplanation(IList<ProcessNode> processes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("✔  No deadlock detected.");
        sb.AppendLine();
        sb.AppendLine("The graph-reduction algorithm successfully found a safe");
        sb.AppendLine("execution sequence.  All processes can eventually complete.");
        sb.AppendLine();
        sb.Append("Safe sequence:  ");
        sb.AppendLine(string.Join(" → ", processes.Select(p => p.Id)));
        return sb.ToString();
    }

    private static string BuildDeadlockExplanation(List<string> pids, string cycle)
    {
        var sb = new StringBuilder();
        sb.AppendLine("✘  DEADLOCK DETECTED");
        sb.AppendLine();
        sb.Append("Deadlocked processes:  ");
        sb.AppendLine(string.Join(", ", pids));
        sb.AppendLine();
        sb.AppendLine("These processes are blocked indefinitely —");
        sb.AppendLine("each is waiting for a resource held by another");
        sb.AppendLine("process in the cycle, violating the \"No Preemption\"");
        sb.AppendLine("and \"Hold and Wait\" conditions simultaneously.");
        sb.AppendLine();
        sb.AppendLine("Detected cycle:");
        sb.AppendLine($"  {cycle}");
        return sb.ToString();
    }
}
