using System.IO.Pipes;

namespace Twofold.App.Services;

/// <summary>
/// Enforces single-instance behavior using a named mutex and named pipe IPC
/// so secondary launches bring the existing window to the foreground.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\Twofold.Windows.SingleInstance.Mutex";
    private const string PipeName = "Twofold.Windows.ActivationPipe";

    private readonly Mutex _mutex;
    private readonly bool _isPrimary;
    private readonly CancellationTokenSource _cts = new();

    public event Action? ActivationRequested;

    public SingleInstanceService()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out _isPrimary);
    }

    public bool IsPrimaryInstance => _isPrimary;

    public void StartListening()
    {
        if (!_isPrimary)
            return;

        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Message,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(_cts.Token);
                    using var reader = new StreamReader(server);
                    string? message = await reader.ReadLineAsync(_cts.Token);
                    if (string.Equals(message, "SHOW", StringComparison.Ordinal))
                    {
                        ActivationRequested?.Invoke();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Transient pipe error; continue listening.
                }
            }
        });
    }

    public static void SignalPrimaryInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1500);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("SHOW");
        }
        catch
        {
            // Primary instance may be shutting down.
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (_isPrimary)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
