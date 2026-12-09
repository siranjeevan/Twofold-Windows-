using Twofold.Infrastructure.Platform;
using Xunit;

namespace Twofold.Security.Tests;

public class ClipboardLifecycleTests
{
    private sealed class FakeClipboardBackend : IClipboardBackend
    {
        public string? Content { get; set; }
        public int ClearCalls { get; private set; }

        public Task SetTextAsync(string text)
        {
            Content = text;
            return Task.CompletedTask;
        }

        public Task<string?> GetTextAsync() => Task.FromResult(Content);

        public Task ClearAsync()
        {
            Content = null;
            ClearCalls++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AutoClear_ClearsClipboardWhenUnchanged()
    {
        var backend = new FakeClipboardBackend();
        using var service = new ClipboardService(backend);

        await service.CopyOtpAsync("123456", TimeSpan.FromMilliseconds(50));
        Assert.Equal("123456", backend.Content);

        await Task.Delay(180);
        Assert.Null(backend.Content);
        Assert.Equal(1, backend.ClearCalls);
    }

    [Fact]
    public async Task AutoClear_DoesNotOverwriteChangedClipboard()
    {
        var backend = new FakeClipboardBackend();
        using var service = new ClipboardService(backend);

        await service.CopyOtpAsync("123456", TimeSpan.FromMilliseconds(80));
        // Simulate user copying something else before the timer fires
        backend.Content = "user-copied-password-elsewhere";

        await Task.Delay(180);
        Assert.Equal("user-copied-password-elsewhere", backend.Content);
        Assert.Equal(0, backend.ClearCalls);
    }

    [Fact]
    public async Task MalformedQrFiles_AreRejectedGracefully()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "TwofoldQrSec_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var decoder = new QrImageDecoder();

            string emptyFile = Path.Combine(tempDir, "empty.png");
            await File.WriteAllBytesAsync(emptyFile, []);
            Assert.False((await decoder.DecodeFileAsync(emptyFile)).IsSuccess);

            string corruptFile = Path.Combine(tempDir, "corrupt.png");
            await File.WriteAllBytesAsync(corruptFile, [0x00, 0xFF, 0x13, 0x37, 0xDE, 0xAD]);
            Assert.False((await decoder.DecodeFileAsync(corruptFile)).IsSuccess);

            Assert.False(decoder.DecodeBgra32Pixels([], 0, 0).IsSuccess);
            Assert.False(decoder.DecodeBgra32Pixels(new byte[100 * 100 * 4], 100, 100).IsSuccess);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
