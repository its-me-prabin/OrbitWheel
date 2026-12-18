using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace OrbitWheel.Windows;

/// <summary>
/// Keeps one Orbit Wheel per user. A second launch (context menu, Send to) forwards its arguments
/// to the running instance over a per-user named pipe and exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();

    public SingleInstance()
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        _mutex = new Mutex(initiallyOwned: true, $@"Local\OrbitWheel-{sid}", out var created);
        IsFirst = created;
        _pipeName = $"OrbitWheel-{sid}";
    }

    public bool IsFirst { get; }

    /// <summary>Raised on a background thread with the arguments a later launch forwarded.</summary>
    public event Action<string[]>? ArgumentsReceived;

    public void Listen()
    {
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                    using var reader = new StreamReader(server);
                    var json = await reader.ReadToEndAsync(_cts.Token).ConfigureAwait(false);
                    var args = JsonSerializer.Deserialize<string[]>(json) ?? [];
                    ArgumentsReceived?.Invoke(args);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex) when (ex is IOException or JsonException)
                {
                }
            }
        });
    }

    public bool Forward(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(3000);

            // Windows only lets the process the user just started bring a window to the front.
            // Pass that permission to the running instance so the window it opens isn't left behind others.
            if (NativeMethods.GetNamedPipeServerProcessId(client.SafePipeHandle, out var serverPid))
            {
                NativeMethods.AllowSetForegroundWindow(serverPid);
            }

            using var writer = new StreamWriter(client);
            writer.Write(JsonSerializer.Serialize(args));
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
