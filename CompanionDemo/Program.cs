using System;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

namespace SyncCity.CompanionDemo
{
    // Shared memory layout (16 bytes):
    //   [0]  phase: 0=waiting, 1=approaching, 2=holding, 3=swapping, 4=deadlocked
    //
    // The Main thread orchestrates phases. Worker threads only do the actual locking.
    class Program
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateMutex(IntPtr lpMutexAttributes, bool bInitialOwner, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReleaseMutex(IntPtr hMutex);

        const uint INFINITE = 0xFFFFFFFF;

        static IntPtr mutex1; // MUTEX-A (building 0)
        static IntPtr mutex2; // MUTEX-B (building 1)

        static ManualResetEventSlim threadsCrossNow = new(false);

        static void Main(string[] args)
        {
            Console.WriteLine("========================================");
            Console.WriteLine("  SyncCity Companion Process");
            Console.WriteLine($"  PID: {Environment.ProcessId}");
            Console.WriteLine("========================================");

            // Create shared memory for phase communication
            using var mmf = MemoryMappedFile.CreateOrOpen("SyncCity_SharedState", 16);
            using var acc = mmf.CreateViewAccessor();
            acc.Write(0, (byte)0); // phase 0: waiting

            // Create kernel mutexes
            mutex1 = CreateMutex(IntPtr.Zero, false, "SyncCity_Mutex1");
            mutex2 = CreateMutex(IntPtr.Zero, false, "SyncCity_Mutex2");

            // Create event and RESET it (in case leftover from previous run)
            using var startEvent = new EventWaitHandle(false, EventResetMode.ManualReset, "SyncCity_DemoStart");
            startEvent.Reset(); // CRITICAL: reset from any previous signaled state

            Console.WriteLine("Waiting for SyncCity UI [START] signal...");
            startEvent.WaitOne();
            Console.WriteLine("GO!");

            // ---- PHASE 1: APPROACHING (3 seconds) ----
            // Cars animate from center of scene toward their buildings
            Console.WriteLine("[Phase 1] Approaching buildings...");
            acc.Write(0, (byte)1);
            Thread.Sleep(3000);

            // ---- Start worker threads to acquire their first mutex ----
            var threadA = new Thread(ThreadA_Worker) { Name = "ThreadA" };
            var threadB = new Thread(ThreadB_Worker) { Name = "ThreadB" };
            threadA.Start();
            Thread.Sleep(200); // slight stagger
            threadB.Start();
            Thread.Sleep(500); // let both acquire their mutex

            // ---- PHASE 2: HOLDING (5 seconds) ----
            // Thread A owns MUTEX-A (green), Thread B owns MUTEX-B (green)
            Console.WriteLine("[Phase 2] Both threads holding their locks...");
            acc.Write(0, (byte)2);
            Thread.Sleep(5000);

            // ---- PHASE 3: SWAPPING (3 seconds) ----
            // Cars animate toward the OPPOSITE building (yellow)
            Console.WriteLine("[Phase 3] Threads attempting to cross-lock...");
            acc.Write(0, (byte)3);
            Thread.Sleep(3000);

            // ---- Now actually do the cross-lock -> DEADLOCK ----
            threadsCrossNow.Set(); // signal both threads to call WaitForSingleObject
            Thread.Sleep(500); // let deadlock occur

            // ---- PHASE 4: DEADLOCKED ----
            Console.WriteLine("[Phase 4] DEADLOCK DETECTED!");
            acc.Write(0, (byte)4);

            Console.WriteLine("Press CTRL+C to exit.");
            threadA.Join();
            threadB.Join();
        }

        static void ThreadA_Worker()
        {
            // Acquire Mutex1 (MUTEX-A) immediately
            Console.WriteLine("[Thread A] Acquiring MUTEX-A...");
            WaitForSingleObject(mutex1, INFINITE);
            Console.WriteLine("[Thread A] OWNS MUTEX-A.");

            // Wait for main thread to say "cross now"
            threadsCrossNow.Wait();

            // Try to acquire Mutex2 (MUTEX-B) -> BLOCKS FOREVER (deadlock)
            Console.WriteLine("[Thread A] Trying to acquire MUTEX-B...");
            WaitForSingleObject(mutex2, INFINITE);
        }

        static void ThreadB_Worker()
        {
            // Acquire Mutex2 (MUTEX-B) immediately
            Console.WriteLine("[Thread B] Acquiring MUTEX-B...");
            WaitForSingleObject(mutex2, INFINITE);
            Console.WriteLine("[Thread B] OWNS MUTEX-B.");

            // Wait for main thread to say "cross now"
            threadsCrossNow.Wait();

            // Try to acquire Mutex1 (MUTEX-A) -> BLOCKS FOREVER (deadlock)
            Console.WriteLine("[Thread B] Trying to acquire MUTEX-A...");
            WaitForSingleObject(mutex1, INFINITE);
        }
    }
}
