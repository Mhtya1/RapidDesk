using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RapidDesk {
    // Owned by the UI thread. Each card subscribes independently to shared work.
    internal sealed class TranslationSessions : IDisposable {
        internal sealed class Work {
            internal Func<string> Execute;
            internal Action Cancel;
        }
        private sealed class Request {
            internal string Key;
            internal Work Work;
            internal readonly List<Subscription> Subscribers = new List<Subscription>();
        }
        private sealed class Subscription : IDisposable {
            internal TranslationSessions Owner;
            internal Request Request;
            internal Action<string, Exception> Complete;
            internal bool Closed;
            public void Dispose() {
                if (Closed) return;
                Closed = true;
                Owner.Remove(this);
            }
        }
        private readonly Dictionary<string, Request> requests = new Dictionary<string, Request>();
        private readonly Action<Action> dispatch;
        private bool disposed;
        internal TranslationSessions(Action<Action> dispatch) { this.dispatch = dispatch; }
        internal IDisposable Subscribe(string key, Func<Work> factory, Action<string, Exception> complete) {
            if (disposed) throw new ObjectDisposedException("TranslationSessions");
            Request request;
            bool created = !requests.TryGetValue(key, out request);
            if (created) { request = new Request { Key = key, Work = factory() }; requests.Add(key, request); }
            var subscription = new Subscription { Owner = this, Request = request, Complete = complete };
            request.Subscribers.Add(subscription);
            if (created) {
                Request captured = request;
                Task.Factory.StartNew(captured.Work.Execute).ContinueWith(task => {
                    Exception error = task.IsFaulted ? task.Exception.GetBaseException() : null;
                    string result = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                    dispatch(delegate { Finish(captured, result, error); });
                });
            }
            return subscription;
        }
        private void Finish(Request request, string result, Exception error) {
            Request current;
            if (disposed || !requests.TryGetValue(request.Key, out current) || current != request) return;
            requests.Remove(request.Key);
            foreach (Subscription subscription in request.Subscribers.ToArray()) {
                if (subscription.Closed) continue;
                subscription.Closed = true;
                subscription.Complete(result, error);
            }
            request.Subscribers.Clear();
        }
        private void Remove(Subscription subscription) {
            Request request = subscription.Request, current;
            request.Subscribers.Remove(subscription);
            if (request.Subscribers.Count != 0 || !requests.TryGetValue(request.Key, out current) || current != request) return;
            requests.Remove(request.Key);
            request.Work.Cancel();
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true;
            foreach (Request request in requests.Values) {
                foreach (Subscription subscription in request.Subscribers) subscription.Closed = true;
                request.Work.Cancel();
            }
            requests.Clear();
        }
    }
}
