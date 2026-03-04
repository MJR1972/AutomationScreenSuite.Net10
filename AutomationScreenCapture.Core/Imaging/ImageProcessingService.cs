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
        return RotateInternal(source, degrees, expandToFit: true, background: null);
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
    /// This implementation favors screenshot workloads by combining baseline-improvement
    /// and peak-sharpness metrics, while staying conservative for ambiguous images.
    /// </summary>
    public DeskewResult Deskew(BitmapSource source, DeskewOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        options ??= new DeskewOptions();
        var maxCorrection = Math.Min(Math.Abs(options.MaxCorrectionDegrees), 45.0);
        var threshold = Math.Clamp(options.ConfidenceThreshold, 0, 1);
        var minImprovement = Math.Clamp(options.MinImprovementRatio, 0, 1);
        var minPeak = Math.Clamp(options.MinPeakRatio, 0, 1);
        var minAngle = Math.Clamp(Math.Abs(options.MinAngleDegrees), 0, 45);
        var step = Math.Clamp(Math.Abs(options.AngleSearchStepDegrees), 0.5, 2.0);

        if (maxCorrection <= 0)
        {
            return new DeskewResult
            {
                Image = CloneBitmap(source),
                Applied = false,
                BestAngleDegrees = 0,
                Confidence = 0,
                ThresholdUsed = threshold,
                ImprovementRatio = 0,
                PeakRatio = 0,
                Reason = "Deskew maximum correction angle must be greater than zero."
            };
        }

        var analysisImage = CreateDeskewAnalysisImage(source, 600);
        var bestAngle = 0.0;
        var bestScore = double.NegativeInfinity;
        var scoreAtZero = double.NaN;
        var candidateScores = new List<double>();

        for (var angle = -maxCorrection; angle <= maxCorrection; angle += step)
        {
            var score = ScoreDeskewAngle(analysisImage, angle);
            candidateScores.Add(score);

            if (Math.Abs(angle) < (step * 0.5))
            {
                scoreAtZero = score;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestAngle = angle;
            }
        }

        if (double.IsNaN(scoreAtZero))
        {
            scoreAtZero = ScoreDeskewAngle(analysisImage, 0);
            candidateScores.Add(scoreAtZero);
        }

        candidateScores.Sort();
        var medianScore = candidateScores.Count == 0
            ? 0
            : candidateScores[candidateScores.Count / 2];

        var epsilon = 1e-6;
        var improvementRatio = (bestScore - scoreAtZero) / Math.Max(Math.Abs(scoreAtZero), epsilon);
        var peakRatio = (bestScore - medianScore) / Math.Max(Math.Abs(medianScore), epsilon);
        improvementRatio = Math.Max(0, improvementRatio);
        peakRatio = Math.Max(0, peakRatio);
        var confidence = Math.Clamp(Math.Max(improvementRatio, peakRatio), 0, 1);

        var criterionA = improvementRatio >= minImprovement;
        var criterionB = peakRatio >= minPeak;
        var criterionConfidence = confidence >= threshold;
        var nearZeroAngle = Math.Abs(bestAngle) < minAngle;
        var shouldApply = options.ForceApply
            ? !nearZeroAngle
            : (criterionA || criterionB || criterionConfidence) && !nearZeroAngle;

        var debugNotes =
            $"search=+/-{maxCorrection:0.##}, step={step:0.##}, score0={scoreAtZero:0.###}, best={bestScore:0.###}, median={medianScore:0.###}, imp={improvementRatio:0.###}, peak={peakRatio:0.###}";

        if (!shouldApply)
        {
            var reason = nearZeroAngle
                ? $"Best angle {bestAngle:0.##} is below minimum angle {minAngle:0.##}."
                : options.ForceApply
                    ? "Force apply enabled, but best angle is effectively zero."
                    : $"All criteria failed: imp={improvementRatio:0.###}/{minImprovement:0.###}, peak={peakRatio:0.###}/{minPeak:0.###}, conf={confidence:0.###}/{threshold:0.###}.";

            return new DeskewResult
            {
                Image = CloneBitmap(source),
                EstimatedAngleDegrees = -bestAngle,
                AppliedAngleDegrees = null,
                Applied = false,
                BestAngleDegrees = bestAngle,
                Confidence = confidence,
                ThresholdUsed = threshold,
                ImprovementRatio = improvementRatio,
                PeakRatio = peakRatio,
                Reason = reason,
                DebugNotes = debugNotes
            };
        }

        var corrected = RotateInternal(source, bestAngle, options.ExpandToFit, options.Background);
        return new DeskewResult
        {
            Image = corrected,
            EstimatedAngleDegrees = -bestAngle,
            AppliedAngleDegrees = bestAngle,
            Applied = true,
            BestAngleDegrees = bestAngle,
            Confidence = confidence,
            ThresholdUsed = threshold,
            ImprovementRatio = improvementRatio,
            PeakRatio = peakRatio,
            Reason = null,
            DebugNotes = debugNotes
        };
    }

    private static BitmapSource CreateDeskewAnalysisImage(BitmapSource source, int maxDimension)
    {
        var normalized = ConvertToBgra32(source);
        var width = normalized.PixelWidth;
        var height = normalized.PixelHeight;
        var longest = Math.Max(width, height);

        BitmapSource scaled = normalized;
        if (longest > maxDimension)
        {
            var scale = maxDimension / (double)longest;
            var transform = new ScaleTransform(scale, scale);
            var downscaled = new TransformedBitmap(normalized, transform);
            if (downscaled.CanFreeze)
            {
                downscaled.Freeze();
            }

            scaled = downscaled;
        }

        var grayscale = ConvertToBgra32(new ImageProcessingService().ToGrayscale(scaled));
        var widthPx = grayscale.PixelWidth;
        var heightPx = grayscale.PixelHeight;
        var stride = widthPx * 4;
        var byteCount = stride * heightPx;
        var sourceBuffer = ArrayPool<byte>.Shared.Rent(byteCount);
        var edgeBuffer = ArrayPool<byte>.Shared.Rent(byteCount);

        try
        {
            grayscale.CopyPixels(new Int32Rect(0, 0, widthPx, heightPx), sourceBuffer, stride, 0);
            var src = sourceBuffer.AsSpan(0, byteCount);
            var dst = edgeBuffer.AsSpan(0, byteCount);
            dst.Clear();

            // Lightweight edge emphasis so text and UI boundaries dominate projection scoring.
            for (var y = 1; y < heightPx - 1; y++)
            {
                var rowOffset = y * stride;
                var rowAboveOffset = (y - 1) * stride;
                var rowBelowOffset = (y + 1) * stride;

                for (var x = 1; x < widthPx - 1; x++)
                {
                    var index = rowOffset + (x * 4);
                    var left = src[index - 4];
                    var right = src[index + 4];
                    var top = src[rowAboveOffset + (x * 4)];
                    var bottom = src[rowBelowOffset + (x * 4)];
                    var dx = Math.Abs(right - left);
                    var dy = Math.Abs(bottom - top);
                    var edge = (byte)Math.Clamp(dx + dy, 0, 255);

                    dst[index] = edge;
                    dst[index + 1] = edge;
                    dst[index + 2] = edge;
                    dst[index + 3] = 255;
                }
            }

            return CreateBitmap(edgeBuffer, widthPx, heightPx, stride, grayscale.DpiX, grayscale.DpiY);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(sourceBuffer);
            ArrayPool<byte>.Shared.Return(edgeBuffer);
        }
    }

    private static double ScoreDeskewAngle(BitmapSource edgeSource, double correctionDegrees)
    {
        var rotated = RotateInternal(edgeSource, correctionDegrees, expandToFit: false, background: null);
        var normalized = ConvertToBgra32(rotated);
        var width = normalized.PixelWidth;
        var height = normalized.PixelHeight;
        if (width <= 0 || height <= 1)
        {
            return 0;
        }

        var stride = width * 4;
        var byteCount = stride * height;
        var buffer = ArrayPool<byte>.Shared.Rent(byteCount);

        try
        {
            normalized.CopyPixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
            var pixels = buffer.AsSpan(0, byteCount);
            var rowSums = new double[height];

            for (var y = 0; y < height; y++)
            {
                var offset = y * stride;
                var rowSum = 0.0;
                for (var x = 0; x < width; x++)
                {
                    var index = offset + (x * 4);
                    rowSum += pixels[index + 2];
                }

                rowSums[y] = rowSum;
            }

            var mean = rowSums.Average();
            var variance = 0.0;
            for (var i = 0; i < rowSums.Length; i++)
            {
                var delta = rowSums[i] - mean;
                variance += delta * delta;
            }

            variance /= rowSums.Length;
            return variance;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Rotates an image with optional bounds expansion and background fill.
    /// </summary>
    private static BitmapSource RotateInternal(BitmapSource source, double degrees, bool expandToFit, Color? background)
    {
        var normalizedSource = ConvertToBgra32(source);
        var width = normalizedSource.PixelWidth;
        var height = normalizedSource.PixelHeight;
        var dpiX = GetDpi(normalizedSource.DpiX);
        var dpiY = GetDpi(normalizedSource.DpiY);
        var radians = degrees * (Math.PI / 180.0);
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));
        var outputWidth = expandToFit ? Math.Max(1, (int)Math.Ceiling((width * cos) + (height * sin))) : width;
        var outputHeight = expandToFit ? Math.Max(1, (int)Math.Ceiling((width * sin) + (height * cos))) : height;

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            if (background is Color bgColor)
            {
                var backgroundBrush = new SolidColorBrush(bgColor);
                if (backgroundBrush.CanFreeze)
                {
                    backgroundBrush.Freeze();
                }

                dc.DrawRectangle(backgroundBrush, null, new Rect(0, 0, outputWidth, outputHeight));
            }

            dc.PushTransform(new TranslateTransform(outputWidth / 2.0, outputHeight / 2.0));
            dc.PushTransform(new RotateTransform(degrees));
            dc.DrawImage(normalizedSource, new Rect(-width / 2.0, -height / 2.0, width, height));
            dc.Pop();
            dc.Pop();
        }

        var target = new RenderTargetBitmap(outputWidth, outputHeight, dpiX, dpiY, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();

        return target.Format == PixelFormats.Bgra32
            ? target
            : ConvertToBgra32(target);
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
