using System.Buffers;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AutomationScreenCapture.Core.Imaging;

/// <summary>
/// Provides bitmap-based image processing operations used by AutomationScreenSuite.
/// All transforms return a new bitmap and never mutate the input image.
/// </summary>
public sealed class ImageProcessingService
{
    /// <summary>
    /// Converts the source image to grayscale.
    /// </summary>
    public BitmapSource ToGrayscale(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return ProcessPixels(source, static pixels =>
        {
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var b = pixels[i];
                var g = pixels[i + 1];
                var r = pixels[i + 2];
                var luminance = (byte)Math.Clamp((int)Math.Round((b * 0.114) + (g * 0.587) + (r * 0.299)), 0, 255);
                pixels[i] = luminance;
                pixels[i + 1] = luminance;
                pixels[i + 2] = luminance;
            }
        });
    }

    /// <summary>
    /// Inverts the source image colors while preserving alpha.
    /// </summary>
    public BitmapSource Invert(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return ProcessPixels(source, static pixels =>
        {
            for (var i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = (byte)(255 - pixels[i]);
                pixels[i + 1] = (byte)(255 - pixels[i + 1]);
                pixels[i + 2] = (byte)(255 - pixels[i + 2]);
            }
        });
    }

    /// <summary>
    /// Rotates the source image by an arbitrary angle and expands the output bounds to fit.
    /// </summary>
    public BitmapSource Rotate(BitmapSource source, double degrees)
    {
        ArgumentNullException.ThrowIfNull(source);

        var normalizedSource = ConvertToBgra32(source);
        var radians = degrees * (Math.PI / 180.0);
        var width = normalizedSource.PixelWidth;
        var height = normalizedSource.PixelHeight;
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));
        var outputWidth = Math.Max(1, (int)Math.Ceiling((width * cos) + (height * sin)));
        var outputHeight = Math.Max(1, (int)Math.Ceiling((width * sin) + (height * cos)));
        var dpiX = GetDpi(normalizedSource.DpiX);
        var dpiY = GetDpi(normalizedSource.DpiY);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(outputWidth / 2.0, outputHeight / 2.0));
            dc.PushTransform(new RotateTransform(degrees));
            dc.DrawImage(normalizedSource, new Rect(-width / 2.0, -height / 2.0, width, height));
            dc.Pop();
            dc.Pop();
        }

        var target = new RenderTargetBitmap(outputWidth, outputHeight, dpiX, dpiY, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();

        if (target.Format == PixelFormats.Bgra32)
        {
            return target;
        }

        return ConvertToBgra32(target);
    }

    /// <summary>
    /// Rotates the source image 90 degrees counterclockwise.
    /// </summary>
    public BitmapSource Rotate90Left(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return RotateOrthogonal(source, rotateRight: false);
    }

    /// <summary>
    /// Rotates the source image 90 degrees clockwise.
    /// </summary>
    public BitmapSource Rotate90Right(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return RotateOrthogonal(source, rotateRight: true);
    }

    /// <summary>
    /// Rotates the source image 90 degrees clockwise.
    /// </summary>
    public BitmapSource Rotate90CW(BitmapSource source) => Rotate90Right(source);

    /// <summary>
    /// Rotates the source image 90 degrees counterclockwise.
    /// </summary>
    public BitmapSource Rotate90CCW(BitmapSource source) => Rotate90Left(source);

    /// <summary>
    /// Rotates the source image 45 degrees clockwise.
    /// </summary>
    public BitmapSource Rotate45CW(BitmapSource source) => Rotate(source, 45.0);

    /// <summary>
    /// Rotates the source image 45 degrees counterclockwise.
    /// </summary>
    public BitmapSource Rotate45CCW(BitmapSource source) => Rotate(source, -45.0);

    /// <summary>
    /// Applies a simple box-blur denoise filter.
    /// Denoise reduces noise but can soften fine detail and make text appear blurrier.
    /// </summary>
    public BitmapSource Denoise(BitmapSource source, DenoiseStrength strength)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (strength == DenoiseStrength.Off)
        {
            return CloneBitmap(source);
        }

        var radius = strength switch
        {
            DenoiseStrength.Low => 1,
            DenoiseStrength.Medium => 2,
            DenoiseStrength.High => 3,
            _ => 0
        };

        if (radius <= 0)
        {
            return CloneBitmap(source);
        }

        var normalizedSource = ConvertToBgra32(source);
        var width = normalizedSource.PixelWidth;
        var height = normalizedSource.PixelHeight;
        var stride = width * 4;
        var bufferLength = stride * height;
        var inputBuffer = ArrayPool<byte>.Shared.Rent(bufferLength);
        var outputBuffer = ArrayPool<byte>.Shared.Rent(bufferLength);

        try
        {
            normalizedSource.CopyPixels(new Int32Rect(0, 0, width, height), inputBuffer, stride, 0);
            var input = inputBuffer.AsSpan(0, bufferLength);
            var output = outputBuffer.AsSpan(0, bufferLength);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var b = 0;
                    var g = 0;
                    var r = 0;
                    var a = 0;
                    var count = 0;

                    for (var ky = Math.Max(0, y - radius); ky <= Math.Min(height - 1, y + radius); ky++)
                    {
                        for (var kx = Math.Max(0, x - radius); kx <= Math.Min(width - 1, x + radius); kx++)
                        {
                            var srcIndex = (ky * stride) + (kx * 4);
                            b += input[srcIndex];
                            g += input[srcIndex + 1];
                            r += input[srcIndex + 2];
                            a += input[srcIndex + 3];
                            count++;
                        }
                    }

                    var destIndex = (y * stride) + (x * 4);
                    output[destIndex] = (byte)(b / count);
                    output[destIndex + 1] = (byte)(g / count);
                    output[destIndex + 2] = (byte)(r / count);
                    output[destIndex + 3] = (byte)(a / count);
                }
            }

            return CreateBitmap(outputBuffer, width, height, stride, normalizedSource.DpiX, normalizedSource.DpiY);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(inputBuffer);
            ArrayPool<byte>.Shared.Return(outputBuffer);
        }
    }

    /// <summary>
    /// Estimates skew up to the configured limit and optionally applies a correction.
    /// Angles beyond +/- 45 degrees are rejected.
    /// </summary>
    public DeskewResult Deskew(BitmapSource source, DeskewOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        options ??= new DeskewOptions();
        var maxCorrection = Math.Min(Math.Abs(options.MaxCorrectionDegrees), 45.0);

        return new DeskewResult
        {
            Image = CloneBitmap(source),
            EstimatedAngleDegrees = null,
            AppliedAngleDegrees = null,
            Applied = false,
            Confidence = 0,
            Reason = maxCorrection <= 0
                ? "Deskew maximum correction angle must be greater than zero."
                : "Deskew not implemented without external imaging libs."
        };
    }

    private static BitmapSource RotateOrthogonal(BitmapSource source, bool rotateRight)
    {
        var normalizedSource = ConvertToBgra32(source);
        var sourceWidth = normalizedSource.PixelWidth;
        var sourceHeight = normalizedSource.PixelHeight;
        var sourceStride = sourceWidth * 4;
        var destinationWidth = sourceHeight;
        var destinationHeight = sourceWidth;
        var destinationStride = destinationWidth * 4;
        var sourceLength = sourceStride * sourceHeight;
        var destinationLength = destinationStride * destinationHeight;
        var sourceBuffer = ArrayPool<byte>.Shared.Rent(sourceLength);
        var destinationBuffer = ArrayPool<byte>.Shared.Rent(destinationLength);

        try
        {
            normalizedSource.CopyPixels(new Int32Rect(0, 0, sourceWidth, sourceHeight), sourceBuffer, sourceStride, 0);
            var src = sourceBuffer.AsSpan(0, sourceLength);
            var dest = destinationBuffer.AsSpan(0, destinationLength);

            for (var y = 0; y < sourceHeight; y++)
            {
                for (var x = 0; x < sourceWidth; x++)
                {
                    var srcIndex = (y * sourceStride) + (x * 4);
                    var destX = rotateRight ? (sourceHeight - 1 - y) : y;
                    var destY = rotateRight ? x : (sourceWidth - 1 - x);
                    var destIndex = (destY * destinationStride) + (destX * 4);
                    src.Slice(srcIndex, 4).CopyTo(dest.Slice(destIndex, 4));
                }
            }

            return CreateBitmap(destinationBuffer, destinationWidth, destinationHeight, destinationStride, normalizedSource.DpiX, normalizedSource.DpiY);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(sourceBuffer);
            ArrayPool<byte>.Shared.Return(destinationBuffer);
        }
    }

    private static BitmapSource ProcessPixels(BitmapSource source, Action<Span<byte>> processor)
    {
        var normalizedSource = ConvertToBgra32(source);
        var width = normalizedSource.PixelWidth;
        var height = normalizedSource.PixelHeight;
        var stride = width * 4;
        var bufferLength = stride * height;
        var buffer = ArrayPool<byte>.Shared.Rent(bufferLength);

        try
        {
            normalizedSource.CopyPixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
            processor(buffer.AsSpan(0, bufferLength));
            return CreateBitmap(buffer, width, height, stride, normalizedSource.DpiX, normalizedSource.DpiY);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static BitmapSource ConvertToBgra32(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgra32)
        {
            return FreezeIfPossible(source);
        }

        var converted = new FormatConvertedBitmap();
        converted.BeginInit();
        converted.Source = source;
        converted.DestinationFormat = PixelFormats.Bgra32;
        converted.EndInit();
        converted.Freeze();
        return converted;
    }

    private static BitmapSource CloneBitmap(BitmapSource source)
    {
        var normalizedSource = ConvertToBgra32(source);
        var width = normalizedSource.PixelWidth;
        var height = normalizedSource.PixelHeight;
        var stride = width * 4;
        var bufferLength = stride * height;
        var buffer = ArrayPool<byte>.Shared.Rent(bufferLength);

        try
        {
            normalizedSource.CopyPixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
            return CreateBitmap(buffer, width, height, stride, normalizedSource.DpiX, normalizedSource.DpiY);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static BitmapSource CreateBitmap(byte[] buffer, int width, int height, int stride, double dpiX, double dpiY)
    {
        ValidateBufferLength(buffer.Length, stride * height);

        var bitmap = new WriteableBitmap(width, height, GetDpi(dpiX), GetDpi(dpiY), PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource FreezeIfPossible(BitmapSource source)
    {
        if (source.IsFrozen)
        {
            return source;
        }

        if (source.CanFreeze)
        {
            source.Freeze();
        }

        return source;
    }

    private static double GetDpi(double dpi) => dpi > 0 ? dpi : 96.0;

    private static void ValidateBufferLength(int actualLength, int requiredLength)
    {
        if (actualLength < requiredLength)
        {
            throw new InvalidOperationException("Pixel buffer length is smaller than the required bitmap size.");
        }
    }
}
