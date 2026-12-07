using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace RapidDesk {
    // A single background STA owns potentially blocking OLE clipboard calls.
    // Deadlines also cover queue time; expired queued writes are never executed.
    internal sealed class StaWorkQueue : IDisposable {
        private readonly BlockingCollection<Action> queue = new BlockingCollection<Action>(32);
        internal StaWorkQueue() {
            var thread = new Thread(delegate() {
                try { foreach (Action work in queue.GetConsumingEnumerable()) work(); }
                finally { queue.Dispose(); }
            }) { IsBackground = true, Name = "RapidDesk clipboard" };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        internal Task<T> Run<T>(Func<T> work, int timeoutMilliseconds, Func<bool> stillWanted = null) {
            var result = new TaskCompletionSource<T>();
            var deadline = new System.Threading.Timer(delegate {
                result.TrySetException(new TimeoutException("剪贴板响应超时，请松开快捷键后重试。"));
            }, null, timeoutMilliseconds, Timeout.Infinite);
            Action execute = delegate {
                try {
                    if (result.Task.IsCompleted) return;
                    if (stillWanted != null && !stillWanted()) { result.TrySetCanceled(); return; }
                    result.TrySetResult(work());
                } catch (Exception error) { result.TrySetException(error); }
                finally { deadline.Dispose(); }
            };
            try {
                if (!queue.TryAdd(execute)) { deadline.Dispose(); result.TrySetException(new InvalidOperationException("剪贴板任务繁忙，请稍后重试。")); }
            } catch (InvalidOperationException) { deadline.Dispose(); result.TrySetCanceled(); }
            return result.Task;
        }
        public void Dispose() { try { queue.CompleteAdding(); } catch (ObjectDisposedException) { } }
    }
}
