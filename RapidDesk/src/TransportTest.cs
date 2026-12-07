using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace RapidDesk {
    // Local test fixture. Production endpoints remain HTTPS-only; this test
    // injects a transport pointed at loopback and uses an invented key.
    internal sealed class TransportTest : IDisposable {
        private TcpListener listener;
        private Task server;
        public string Body, Headers;
        public readonly string Url;
        public TransportTest(int status, string response, int delayMilliseconds = 0) {
            listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/chat/completions";
            server = Task.Factory.StartNew(delegate {
                using (var client = listener.AcceptTcpClient()) using (var stream = client.GetStream()) {
                    stream.ReadTimeout = 5000; stream.WriteTimeout = 5000;
                    var header = new StringBuilder();
                    while (!header.ToString().EndsWith("\r\n\r\n")) {
                        int b = stream.ReadByte(); if (b < 0 || header.Length > 32000) throw new IOException("Invalid test HTTP header"); header.Append((char)b);
                    }
                    Headers = header.ToString(); int length = 0;
                    foreach (string line in Headers.Split('\n')) if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = Int32.Parse(line.Substring(15).Trim());
                    byte[] data = new byte[length]; int read = 0;
                    while (read < data.Length) { int n = stream.Read(data, read, data.Length - read); if (n == 0) throw new IOException("Incomplete request"); read += n; }
                    Body = Encoding.UTF8.GetString(data);
                    if (delayMilliseconds > 0) System.Threading.Thread.Sleep(delayMilliseconds);
                    byte[] body = Encoding.UTF8.GetBytes(response);
                    byte[] prefix = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " Test\r\nContent-Type: application/json\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                    stream.Write(prefix, 0, prefix.Length); stream.Write(body, 0, body.Length);
                }
            });
        }
        public HttpWebRequest Create(Uri ignored) {
            var request = (HttpWebRequest)WebRequest.Create(Url); request.Proxy = null;
            request.ServicePoint.Expect100Continue = false; return request;
        }
        public void Complete() { if (!server.Wait(7000)) throw new TimeoutException("Test server timeout"); }
        public void Dispose() { listener.Stop(); }
    }
}
