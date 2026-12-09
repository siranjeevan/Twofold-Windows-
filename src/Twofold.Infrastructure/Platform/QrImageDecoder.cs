using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using ZXing;
using ZXing.Common;

namespace Twofold.Infrastructure.Platform;

public sealed record QrDecodeResult(
    bool IsSuccess,
    string? Text,
    string? ErrorMessage)
{
    public static QrDecodeResult Success(string text) => new(true, text, null);
    public static QrDecodeResult Failure(string error) => new(false, null, error);
}

public interface IQrImageDecoder
{
    Task<QrDecodeResult> DecodeFileAsync(string filePath, CancellationToken ct = default);
    QrDecodeResult DecodeBgra32Pixels(byte[] bgraPixels, int width, int height);
}

/// <summary>
/// Decodes QR codes from image files using Windows Imaging Component (<see cref="BitmapDecoder"/>)
/// and <see cref="ZXing.BarcodeReaderGeneric"/>.
/// </summary>
public sealed class QrImageDecoder : IQrImageDecoder
{
    public const long MaxImageFileBytes = 20 * 1024 * 1024; // 20 MB

    public async Task<QrDecodeResult> DecodeFileAsync(string filePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return QrDecodeResult.Failure("Image file not found.");

        var info = new FileInfo(filePath);
        if (info.Length == 0)
            return QrDecodeResult.Failure("Image file is empty.");

        if (info.Length > MaxImageFileBytes)
            return QrDecodeResult.Failure("Image file exceeds 20 MB limit.");

        try
        {
            byte[] fileBytes = await File.ReadAllBytesAsync(filePath, ct);
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(fileBytes.AsBuffer());
            stream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(stream);
            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 ||
                decoder.PixelWidth > 16384 || decoder.PixelHeight > 16384)
            {
                return QrDecodeResult.Failure("Image dimensions are invalid or too large.");
            }

            using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied);

            int width = softwareBitmap.PixelWidth;
            int height = softwareBitmap.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            softwareBitmap.CopyToBuffer(pixels.AsBuffer());

            return DecodeBgra32Pixels(pixels, width, height);
        }
        catch (Exception ex)
        {
            return QrDecodeResult.Failure($"Unable to decode image: {ex.Message}");
        }
    }

    public QrDecodeResult DecodeBgra32Pixels(byte[] bgraPixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || bgraPixels.Length < width * height * 4)
            return QrDecodeResult.Failure("Invalid image pixel buffer.");

        try
        {
            var reader = new BarcodeReaderGeneric
            {
                AutoRotate = true,
                Options = new DecodingOptions
                {
                    TryHarder = true,
                    TryInverted = true,
                    PossibleFormats = [BarcodeFormat.QR_CODE]
                }
            };

            var source = new RGBLuminanceSource(bgraPixels, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
            var result = reader.Decode(source);
            if (result is null || string.IsNullOrWhiteSpace(result.Text))
                return QrDecodeResult.Failure("No QR code was detected in the image.");

            return QrDecodeResult.Success(result.Text.Trim());
        }
        catch (Exception ex)
        {
            return QrDecodeResult.Failure($"QR decoding error: {ex.Message}");
        }
    }
}
