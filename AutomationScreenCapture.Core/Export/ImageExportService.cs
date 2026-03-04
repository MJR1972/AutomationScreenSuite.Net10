//------------------------------------------------------------------------------
// File: ImageExportService.cs
// Responsibility:
//   Encodes bitmap data to PNG/JPEG and estimates encoded size.
//------------------------------------------------------------------------------

using System.Windows.Media.Imaging;
using System.Buffers;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace AutomationScreenCapture.Core.Export;

/// <summary>
/// Encodes images for export and estimates the encoded output size.
/// </summary>
public sealed class ImageExportService
{
    /// <summary>
    /// Encodes the supplied image using the requested export options.
    /// </summary>
    /// <remarks>
    /// TODO: Detect fully opaque alpha and convert to a more compact format when requested.
    /// TODO: Convert to Bgr24 when possible to reduce encoded size without changing visible output.
    /// </remarks>
    public byte[] Encode(BitmapSource source, ImageExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var prepared = PrepareForEncoding(source, options);
        BitmapEncoder encoder = CreateEncoder(options);
        encoder.Frames.Add(BitmapFrame.Create(prepared));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Estimates the encoded byte size for the supplied image and export settings.
    /// </summary>
    /// <remarks>
    /// The estimate applies to the provided bitmap only. Callers that export a composed image should pass the composed bitmap.
    /// TODO: Share alpha detection and Bgr24 optimization logic with <see cref="Encode"/>.
    /// </remarks>
    public long GetEncodedSizeBytes(BitmapSource source, ImageExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var prepared = PrepareForEncoding(source, options);
        BitmapEncoder encoder = CreateEncoder(options);
        encoder.Frames.Add(BitmapFrame.Create(prepared));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.Length;
    }

    private static BitmapSource PrepareForEncoding(BitmapSource source, ImageExportOptions options)
    {
        var quality = Math.Clamp(options.JpegQuality, 1, 100);
        _ = quality; // clamp eagerly to keep option handling deterministic.

        var normalized = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        var canDropAlpha = options.RemoveAlphaIfOpaque && IsFullyOpaque(normalized);
        var targetFormat = canDropAlpha && options.ConvertToBgr24WhenPossible
            ? PixelFormats.Bgr24
            : PixelFormats.Bgra32;

        if (normalized.Format == targetFormat)
        {
            return normalized;
        }

        var converted = new FormatConvertedBitmap(normalized, targetFormat, null, 0);
        if (converted.CanFreeze)
        {
            converted.Freeze();
        }

        return converted;
    }

    private static BitmapEncoder CreateEncoder(ImageExportOptions options) =>
        options.Format switch
        {
            ImageExportFormat.Png => new PngBitmapEncoder(),
            ImageExportFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = Math.Clamp(options.JpegQuality, 1, 100) },
            _ => new PngBitmapEncoder()
        };

    private static bool IsFullyOpaque(BitmapSource source)
    {
        if (source.Format != PixelFormats.Bgra32)
        {
            return false;
        }

        if (source.PixelWidth <= 0 || source.PixelHeight <= 0)
        {
            return true;
        }

        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var byteCount = stride * height;
        var buffer = ArrayPool<byte>.Shared.Rent(byteCount);

        try
        {
            source.CopyPixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
            var pixels = buffer.AsSpan(0, byteCount);
            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 255)
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
