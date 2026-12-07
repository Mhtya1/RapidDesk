using System;
using System.Collections.Generic;
using System.Threading;
using RapidDesk;

internal static class TranslationSessionsTests {
    private static readonly Queue<Action> queue = new Queue<Action>();
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Dispatch(Action action) { lock (queue) queue.Enqueue(action); }
    private static void Pump(int count) {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (count > 0) {
            Action action = null;
            lock (queue) if (queue.Count > 0) action = queue.Dequeue();
            if (action != null) { action(); count--; }
            else { if (DateTime.UtcNow >= deadline) throw new Exception("Worker timed out"); Thread.Sleep(5); }
        }
    }
    public static int Main() {
        try {
            using (var sessions = new TranslationSessions(Dispatch)) {
                var first = new ManualResetEvent(false); var second = new ManualResetEvent(false);
                int factories = 0, cancelled = 0; string a = null, b = null, c = null;
                Func<TranslationSessions.Work> work = delegate { factories++; return new TranslationSessions.Work {
                    Execute = delegate { first.WaitOne(); return "shared result"; }, Cancel = delegate { cancelled++; }
                }; };
                var closed = sessions.Subscribe("same-input", work, delegate(string text, Exception error) { a = text; });
                sessions.Subscribe("same-input", work, delegate(string text, Exception error) { b = text; });
                sessions.Subscribe("new-input", delegate { return new TranslationSessions.Work {
                    Execute = delegate { second.WaitOne(); return "new result"; }, Cancel = delegate { cancelled++; }
                }; }, delegate(string text, Exception error) { c = text; });
                Check(factories == 1, "Pinned duplicate must share one API request");
                closed.Dispose(); Check(cancelled == 0, "Closing one subscriber must not cancel another card");
                second.Set(); Pump(1);
                Check(c == "new result" && b == null, "Out-of-order results must route to their own card");
                first.Set(); Pump(1);
                Check(a == null && b == "shared result" && c == "new result", "Late completion must not update a closed or unrelated card");

                var abandoned = new ManualResetEvent(false); int stale = 0;
                var subscription = sessions.Subscribe("reused-key", delegate { return new TranslationSessions.Work {
                    Execute = delegate { abandoned.WaitOne(); return "old"; }, Cancel = delegate { cancelled++; }
                }; }, delegate { stale++; });
                subscription.Dispose(); subscription.Dispose();
                Check(cancelled == 1, "Last close cancels once");
                string fresh = null;
                sessions.Subscribe("reused-key", delegate { return new TranslationSessions.Work {
                    Execute = delegate { return "fresh"; }, Cancel = delegate { }
                }; }, delegate(string text, Exception error) { fresh = text; });
                abandoned.Set(); Pump(2);
                Check(stale == 0 && fresh == "fresh", "Cancelled completion must not complete a reopened request");

                Exception failure = null;
                sessions.Subscribe("failure", delegate { return new TranslationSessions.Work {
                    Execute = delegate { throw new Exception("fake failure"); }, Cancel = delegate { }
                }; }, delegate(string text, Exception error) { failure = error; });
                Pump(1); Check(failure != null && failure.Message == "fake failure", "Errors reach correct subscriber");

                var exit = new ManualResetEvent(false); int afterExit = 0;
                sessions.Subscribe("exit", delegate { return new TranslationSessions.Work {
                    Execute = delegate { exit.WaitOne(); return "late"; }, Cancel = delegate { cancelled++; }
                }; }, delegate { afterExit++; });
                sessions.Dispose(); exit.Set(); Pump(1);
                Check(cancelled == 2 && afterExit == 0, "Exit cancels all pending work and suppresses late callbacks");
            }
            Console.WriteLine("PASS: shared request, independent cards, out-of-order completion, close one/all, reopen, failure, exit. No UI or network.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
