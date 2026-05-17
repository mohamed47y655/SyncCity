using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SyncCity.Core;

namespace TestWct
{
    class Program
    {
        static void Main(string[] args)
        {
            var procs = Process.GetProcessesByName("SyncCity.CompanionDemo");
            if (procs.Length == 0)
            {
                Console.WriteLine("Companion process not found.");
                return;
            }

            int pid = procs[0].Id;
            Console.WriteLine($"Analyzing PID: {pid}");

            var results = WctApi.AnalyzeProcess(pid);
            
            Console.WriteLine($"Found {results.Count} interesting wait chains.");
            foreach (var r in results)
            {
                Console.WriteLine($"Thread {r.ThreadId} | IsDeadlocked: {r.IsDeadlocked} | Nodes: {r.Nodes.Count}");
                for (int i = 0; i < r.Nodes.Count; i++)
                {
                    var n = r.Nodes[i];
                    Console.WriteLine($"  [{i}] Type={n.Type}, Status={n.Status}, Name/Key={n.ObjectKey}");
                }
            }
        }
    }
}
