using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace RapidDesk {
    // Local bounded stage codes only: never source text, translations, keys or URLs.
    internal static class RuntimeTrace {
        private static readonly object gate = new object(), writer = new object();
        private static readonly Queue<string> events = new Queue<string>();
        private static int version, savedVersion;
        internal static void Stage(string code) {
            string snapshot; int current;
            lock (gate) {
                events.Enqueue(DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + code);
                while (events.Count > 80) events.Dequeue();
                snapshot = String.Join(Environment.NewLine, events.ToArray()); current = ++version;
            }
            ThreadPool.QueueUserWorkItem(delegate {
                lock (writer) {
                    if (current <= savedVersion) return;
                    try {
                        Directory.CreateDirectory(Paths.Data);
                        File.WriteAllText(Path.Combine(Paths.Data, "runtime-stages.log"), snapshot, new UTF8Encoding(false));
                        savedVersion = current;
                    } catch { }
                }
            });
        }
    }
}
