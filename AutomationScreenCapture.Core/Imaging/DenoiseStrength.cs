namespace AutomationScreenCapture.Core.Imaging;

/// <summary>
/// Describes the strength of the denoise operation.
/// </summary>
public enum DenoiseStrength
{
    /// <summary>
    /// Disables denoising.
    /// </summary>
    Off,

    /// <summary>
    /// Applies a light denoise pass.
    /// </summary>
    Low,

    /// <summary>
    /// Applies a balanced denoise pass.
    /// </summary>
    Medium,

    /// <summary>
    /// Applies the strongest denoise pass.
    /// </summary>
    High
}
