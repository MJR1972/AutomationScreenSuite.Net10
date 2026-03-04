namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Classifies non-success outcomes returned by the capture pipeline.
/// </summary>
public enum CaptureError
{
    /// <summary>
    /// No error occurred.
    /// </summary>
    None,

    /// <summary>
    /// The user canceled capture explicitly, such as by pressing Esc or by clicking without dragging when configured.
    /// </summary>
    UserCanceled,

    /// <summary>
    /// An unspecified error occurred.
    /// </summary>
    Unknown,

    /// <summary>
    /// The current environment or implementation does not support the requested capture operation.
    /// </summary>
    NotSupported
}
