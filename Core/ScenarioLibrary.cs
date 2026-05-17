using System.Collections.Generic;

namespace SyncCity.Core
{
    /// <summary>
    /// A single step in a scenario: delay then execute a command.
    /// </summary>
    public sealed class ScenarioStep
    {
        public int DelayMs { get; init; }
        public string Command { get; init; } = "";
    }

    /// <summary>
    /// Pre-built classic concurrency scenarios for educational demonstrations.
    /// </summary>
    public static class ScenarioLibrary
    {
        public static string[] GetScenarioNames() => new[]
        {
            "deadlock_simple    — Classic 2-thread circular wait",
            "dining_philosophers — 5 philosophers, 5 forks",
            "priority_inversion — Low-priority blocks high-priority",
            "starvation         — One thread never gets served",
            "no_deadlock        — Ordered acquisition (safe)",
        };

        public static List<ScenarioStep>? GetScenario(string name)
        {
            return name switch
            {
                "deadlock_simple" => DeadlockSimple(),
                "dining_philosophers" => DiningPhilosophers(),
                "priority_inversion" => PriorityInversion(),
                "starvation" => Starvation(),
                "no_deadlock" => NoDeadlock(),
                _ => null
            };
        }

        /// <summary>
        /// Classic AB-BA deadlock: T0 locks A then B, T1 locks B then A.
        /// </summary>
        private static List<ScenarioStep> DeadlockSimple() => new()
        {
            new() { DelayMs = 0,    Command = "pthread_create T0" },
            new() { DelayMs = 800,  Command = "pthread_create T1" },
            new() { DelayMs = 1000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 1500, Command = "use T1" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-B" },
            new() { DelayMs = 3000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-B" },
            new() { DelayMs = 1000, Command = "use T1" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
        };

        /// <summary>
        /// 5 philosophers each try to pick up left fork then right fork.
        /// Forks = MUTEX-A through MUTEX-E.
        /// </summary>
        private static List<ScenarioStep> DiningPhilosophers()
        {
            var steps = new List<ScenarioStep>();
            string[] names = { "P0", "P1", "P2", "P3", "P4" };
            string[] forks = { "MUTEX-A", "MUTEX-B", "MUTEX-C", "MUTEX-D", "MUTEX-E" };

            // Create all philosophers
            for (int i = 0; i < 5; i++)
                steps.Add(new() { DelayMs = i == 0 ? 0 : 500, Command = $"pthread_create {names[i]}" });

            // Each philosopher picks up left fork
            for (int i = 0; i < 5; i++)
            {
                steps.Add(new() { DelayMs = 800, Command = $"use {names[i]}" });
                steps.Add(new() { DelayMs = 200, Command = $"pthread_mutex_lock {forks[i]}" });
            }

            // Small pause for visual
            steps.Add(new() { DelayMs = 3000, Command = "" });

            // Each philosopher tries to pick up right fork → deadlock
            for (int i = 0; i < 5; i++)
            {
                int rightFork = (i + 1) % 5;
                steps.Add(new() { DelayMs = 800, Command = $"use {names[i]}" });
                steps.Add(new() { DelayMs = 200, Command = $"pthread_mutex_lock {forks[rightFork]}" });
            }

            return steps;
        }

        /// <summary>
        /// Low-priority thread holds MUTEX-A.
        /// High-priority thread wants MUTEX-A but is blocked.
        /// Medium-priority thread runs freely (inverts priority).
        /// </summary>
        private static List<ScenarioStep> PriorityInversion() => new()
        {
            new() { DelayMs = 0,    Command = "pthread_create LOW" },
            new() { DelayMs = 500,  Command = "pthread_create MED" },
            new() { DelayMs = 500,  Command = "pthread_create HIGH" },
            new() { DelayMs = 1000, Command = "use LOW" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 2000, Command = "use MED" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-B" },
            new() { DelayMs = 1500, Command = "use HIGH" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
        };

        /// <summary>
        /// T0 holds MUTEX-A forever. T1 and T2 both try to acquire it.
        /// T2 never gets served because T1 keeps re-acquiring.
        /// </summary>
        private static List<ScenarioStep> Starvation() => new()
        {
            new() { DelayMs = 0,    Command = "pthread_create T0" },
            new() { DelayMs = 500,  Command = "pthread_create T1" },
            new() { DelayMs = 500,  Command = "pthread_create T2" },
            new() { DelayMs = 1000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 2000, Command = "use T1" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 1000, Command = "use T2" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
        };

        /// <summary>
        /// Safe ordering: both threads acquire A then B (no deadlock).
        /// </summary>
        private static List<ScenarioStep> NoDeadlock() => new()
        {
            new() { DelayMs = 0,    Command = "pthread_create T0" },
            new() { DelayMs = 800,  Command = "pthread_create T1" },
            new() { DelayMs = 1000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 1500, Command = "use T1" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-A" },
            new() { DelayMs = 3000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_lock MUTEX-B" },
            new() { DelayMs = 2000, Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_unlock MUTEX-B" },
            new() { DelayMs = 500,  Command = "use T0" },
            new() { DelayMs = 200,  Command = "pthread_mutex_unlock MUTEX-A" },
        };
    }
}
