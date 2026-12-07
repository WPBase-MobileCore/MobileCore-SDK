using System;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.Foundation;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace MegaApp.Sdk.Uwp
{
    public sealed class ActivityRealtimeClient : IDisposable
    {
        private readonly ActivityRealtimeOptions _options;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private MessageWebSocket _socket;
        private CancellationTokenSource _cts;
        private Task _runTask;
        private TaskCompletionSource<bool> _closed;
        private int _state;

        public ActivityRealtimeClient(ActivityRealtimeOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            ValidateOptions(options);
            _options = options;
        }

        public event EventHandler<ActivitySnapshotEventArgs> SnapshotReceived;
        public event EventHandler<ActivityRealtimeErrorEventArgs> ErrorReceived;
        public event EventHandler<ActivityRealtimeStateEventArgs> StateChanged;

        public ActivityRealtimeState State => (ActivityRealtimeState)Volatile.Read(ref _state);

        public Task StartAsync()
        {
            if (_runTask != null)
            {
                return _runTask;
            }

            _cts = new CancellationTokenSource();
            _runTask = RunAsync(_cts.Token);
            return _runTask;
        }

        public async Task StopAsync()
        {
            _cts?.Cancel();
            CloseSocket();
            if (_runTask != null)
            {
                await _runTask;
            }
        }

        public async Task RefreshAsync()
        {
            if (_socket == null || State != ActivityRealtimeState.Connected)
            {
                return;
            }

            await SendAsync(new
            {
                v = 2,
                type = "refresh",
                requestId = Guid.NewGuid().ToString("N"),
                payload = (object)null
            });
        }

        private async Task RunAsync(CancellationToken cancellationToken)
        {
            var backoff = Math.Max(100, _options.InitialBackoffMilliseconds);
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    SetState(ActivityRealtimeState.Connecting);
                    await ConnectOnceAsync(cancellationToken);
                    backoff = Math.Max(100, _options.InitialBackoffMilliseconds);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception) when (exception is System.Net.WebSockets.WebSocketException || exception is System.Net.Http.HttpRequestException)
                {
                    ErrorReceived?.Invoke(this, new ActivityRealtimeErrorEventArgs("ACTIVITY_WS_CONNECT_FAILED", exception.Message));
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                SetState(ActivityRealtimeState.Reconnecting);
                try
                {
                    await Task.Delay(backoff, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                backoff = Math.Min(_options.MaxBackoffMilliseconds, backoff * 2);
            }

            SetState(ActivityRealtimeState.Stopped);
        }

        private async Task ConnectOnceAsync(CancellationToken cancellationToken)
        {
            var socket = new MessageWebSocket();
            _socket = socket;
            _closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                socket.MessageReceived += OnMessageReceived;
                socket.Closed += OnClosed;
                socket.SetRequestHeader("Authorization", "Bearer " + _options.AccessToken);
                await socket.ConnectAsync(new Uri(_options.ServerUri)).AsTask(cancellationToken);
                SetState(ActivityRealtimeState.Connected);
                await SendAsync(new
                {
                    v = 2,
                    type = "hello",
                    requestId = Guid.NewGuid().ToString("N"),
                    payload = new { deviceId = _options.DeviceId }
                });

                using (cancellationToken.Register(() => _closed.TrySetResult(true)))
                {
                    await _closed.Task;
                }
            }
            finally
            {
                CloseSocket();
            }
        }

        private async void OnMessageReceived(MessageWebSocket sender, MessageWebSocketMessageReceivedEventArgs args)
        {
            try
            {
                if (args.MessageType != SocketMessageType.Utf8)
                {
                    return;
                }

                using (var reader = args.GetDataReader())
                {
                    reader.UnicodeEncoding = UnicodeEncoding.Utf8;
                    var json = reader.ReadString(reader.UnconsumedBufferLength);
                    if (!ActivityRealtimeProtocol.TryParseFrame(json, out var frame))
                    {
                        ErrorReceived?.Invoke(this, new ActivityRealtimeErrorEventArgs("ACTIVITY_INVALID_FRAME", "The server frame is invalid."));
                        return;
                    }

                    var type = frame.Value<string>("type");
                    if (type == "snapshot")
                    {
                        SnapshotReceived?.Invoke(this, new ActivitySnapshotEventArgs(frame["payload"] as JObject));
                    }
                    else if (type == "ping")
                    {
                        await SendAsync(new
                        {
                            v = 2,
                            type = "pong",
                            requestId = frame.Value<string>("requestId"),
                            payload = (object)null
                        });
                    }
                    else if (type == "error")
                    {
                        var payload = frame["payload"] as JObject;
                        ErrorReceived?.Invoke(this, new ActivityRealtimeErrorEventArgs(
                            payload?.Value<string>("code") ?? "ACTIVITY_ERROR",
                            payload?.Value<string>("message") ?? "Activity realtime error."));
                    }
                }
            }
            catch (Exception exception)
            {
                ErrorReceived?.Invoke(this, new ActivityRealtimeErrorEventArgs("ACTIVITY_FRAME_ERROR", exception.Message));
            }
        }

        private void OnClosed(IWebSocket sender, WebSocketClosedEventArgs args)
        {
            _closed?.TrySetResult(true);
        }

        private async Task SendAsync(object frame)
        {
            if (_socket == null)
            {
                return;
            }

            var json = JsonConvert.SerializeObject(frame);
            await _sendLock.WaitAsync();
            try
            {
                using (var writer = new DataWriter(_socket.OutputStream))
                {
                    writer.WriteString(json);
                    await writer.StoreAsync();
                    await writer.FlushAsync();
                }
            }
            finally
            {
                _sendLock.Release();
            }
        }

        private void CloseSocket()
        {
            var socket = _socket;
            _socket = null;
            if (socket == null)
            {
                return;
            }

            socket.MessageReceived -= OnMessageReceived;
            socket.Closed -= OnClosed;
            try
            {
                socket.Close(1000, "client-stop");
            }
            catch (Exception)
            {
            }
            socket.Dispose();
        }

        private void SetState(ActivityRealtimeState state)
        {
            Volatile.Write(ref _state, (int)state);
            StateChanged?.Invoke(this, new ActivityRealtimeStateEventArgs(state));
        }

        private static void ValidateOptions(ActivityRealtimeOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.ServerUri) ||
                string.IsNullOrWhiteSpace(options.AccessToken) ||
                (!options.ServerUri.StartsWith("ws://", StringComparison.Ordinal) &&
                 !options.ServerUri.StartsWith("wss://", StringComparison.Ordinal)))
            {
                throw new ArgumentException("Activity realtime options are incomplete or use an invalid URI scheme.");
            }
        }

        public void Dispose()
        {
            _cts?.Cancel();
            CloseSocket();
            _sendLock.Dispose();
        }
    }
}
