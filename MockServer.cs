using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Test.Utility
{
    /// <summary>
    /// Minimal HttpListener-based mock server for hang reproduction.
    /// </summary>
    public sealed class MockServer : IDisposable
    {
        private readonly AuthenticationSchemes _authenticationSchemes;
        private HttpListener? _listener;
        private Task? _listenerTask;
        private bool _disposed;

        public string BasePath { get; }
        public string Uri { get; }

        public Action<HttpListenerContext> RequestObserver { get; set; } = _ => { };

        public MockServer(AuthenticationSchemes authenticationSchemes = AuthenticationSchemes.Anonymous)
        {
            _authenticationSchemes = authenticationSchemes;

            // Keep a random base path like the original
            BasePath = "/" + Guid.NewGuid().ToString("D") + "/";

            int port = GetFreeTcpPort();
            Uri = $"http://localhost:{port}{BasePath}";
        }

        private static int GetFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        /// <summary>
        /// Starts the mock server.
        /// </summary>
        public void Start()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(MockServer));
            }

            int attempts = 1;
            do
            {
                try
                {
                    _listener = new HttpListener
                    {
                        IgnoreWriteExceptions = true
                    };

                    _listener.Prefixes.Add(Uri);
                    _listener.AuthenticationSchemes = _authenticationSchemes;
                    _listener.Start();
                }
                catch
                {
                    _listener = null;

                    if (attempts++ >= 5)
                    {
                        throw;
                    }

                    Thread.Sleep(200);
                }
            } while (_listener == null);

            _listenerTask = Task.Factory.StartNew(
                HandleRequest,
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        /// <summary>
        /// Stops the mock server.
        /// </summary>
        public void Stop()
        {
            try
            {
                _listener?.Abort();

                Task? task = _listenerTask;
                _listenerTask = null;

                task?.Wait();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("MockServer.Stop exception: " + ex);
            }
        }

        public static void SetResponseContent(HttpListenerResponse response, byte[] content)
        {
            response.AddHeader("Cache-Control", "no-cache, no-store");
            response.ContentLength64 = content.Length;

            try
            {
                response.OutputStream.Write(content, 0, content.Length);
            }
            catch (HttpListenerException)
            {
                // Client might have dropped the connection.
            }
        }

        public static void SetResponseContent(HttpListenerResponse response, string text)
        {
            SetResponseContent(response, Encoding.UTF8.GetBytes(text));
        }

        private void GenerateResponse(HttpListenerContext context)
        {
            var response = context.Response;

            try
            {
            SetResponseContent(response, "OK");
            }
            finally
            {
            response.OutputStream.Close();
            }
        }

        private void HandleRequest()
        {
            while (true)
            {
                try
                {
                    var listener = _listener;
                    if (listener == null || !listener.IsListening)
                    {
                        return;
                    }

                    // This is the blocking call that sometimes fails to get unblocked by Abort/Stop.
                    var context = listener.GetContext();

                    GenerateResponse(context);
                    RequestObserver(context);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (HttpListenerException ex)
                {
                    Console.WriteLine($"HttpListenerException: {ex.ErrorCode} {ex}");
                    return;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();

            try
            {
                _listener?.Abort();
            }
            catch
            {
                // Ignore
            }

            _listener = null;
            _disposed = true;
        }
    }
}
