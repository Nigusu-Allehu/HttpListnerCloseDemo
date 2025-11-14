using System;
using System.Threading;
using System.Threading.Tasks;
using Test.Utility; // MockServer lives here

class Program
{
    // Adjust if you want to stop earlier
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);

    static async Task Main(string[] args)
    {
        Console.WriteLine("MockServer HttpListener hang reproducer");
        Console.WriteLine("This will loop creating MockServers, starting them, and stopping them.");
        Console.WriteLine("If a Stop() call hangs (GetContext never unblocks), the program will log");
        Console.WriteLine("a message and sleep forever so you can attach a debugger.\n");

        int iteration = 0;

        while (true)
        {
            iteration++;
            Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration} starting...");

            using var server1 = new MockServer();
            using var server2 = new MockServer();

            server1.Start();
            server2.Start();

            Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration}: servers started.");

            // Call Stop on both from different threads, similar to tests / async patterns.
            var stop1Task = Task.Run(() =>
            {
                Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration}: calling server1.Stop() on thread {Environment.CurrentManagedThreadId}.");
                server1.Stop();
                Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration}: server1.Stop() completed.");
            });

            var stop2Task = Task.Run(() =>
            {
                Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration}: calling server2.Stop() on thread {Environment.CurrentManagedThreadId}.");
                server2.Stop();
                Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration}: server2.Stop() completed.");
            });

            var allStops = Task.WhenAll(stop1Task, stop2Task);
            
            var completed = await Task.WhenAny(allStops, Task.Delay(StopTimeout));

            if (completed != allStops)
            {
                Console.WriteLine();
                Console.WriteLine($"[{DateTime.UtcNow:O}] *** POSSIBLE HANG DETECTED IN ITERATION {iteration} ***");

                // Park the process so you can attach and capture a hang dump.
                Thread.Sleep(Timeout.Infinite);
            }

            Console.WriteLine($"[{DateTime.UtcNow:O}] Iteration {iteration} completed successfully.\n");
        }
    }
}
