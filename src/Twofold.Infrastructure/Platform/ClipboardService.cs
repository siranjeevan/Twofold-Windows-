using Windows.ApplicationModel.DataTransfer;

namespace Twofold.Infrastructure.Platform;

public interface IClipboardBackend
{
    Task SetTextAsync(string text);
    Task<string?> GetTextAsync();
    Task ClearAsync();
}

/// <summary>
/// WinRT clipboard backend for Windows 11.
/// </summary>
public sealed class WindowsClipboardBackend : IClipboardBackend
{
    public Task SetTextAsync(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush();
        return Task.CompletedTask;
    }

    public async Task<string?> GetTextAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.Text))
                return await content.GetTextAsync();
        }
        catch
        {
            // Clipboard may be temporarily locked by another process.
        }
        return null;
    }

    public Task ClearAsync()
    {
        try
        {
            Clipboard.Clear();
        }
        catch
        {
            // Ignore transient clipboard lock errors.
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// Manages copying OTP codes and safely auto-clearing the clipboard after a configurable delay.
/// Never overwrites clipboard contents if the user has copied something else in the meantime.
/// </summary>
public sealed class ClipboardService : IDisposable
{
    private readonly IClipboardBackend _backend;
    private readonly object _sync = new();
    private CancellationTokenSource? _clearCts;
    private string? _lastCopiedText;
    private long _copyGeneration;

    public ClipboardService(IClipboardBackend backend)
    {
        _backend = backend;
    }

    public event Action<bool>? ClipboardCleared;

    public async Task CopyOtpAsync(string code, TimeSpan? autoClearAfter, CancellationToken ct = default)
    {
        CancellationTokenSource? newCts = null;
        long generation;

        lock (_sync)
        {
            _clearCts?.Cancel();
            _clearCts?.Dispose();
            _clearCts = null;

            _lastCopiedText = code;
            generation = ++_copyGeneration;

            if (autoClearAfter.HasValue && autoClearAfter.Value > TimeSpan.Zero)
            {
                newCts = new CancellationTokenSource();
                _clearCts = newCts;
            }
        }

        await _backend.SetTextAsync(code);

        if (newCts is not null && autoClearAfter.HasValue)
        {
            _ = ScheduleClearAsync(code, generation, autoClearAfter.Value, newCts.Token);
        }
    }

    private async Task ScheduleClearAsync(string expectedCode, long generation, TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct);
            bool cleared = await TryClearIfUnchangedAsync(expectedCode, generation);
            ClipboardCleared?.Invoke(cleared);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer copy or disposed.
        }
    }

    public async Task<bool> TryClearIfUnchangedAsync(string expectedCode, long? generation = null)
    {
        lock (_sync)
        {
            if (generation.HasValue && generation.Value != _copyGeneration)
                return false;
            if (!string.Equals(_lastCopiedText, expectedCode, StringComparison.Ordinal))
                return false;
        }

        string? current = await _backend.GetTextAsync();
        if (!string.Equals(current, expectedCode, StringComparison.Ordinal))
        {
            // User copied something else; do not overwrite/clear their clipboard.
            return false;
        }

        await _backend.ClearAsync();
        lock (_sync)
        {
            if (!generation.HasValue || generation.Value == _copyGeneration)
                _lastCopiedText = null;
        }
        return true;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _clearCts?.Cancel();
            _clearCts?.Dispose();
            _clearCts = null;
        }
    }
}
