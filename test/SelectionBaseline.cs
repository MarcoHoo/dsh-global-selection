// Opt-in measurements, using a separate process with deterministic synthetic
// responses. Measure only IPC and process startup, not an external UIA provider.
using System;
using System.Diagnostics;

namespace DshScreenKit
{
    internal static class SelectionBaseline
    {
        internal static void Run()
        {
            var request = new SelectionRequest { ProcessName = "fixture" };
            var samples = new double[200];
            using (var reader = new SelectionWorker(SelectionSafetyTests.Fixture))
            {
                var timer = Stopwatch.StartNew();
                var first = reader.Query(request, 5000).Result;
                double startup = timer.Elapsed.TotalMilliseconds;
                if (first.Text != "fixture\n中文🎯") throw new Exception("cold read");
                for (int i = -10; i < samples.Length; i++)
                {
                    timer.Restart();
                    var reply = reader.Query(request, 3000).Result;
                    double ms = timer.Elapsed.TotalMilliseconds;
                    if (reply.Text != first.Text) throw new Exception("warm read");
                    if (i >= 0) samples[i] = ms;
                }
                Array.Sort(samples);
                Console.WriteLine("IPC cold={0:F3}ms warm N={1} median={2:F3}ms p95={3:F3}ms",
                    startup, samples.Length, samples[99], samples[189]);
            }
        }
    }
}
