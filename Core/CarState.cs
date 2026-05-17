namespace SyncCity.Core
{
    /// <summary>
    /// Lifecycle states for a Car/Thread in the simulation.
    /// Used by the Renderer and UI to colour-code thread status.
    /// </summary>
    public enum CarState
    {
        Idle,        // Just spawned, not yet started
        Driving,     // Moving between buildings (no lock held OR held + en-route to second)
        Waiting,     // Blocked on Mutex.WaitOne — cannot proceed until lock is granted
        Locked,      // Inside a building — performing "critical section" work
        Deadlocked,  // Identified by the Watchdog as part of a circular wait
        Denied,      // Banker's Algorithm rejected the request — will retry
        Dead         // Thread terminated — visual should be removed
    }
}
