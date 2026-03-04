namespace AutomationScreenCapture.Core.Export;

/// <summary>
/// Configures export encoding behavior for PNG and JPEG output.
/// </summary>
public sealed class ImageExportOptions
{
    /// <summary>
    /// Gets the output format to encode.
    /// </summary>
    public ImageExportFormat Format { get; init; } = ImageExportFormat.Png;

    /// <summary>
    /// Gets the JPEG quality value used when <see cref="Format"/> is <see cref="ImageExportFormat.Jpeg"/>.
    /// Typical UI values are 60, 75, 85, and 95.
    /// </summary>
    public int JpegQuality { get; init; } = 85;

    /// <summary>
    /// Gets a value indicating whether alpha should be removed when the image is fully opaque.
    /// </summary>
    public bool RemoveAlphaIfOpaque { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether fully opaque images may be converted to Bgr24 for smaller exports.
    /// </summary>
    public bool ConvertToBgr24WhenPossible { get; init; } = true;
}
