using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using RapidDesk;

internal static class ClipboardAsyncTests {
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static void ExpectTimeout(Task<int> task) {
        try { Check(task.Wait(2000), "Deadline not delivered"); throw new Exception("Expected deadline"); }
        catch (AggregateException ex) { Check(ex.GetBaseException() is TimeoutException, "Expected timeout exception"); }
    }
    public static int Main() {
        try {
            using (var queue = new StaWorkQueue()) {
                int caller = Thread.CurrentThread.ManagedThreadId;
                var sta = queue.Run(delegate { Check(Thread.CurrentThread.ManagedThreadId != caller, "UI caller must not run OLE work"); return Thread.CurrentThread.GetApartmentState(); }, 2000);
                Check(sta.Result == ApartmentState.STA, "Background STA required");
                using (var entered = new ManualResetEvent(false)) using (var release = new ManualResetEvent(false)) {
                    var watch = Stopwatch.StartNew();
                    var blocked = queue.Run(delegate { entered.Set(); release.WaitOne(3000); return 1; }, 150);
                    Check(entered.WaitOne(1000), "Worker did not start");
                    int writes = 0;
                    var expiredWrite = queue.Run(delegate { Interlocked.Increment(ref writes); return 2; }, 100);
                    ExpectTimeout(blocked); ExpectTimeout(expiredWrite);
                    Check(watch.ElapsedMilliseconds < 1500, "Blocked OLE operation must not delay UI completion indefinitely");
                    release.Set();
                    Check(queue.Run(delegate { return 3; }, 2000).Result == 3, "Queue recovers when blocked native call returns");
                    Check(writes == 0 && blocked.IsFaulted, "Expired queued write skipped and late read cannot replace timeout");
                    var cancelled = queue.Run(delegate { Interlocked.Increment(ref writes); return 4; }, 2000, delegate { return false; });
                    try { cancelled.Wait(1000); } catch (AggregateException) { }
                    Check(cancelled.IsCanceled && writes == 0, "Closed operation never executes its queued clipboard write");
                }
            }
            var settings = new Settings(); settings.SetKey("fictional-local-test-key");
            using (var fixture = new TransportTest(200, "{\"choices\":[{\"message\":{\"content\":\"ok\"}}]}")) {
                Check(new Translator(fixture.Create).Translate("test", settings) == "ok", "Normal translation transport"); fixture.Complete();
            }
            using (var fixture = new TransportTest(200, "{}", 1200)) {
                var watch = Stopwatch.StartNew(); bool timedOut = false;
                try { new Translator(fixture.Create, 350).Translate("test", settings); }
                catch (InvalidOperationException ex) { timedOut = ex.Message.Contains("超时"); }
                Check(timedOut && watch.ElapsedMilliseconds < 2000, "Total request deadline aborts stalled server");
                try { fixture.Complete(); } catch (AggregateException) { }
            }
            Console.WriteLine("PASS: nonblocking STA, bounded wait, stale completion suppression, expired/cancelled queued writes, queue recovery, loopback translation and total request timeout. No UI, real clipboard or external API used.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
