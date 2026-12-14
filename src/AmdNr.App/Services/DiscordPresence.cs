// Discord Rich Presence over Discord's own local pipe (\\.\pipe\discord-ipc-N). Nothing leaves the machine
// except to the Discord app on it. All of it runs on one background task; a failure just means no presence.

using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace AmdNr.App;

public sealed class DiscordPresence : IDisposable
{
    private const string ClientId = "1582076472657445109";
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(20);

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly long _start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private volatile bool _enabled;
    private volatile string _state = "";
    private NamedPipeClientStream? _pipe;
    private string? _sent;
    private DateTime _lastTry = DateTime.MinValue;

    public DiscordPresence(bool enabled)
    {
        _enabled = enabled;
        if (OperatingSystem.IsWindows()) _ = Task.Run(Loop);
    }

    public bool Enabled
    {
        set { _enabled = value; _wake.Release(); }
    }

    /// <summary>What the person is doing now. Cheap to call often: only a change is sent.</summary>
    public void Set(string state)
    {
        if (state == _state) return;
        _state = state;
        _wake.Release();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _pipe?.Dispose();
    }

    private async Task Loop()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await _wake.WaitAsync(Retry, token);
                if (_enabled && _pipe is null && DateTime.UtcNow - _lastTry >= Retry) await Connect(token);
                var want = _enabled && _state.Length > 0 ? _state : null;
                if (_pipe is not null && want != _sent) await Send(want, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException
                                          or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                Drop();
            }
        }
    }

    private void Drop()
    {
        _pipe?.Dispose();
        _pipe = null;
        _sent = null;
    }

    private async Task Connect(CancellationToken token)
    {
        _lastTry = DateTime.UtcNow;
        for (var i = 0; i < 10 && _pipe is null; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(200, token); }
            catch (Exception e) when (e is TimeoutException or IOException) { pipe.Dispose(); continue; }
            _pipe = pipe;
        }
        if (_pipe is null) return;
        await Write(0, $"{{\"v\":1,\"client_id\":\"{ClientId}\"}}", token);
        await Read(token);
    }

    private async Task Send(string? state, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("cmd", "SET_ACTIVITY");
            json.WriteString("nonce", Guid.NewGuid().ToString());
            json.WriteStartObject("args");
            json.WriteNumber("pid", Environment.ProcessId);
            if (state is null) json.WriteNull("activity");
            else
            {
                json.WriteStartObject("activity");
                json.WriteString("details", "OpenNR Installer");
                json.WriteString("state", state);
                json.WriteStartObject("timestamps");
                json.WriteNumber("start", _start);
                json.WriteEndObject();
                json.WriteStartObject("assets");
                json.WriteString("large_image", "opennr");
                json.WriteEndObject();
                json.WriteStartArray("buttons");
                Button(json, "Download OpenNR", "https://github.com/zmodelerlover/OpenNR-Installer/releases");
                Button(json, "Discord server", "https://discord.gg/2Tvt9KNWTt");
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        await Write(1, Encoding.UTF8.GetString(buffer.ToArray()), token);
        await Read(token);
        _sent = state;
    }

    private static void Button(Utf8JsonWriter json, string label, string url)
    {
        json.WriteStartObject();
        json.WriteString("label", label);
        json.WriteString("url", url);
        json.WriteEndObject();
    }

    private async Task Write(int op, string json, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + body.Length];
        BitConverter.TryWriteBytes(frame.AsSpan(0, 4), op);
        BitConverter.TryWriteBytes(frame.AsSpan(4, 4), body.Length);
        body.CopyTo(frame, 8);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(3000);
        await _pipe!.WriteAsync(frame, limit.Token);
        await _pipe.FlushAsync(limit.Token);
    }

    /// <summary>Takes Discord's answer off the pipe, so it never fills; the content is not needed.</summary>
    private async Task Read(CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(3000);
        var header = new byte[8];
        await _pipe!.ReadExactlyAsync(header, limit.Token);
        var length = BitConverter.ToInt32(header, 4);
        if (length is < 0 or > 1 << 20) throw new InvalidDataException();
        await _pipe.ReadExactlyAsync(new byte[length], limit.Token);
    }
}
